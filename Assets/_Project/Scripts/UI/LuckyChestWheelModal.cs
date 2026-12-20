using System.Collections.Generic;
using SurvivorIO.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.UI
{
    /// <summary>
    /// Iconic Survivor.io 1x / 3x / 5x Boss & Elite Lucky Chest jackpot roulette modal.
    /// Triggered by GameEvents.OnLuckyChestSpinRequested(int rollCount).
    /// Pauses Time.timeScale = 0f, runs a decelerating unscaledDeltaTime wheel highlight animation,
    /// awards 1/3/5 upgrades via IUpgradeProvider (with Gold fallback if build is maxed),
    /// displays earned upgrades, and resumes gameplay cleanly on CLAIM.
    /// Zero GC allocations in Update().
    /// </summary>
    public sealed class LuckyChestWheelModal : MonoBehaviour
    {
        private const int MaxRewards = 5;
        private const int MaxPendingSpins = 8;
        private const int MaxedFallbackGold = 100;
        private const float SpinDurationSeconds = 1.35f;
        private const float SkipAllowedAfterSeconds = 0.25f;
        private const float InitialStepInterval = 0.045f;
        private const float FinalStepInterval = 0.22f;

        private static readonly Color ActiveHighlightColor = new Color(1f, 0.86f, 0.22f, 1f);
        private static readonly Color IdleHighlightColor = new Color(0.28f, 0.34f, 0.46f, 0.55f);
        private static readonly Color JackpotFlashColor = new Color(1f, 0.88f, 0.32f, 0.35f);

        private enum WheelState
        {
            Closed = 0,
            Spinning = 1,
            ReadyToClaim = 2
        }

        [Header("Modal Root & Header")]
        [SerializeField] private GameObject modalRoot;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text subtitleText;

        [Header("Roulette Wheel Slots")]
        [SerializeField] private Image[] wheelSlotIcons;
        [SerializeField] private Image[] wheelSlotHighlights;

        [Header("Earned Reward Display (Up to 5)")]
        [SerializeField] private GameObject[] rewardRowRoots;
        [SerializeField] private Image[] rewardIcons;
        [SerializeField] private TMP_Text[] rewardTitles;
        [SerializeField] private TMP_Text[] rewardDescriptions;

        [Header("Controls")]
        [SerializeField] private Button claimButton;
        [SerializeField] private TMP_Text claimButtonLabel;
        [SerializeField] private GameSessionController sessionController;

        private readonly UpgradeOption[] _grantedRewards = new UpgradeOption[MaxRewards];
        private readonly int[] _pendingSpinQueue = new int[MaxPendingSpins];
        private readonly List<OwnedSlotView> _activeLoadout = new List<OwnedSlotView>(6);
        private readonly List<OwnedSlotView> _passiveLoadout = new List<OwnedSlotView>(6);
        private readonly Sprite[] _wheelIconPool = new Sprite[12];

        private WheelState _state = WheelState.Closed;
        private GamePhase _currentPhase = GamePhase.Playing;
        private int _pendingQueueCount;
        private int _currentRollCount;
        private int _grantedCount;
        private bool _hasEvoReward;
        private bool _isSessionEnded;
        private bool _hasPushedModalBlock;
        private bool _ownsTimeScalePause;

        private float _spinElapsed;
        private float _stepTimer;
        private int _currentHighlightIndex;

        public bool IsOpen => _state != WheelState.Closed;
        public bool IsSpinning => _state == WheelState.Spinning;
        public int CurrentRollCount => _currentRollCount;
        public int GrantedCount => _grantedCount;

        private void Awake()
        {
            if (modalRoot != null)
            {
                modalRoot.SetActive(false);
            }
        }

        private void OnEnable()
        {
            GameEvents.OnLuckyChestSpinRequested += HandleLuckyChestSpinRequested;
            GameEvents.OnGamePhaseChanged += HandleGamePhaseChanged;
            GameEvents.OnPlayerDied += HandleSessionEnded;
            GameEvents.OnVictoryAchieved += HandleSessionEnded;

            if (claimButton != null)
            {
                claimButton.onClick.AddListener(HandleClaimClicked);
            }
        }

        private void OnDisable()
        {
            GameEvents.OnLuckyChestSpinRequested -= HandleLuckyChestSpinRequested;
            GameEvents.OnGamePhaseChanged -= HandleGamePhaseChanged;
            GameEvents.OnPlayerDied -= HandleSessionEnded;
            GameEvents.OnVictoryAchieved -= HandleSessionEnded;

            if (claimButton != null)
            {
                claimButton.onClick.RemoveListener(HandleClaimClicked);
            }

            ReleaseModalBlockIfHeld();
        }

        public void SetupReferences(
            GameObject root,
            TMP_Text titleLabel,
            TMP_Text subtitleLabel,
            Image[] slotIcons,
            Image[] slotHighlights,
            GameObject[] rewardRows,
            Image[] rewardIconImages,
            TMP_Text[] rewardTitleLabels,
            TMP_Text[] rewardDescLabels,
            Button claimBtn,
            TMP_Text claimLabel = null,
            GameSessionController session = null)
        {
            if (Application.isPlaying && isActiveAndEnabled && claimButton != null)
            {
                claimButton.onClick.RemoveListener(HandleClaimClicked);
            }

            modalRoot = root;
            titleText = titleLabel;
            subtitleText = subtitleLabel;
            wheelSlotIcons = slotIcons;
            wheelSlotHighlights = slotHighlights;
            rewardRowRoots = rewardRows;
            rewardIcons = rewardIconImages;
            rewardTitles = rewardTitleLabels;
            rewardDescriptions = rewardDescLabels;
            claimButton = claimBtn;
            claimButtonLabel = claimLabel;
            sessionController = session;

            if (modalRoot != null && _state == WheelState.Closed)
            {
                modalRoot.SetActive(false);
            }

            if (Application.isPlaying && isActiveAndEnabled && claimButton != null)
            {
                claimButton.onClick.AddListener(HandleClaimClicked);
            }
        }

        private void Update()
        {
            if (_state != WheelState.Spinning)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
            {
                return;
            }

            _spinElapsed += dt;
            float t = Mathf.Clamp01(_spinElapsed / SpinDurationSeconds);
            float easeOutT = t * t;
            float currentInterval = Mathf.Lerp(InitialStepInterval, FinalStepInterval, easeOutT);

            _stepTimer += dt;
            if (_stepTimer >= currentInterval)
            {
                _stepTimer = 0f;
                AdvanceWheelHighlight();
            }

            if (_spinElapsed >= SpinDurationSeconds)
            {
                CompleteSpinAndRevealRewards();
            }
        }

        public void HandleClaimClicked()
        {
            if (_state == WheelState.Closed)
            {
                return;
            }

            if (_state == WheelState.Spinning)
            {
                if (_spinElapsed >= SkipAllowedAfterSeconds)
                {
                    CompleteSpinAndRevealRewards();
                }
                return;
            }

            GameEvents.RaiseCombatSfxRequested(CombatSfxId.UiClick);

            if (_pendingQueueCount > 0 && !_isSessionEnded)
            {
                int nextRolls = DequeuePendingSpin();
                StartSpin(nextRolls);
                return;
            }

            CloseModalAndResume();
        }

        private void HandleLuckyChestSpinRequested(int rollCount)
        {
            if (_isSessionEnded)
            {
                return;
            }

            int clampedRolls = NormalizeRollCount(rollCount);

            if (_state != WheelState.Closed || _currentPhase == GamePhase.LevelUpDraft || _currentPhase == GamePhase.Paused)
            {
                EnqueuePendingSpin(clampedRolls);
                return;
            }

            StartSpin(clampedRolls);
        }

        private void HandleGamePhaseChanged(GamePhase phase)
        {
            _currentPhase = phase;

            if (phase == GamePhase.Playing && _state == WheelState.Closed && _pendingQueueCount > 0 && !_isSessionEnded)
            {
                int nextRolls = DequeuePendingSpin();
                StartSpin(nextRolls);
            }
        }

        private void HandleSessionEnded()
        {
            _isSessionEnded = true;
            _pendingQueueCount = 0;

            if (_state != WheelState.Closed)
            {
                CloseModalWithoutResume();
            }
        }

        private void StartSpin(int rollCount)
        {
            _currentRollCount = rollCount;
            _grantedCount = 0;
            _hasEvoReward = false;
            _spinElapsed = 0f;
            _stepTimer = 0f;
            _currentHighlightIndex = 0;
            _state = WheelState.Spinning;

            ResolveSessionController();
            if (sessionController != null && !_hasPushedModalBlock)
            {
                sessionController.PushModalPauseBlock();
                _hasPushedModalBlock = true;
            }

            _ownsTimeScalePause = true;
            Time.timeScale = 0f;

            GrantUpgradesForSpin(rollCount);
            PopulateWheelIcons();

            if (modalRoot != null)
            {
                modalRoot.SetActive(true);
                modalRoot.transform.SetAsLastSibling();
                if (modalRoot.TryGetComponent(out CanvasGroup cg))
                {
                    cg.interactable = true;
                    cg.blocksRaycasts = true;
                }
            }

            if (titleText != null)
            {
                titleText.text = GetSpinTitle(rollCount);
            }

            if (subtitleText != null)
            {
                subtitleText.text = "SPINNING JACKPOT...";
            }

            SetRewardRowsVisible(false);

            if (claimButton != null)
            {
                claimButton.interactable = true;
            }

            if (claimButtonLabel != null)
            {
                claimButtonLabel.text = "SKIP";
            }

            UpdateWheelHighlightVisuals();
            GameEvents.RaiseCombatSfxRequested(CombatSfxId.LuckyChest);
        }

        private void GrantUpgradesForSpin(int rollCount)
        {
            IUpgradeProvider provider = GameServices.UpgradeProvider;
            ICombatWorld world = GameServices.CombatWorld;

            _grantedCount = 0;
            _hasEvoReward = false;

            for (int i = 0; i < rollCount && i < MaxRewards; i++)
            {
                UpgradeOption opt = default;
                bool granted = provider != null && provider.GrantInstantRandomUpgrade(out opt);
                if (granted)
                {
                    _grantedRewards[_grantedCount++] = opt;
                    if (opt.isEvo || opt.kind == UpgradeKind.WeaponEvo)
                    {
                        _hasEvoReward = true;
                    }
                }
                else
                {
                    world?.AddRunBonusGold(MaxedFallbackGold);
                    _grantedRewards[_grantedCount++] = new UpgradeOption
                    {
                        kind = UpgradeKind.NewPassive,
                        targetLevel = 1,
                        isEvo = false,
                        title = "Bonus Gold",
                        description = "+100 Bonus Gold"
                    };
                }
            }
        }

        private void PopulateWheelIcons()
        {
            if (wheelSlotIcons == null || wheelSlotIcons.Length == 0)
            {
                return;
            }

            int iconPoolCount = 0;
            IUpgradeProvider provider = GameServices.UpgradeProvider;
            if (provider != null)
            {
                _activeLoadout.Clear();
                _passiveLoadout.Clear();
                provider.GetOwnedLoadout(_activeLoadout, _passiveLoadout);

                for (int i = 0; i < _activeLoadout.Count && iconPoolCount < _wheelIconPool.Length; i++)
                {
                    if (_activeLoadout[i].icon != null)
                    {
                        _wheelIconPool[iconPoolCount++] = _activeLoadout[i].icon;
                    }
                }

                for (int i = 0; i < _passiveLoadout.Count && iconPoolCount < _wheelIconPool.Length; i++)
                {
                    if (_passiveLoadout[i].icon != null)
                    {
                        _wheelIconPool[iconPoolCount++] = _passiveLoadout[i].icon;
                    }
                }
            }

            for (int i = 0; i < _grantedCount && iconPoolCount < _wheelIconPool.Length; i++)
            {
                if (_grantedRewards[i].icon != null)
                {
                    _wheelIconPool[iconPoolCount++] = _grantedRewards[i].icon;
                }
            }

            for (int i = 0; i < wheelSlotIcons.Length; i++)
            {
                Image img = wheelSlotIcons[i];
                if (img == null)
                {
                    continue;
                }

                if (iconPoolCount > 0)
                {
                    img.sprite = _wheelIconPool[i % iconPoolCount];
                    img.enabled = true;
                }
                else
                {
                    img.enabled = img.sprite != null;
                }
            }
        }

        private void AdvanceWheelHighlight()
        {
            int slotCount = GetWheelSlotCount();
            if (slotCount <= 0)
            {
                return;
            }

            _currentHighlightIndex = (_currentHighlightIndex + 1) % slotCount;
            UpdateWheelHighlightVisuals();
            GameEvents.RaiseCombatSfxRequested(CombatSfxId.UiClick);
        }

        private void UpdateWheelHighlightVisuals()
        {
            if (wheelSlotHighlights == null || wheelSlotHighlights.Length == 0)
            {
                return;
            }

            for (int i = 0; i < wheelSlotHighlights.Length; i++)
            {
                Image hl = wheelSlotHighlights[i];
                if (hl == null)
                {
                    continue;
                }

                bool isActive = i == _currentHighlightIndex;
                hl.color = isActive ? ActiveHighlightColor : IdleHighlightColor;
                hl.rectTransform.localScale = isActive ? new Vector3(1.14f, 1.14f, 1f) : Vector3.one;
            }
        }

        private void CompleteSpinAndRevealRewards()
        {
            _state = WheelState.ReadyToClaim;

            if (subtitleText != null)
            {
                subtitleText.text = GetRewardSubtitle(_currentRollCount);
            }

            if (claimButton != null)
            {
                claimButton.interactable = true;
            }

            if (claimButtonLabel != null)
            {
                claimButtonLabel.text = "CLAIM";
            }

            BindGrantedRewardRows();

            GameEvents.RaiseCombatSfxRequested(_hasEvoReward ? CombatSfxId.EvoUnlock : CombatSfxId.GachaReveal);
            GameEvents.RaiseScreenFlashRequested(JackpotFlashColor, 0.25f);
        }

        private void BindGrantedRewardRows()
        {
            int rowCount = rewardRowRoots != null ? rewardRowRoots.Length : 0;
            if (rowCount == 0 && rewardTitles != null)
            {
                rowCount = rewardTitles.Length;
            }

            for (int i = 0; i < rowCount; i++)
            {
                bool show = i < _grantedCount;
                if (rewardRowRoots != null && i < rewardRowRoots.Length && rewardRowRoots[i] != null)
                {
                    rewardRowRoots[i].SetActive(show);
                }

                if (!show)
                {
                    continue;
                }

                UpgradeOption opt = _grantedRewards[i];

                if (rewardIcons != null && i < rewardIcons.Length && rewardIcons[i] != null)
                {
                    rewardIcons[i].sprite = opt.icon;
                    rewardIcons[i].enabled = opt.icon != null;
                }

                if (rewardTitles != null && i < rewardTitles.Length && rewardTitles[i] != null)
                {
                    rewardTitles[i].text = !string.IsNullOrEmpty(opt.title) ? opt.title : "Upgrade";
                }

                if (rewardDescriptions != null && i < rewardDescriptions.Length && rewardDescriptions[i] != null)
                {
                    rewardDescriptions[i].text = !string.IsNullOrEmpty(opt.description) ? opt.description : "Skill upgraded!";
                }
            }
        }

        private void SetRewardRowsVisible(bool visible)
        {
            if (rewardRowRoots == null)
            {
                return;
            }

            for (int i = 0; i < rewardRowRoots.Length; i++)
            {
                if (rewardRowRoots[i] != null)
                {
                    rewardRowRoots[i].SetActive(visible);
                }
            }
        }

        private void CloseModalAndResume()
        {
            _state = WheelState.Closed;

            if (modalRoot != null)
            {
                modalRoot.SetActive(false);
            }

            ReleaseModalBlockIfHeld();

            if (_ownsTimeScalePause && !_isSessionEnded && _currentPhase == GamePhase.Playing)
            {
                Time.timeScale = 1f;
            }

            _ownsTimeScalePause = false;
        }

        private void CloseModalWithoutResume()
        {
            _state = WheelState.Closed;
            _ownsTimeScalePause = false;

            if (modalRoot != null)
            {
                modalRoot.SetActive(false);
            }

            ReleaseModalBlockIfHeld();
        }

        private void ReleaseModalBlockIfHeld()
        {
            if (_hasPushedModalBlock)
            {
                _hasPushedModalBlock = false;
                if (sessionController != null)
                {
                    sessionController.PopModalPauseBlock();
                }
            }
        }

        private void ResolveSessionController()
        {
            if (sessionController == null)
            {
                sessionController = FindFirstObjectByType<GameSessionController>();
            }
        }

        private void EnqueuePendingSpin(int rollCount)
        {
            if (_pendingQueueCount < MaxPendingSpins)
            {
                _pendingSpinQueue[_pendingQueueCount++] = rollCount;
            }
        }

        private int DequeuePendingSpin()
        {
            if (_pendingQueueCount <= 0)
            {
                return 1;
            }

            int next = _pendingSpinQueue[0];
            for (int i = 1; i < _pendingQueueCount; i++)
            {
                _pendingSpinQueue[i - 1] = _pendingSpinQueue[i];
            }
            _pendingQueueCount--;
            return next;
        }

        private int GetWheelSlotCount()
        {
            if (wheelSlotHighlights != null && wheelSlotHighlights.Length > 0)
            {
                return wheelSlotHighlights.Length;
            }
            if (wheelSlotIcons != null && wheelSlotIcons.Length > 0)
            {
                return wheelSlotIcons.Length;
            }
            return 0;
        }

        private static int NormalizeRollCount(int count)
        {
            if (count >= 5) return 5;
            if (count >= 3) return 3;
            return 1;
        }

        private static string GetSpinTitle(int rollCount)
        {
            if (rollCount >= 5) return "MEGA JACKPOT x5!";
            if (rollCount >= 3) return "SUPER CHEST x3!";
            return "LUCKY CHEST x1!";
        }

        private static string GetRewardSubtitle(int rollCount)
        {
            if (rollCount >= 5) return "5x JACKPOT UPGRADES UNLOCKED!";
            if (rollCount >= 3) return "3x BONUS UPGRADES UNLOCKED!";
            return "BONUS UPGRADE UNLOCKED!";
        }
    }
}
