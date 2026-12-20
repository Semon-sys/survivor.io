using System;
using System.Collections.Generic;
using SurvivorIO.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.UI
{
    /// <summary>
    /// Controls the Level-Up Upgrade Draft modal with multi-level queueing support,
    /// maxed-build Heal/Gold fallback options, and once-per-run free draft reroll.
    /// Pauses gameplay via Time.timeScale = 0f while drafting and resumes cleanly after all queued level-ups resolve.
    /// </summary>
    public sealed class LevelUpModalController : MonoBehaviour
    {
        private const int MaxDraftOptions = 3;
        private const float FallbackHealPercent = 0.30f;
        private const int FallbackGoldAmount = 100;

        [SerializeField] private GameObject modalRoot;
        [SerializeField] private UpgradeCardUI[] cards;
        [SerializeField] private TMP_Text headerText;

        [Header("Reroll Button")]
        [SerializeField] private Button rerollButton;
        [SerializeField] private TMP_Text rerollButtonLabel;
        [SerializeField] private int freeRerollsPerRun = 1;

        [Header("Maxed-Build Fallback Icons (Optional)")]
        [SerializeField] private Sprite fallbackHealIcon;
        [SerializeField] private Sprite fallbackGoldIcon;

        private readonly List<UpgradeOption> _cachedOptions = new List<UpgradeOption>(MaxDraftOptions);
        private readonly char[] _rerollLabelBuffer = new char[20];
        private Action<int> _cachedSelectCallback;

        private GamePhase _currentPhase = GamePhase.Playing;
        private int _pendingLevelUps;
        private int _currentOptionCount;
        private int _rerollsRemaining;
        private bool _isOpen;
        private bool _isFallbackDraft;
        private bool _isSessionEnded;
        private ModernModalAnimator _modalAnimator;

        public bool IsOpen => _isOpen;
        public int CurrentOptionCount => _currentOptionCount;
        public int RerollsRemaining => _rerollsRemaining;

        private void Awake()
        {
            _cachedSelectCallback = SelectOption;
            _rerollsRemaining = Mathf.Max(0, freeRerollsPerRun);
            CacheModalAnimator();
        }

        private void OnEnable()
        {
            GameEvents.OnPlayerLevelUp += HandlePlayerLevelUp;
            GameEvents.OnPlayerDied += HandleSessionEnded;
            GameEvents.OnVictoryAchieved += HandleSessionEnded;
            GameEvents.OnGamePhaseChanged += HandleGamePhaseChanged;

            if (rerollButton != null)
            {
                rerollButton.onClick.AddListener(HandleRerollClicked);
            }
        }

        private void OnDisable()
        {
            GameEvents.OnPlayerLevelUp -= HandlePlayerLevelUp;
            GameEvents.OnPlayerDied -= HandleSessionEnded;
            GameEvents.OnVictoryAchieved -= HandleSessionEnded;
            GameEvents.OnGamePhaseChanged -= HandleGamePhaseChanged;

            if (rerollButton != null)
            {
                rerollButton.onClick.RemoveListener(HandleRerollClicked);
            }
        }

        private void Start()
        {
            if (!_isOpen && modalRoot != null)
            {
                modalRoot.SetActive(false);
            }

            RefreshRerollButtonVisual();
        }

        public void SetupReferences(GameObject root, UpgradeCardUI[] upgradeCards, TMP_Text titleLabel = null)
        {
            modalRoot = root;
            cards = upgradeCards;
            headerText = titleLabel;
            CacheModalAnimator();
        }

        public void SetupRerollButton(Button btn, TMP_Text label)
        {
            if (Application.isPlaying && isActiveAndEnabled && rerollButton != null)
            {
                rerollButton.onClick.RemoveListener(HandleRerollClicked);
            }

            rerollButton = btn;
            rerollButtonLabel = label;

            if (Application.isPlaying && isActiveAndEnabled && rerollButton != null)
            {
                rerollButton.onClick.AddListener(HandleRerollClicked);
            }

            RefreshRerollButtonVisual();
        }

        public void SetupFallbackIcons(Sprite healSprite, Sprite goldSprite)
        {
            fallbackHealIcon = healSprite;
            fallbackGoldIcon = goldSprite;
        }

        public void SelectOption(int index)
        {
            if (!_isOpen || index < 0 || index >= _currentOptionCount || index >= _cachedOptions.Count)
            {
                return;
            }

            UpgradeOption chosen = _cachedOptions[index];
            _currentOptionCount = 0;

            if (_isFallbackDraft)
            {
                ApplyFallbackOption(index);
            }
            else
            {
                IUpgradeProvider provider = GameServices.UpgradeProvider;
                if (provider != null)
                {
                    provider.ApplyUpgrade(in chosen);
                }
            }

            GameEvents.RaiseUpgradeChosen(chosen);

            if (_isSessionEnded)
            {
                CloseModalWithoutResume();
                return;
            }

            if (_pendingLevelUps > 0)
            {
                TryOpenNextLevelUp();
            }
            else
            {
                CloseModalAndResume();
            }
        }

        public void HandleRerollClicked()
        {
            if (!_isOpen || _isSessionEnded || _isFallbackDraft || _rerollsRemaining <= 0)
            {
                return;
            }

            IUpgradeProvider provider = GameServices.UpgradeProvider;
            if (provider == null)
            {
                return;
            }

            int maxToRoll = cards != null && cards.Length > 0
                ? Mathf.Min(MaxDraftOptions, cards.Length)
                : MaxDraftOptions;

            string prevFirstTitle = _cachedOptions.Count > 0 ? _cachedOptions[0].title : null;
            _cachedOptions.Clear();
            int rolledCount = provider.RollUpgradeOptions(_cachedOptions, maxToRoll);

            // One zero-GC retry if the first card came up identical to give a fresher hand when pool allows.
            if (rolledCount > 0 && _cachedOptions.Count > 0 && prevFirstTitle != null && _cachedOptions[0].title == prevFirstTitle)
            {
                _cachedOptions.Clear();
                rolledCount = provider.RollUpgradeOptions(_cachedOptions, maxToRoll);
            }

            if (rolledCount <= 0 || _cachedOptions.Count == 0)
            {
                return;
            }

            _rerollsRemaining--;
            _currentOptionCount = Mathf.Min(rolledCount, _cachedOptions.Count);
            GameEvents.RaiseCombatSfxRequested(CombatSfxId.UiClick);

            BindCards();
            RefreshRerollButtonVisual();
        }

        private void HandleGamePhaseChanged(GamePhase phase)
        {
            _currentPhase = phase;
        }

        private void HandlePlayerLevelUp(int newLevel)
        {
            if (_isSessionEnded)
            {
                return;
            }

            _pendingLevelUps++;

            if (!_isOpen)
            {
                TryOpenNextLevelUp();
            }
        }

        private void HandleSessionEnded()
        {
            _isSessionEnded = true;
            _pendingLevelUps = 0;

            if (_isOpen)
            {
                CloseModalWithoutResume();
            }
        }

        private void TryOpenNextLevelUp()
        {
            if (_pendingLevelUps <= 0 || _isSessionEnded)
            {
                CloseModalAndResume();
                return;
            }

            IUpgradeProvider provider = GameServices.UpgradeProvider;
            if (provider == null)
            {
                _pendingLevelUps = 0;
                CloseModalAndResume();
                return;
            }

            int maxToRoll = cards != null && cards.Length > 0
                ? Mathf.Min(MaxDraftOptions, cards.Length)
                : MaxDraftOptions;

            _cachedOptions.Clear();
            int rolledCount = provider.RollUpgradeOptions(_cachedOptions, maxToRoll);
            _isFallbackDraft = false;

            if (rolledCount <= 0 || _cachedOptions.Count == 0)
            {
                PopulateMaxedBuildFallbacks(maxToRoll);
                rolledCount = _cachedOptions.Count;
                _isFallbackDraft = rolledCount > 0;
            }

            if (rolledCount <= 0 || _cachedOptions.Count == 0)
            {
                _pendingLevelUps = 0;
                CloseModalAndResume();
                return;
            }

            _pendingLevelUps--;
            _isOpen = true;
            _currentOptionCount = Mathf.Min(rolledCount, _cachedOptions.Count);

            Time.timeScale = 0f;
            _currentPhase = GamePhase.LevelUpDraft;
            GameEvents.RaiseGamePhaseChanged(GamePhase.LevelUpDraft);

            if (modalRoot != null)
            {
                modalRoot.SetActive(true);
                modalRoot.transform.SetAsLastSibling();
                if (modalRoot.TryGetComponent(out CanvasGroup cg))
                {
                    cg.interactable = true;
                    cg.blocksRaycasts = true;
                }
                if (_modalAnimator == null)
                {
                    modalRoot.TryGetComponent(out _modalAnimator);
                }

                if (_modalAnimator != null)
                {
                    _modalAnimator.PlayShowAnimation();
                }
            }

            if (headerText != null)
            {
                headerText.text = _isFallbackDraft ? "MAX BUILD BONUS!" : "LEVEL UP!";
            }

            BindCards();
            RefreshRerollButtonVisual();
        }

        private void PopulateMaxedBuildFallbacks(int maxToRoll)
        {
            _cachedOptions.Clear();
            if (maxToRoll <= 0)
            {
                return;
            }

            _cachedOptions.Add(new UpgradeOption
            {
                kind = UpgradeKind.NewPassive,
                targetLevel = 1,
                isEvo = false,
                title = "Heal Meat",
                description = "Restore +30% Max HP immediately.",
                icon = fallbackHealIcon
            });

            if (maxToRoll >= 2)
            {
                _cachedOptions.Add(new UpgradeOption
                {
                    kind = UpgradeKind.NewPassive,
                    targetLevel = 1,
                    isEvo = false,
                    title = "Gold Bag",
                    description = "Collect +100 Bonus Gold.",
                    icon = fallbackGoldIcon
                });
            }
        }

        private static void ApplyFallbackOption(int index)
        {
            if (index == 0)
            {
                IPlayerContext player = GameServices.Player;
                if (player != null && player.IsAlive)
                {
                    float healAmount = player.MaxHp * FallbackHealPercent;
                    player.Heal(healAmount);
                    int healInt = Mathf.Max(1, Mathf.RoundToInt(healAmount));
                    GameServices.CombatWorld?.SpawnDamageNumber(
                        new Vector2(player.Position.x, player.Position.y + 0.55f),
                        healInt,
                        false,
                        true);
                }
                GameEvents.RaiseCombatSfxRequested(CombatSfxId.PowerupPickup);
            }
            else
            {
                GameServices.CombatWorld?.AddRunBonusGold(FallbackGoldAmount);
                IPlayerContext player = GameServices.Player;
                if (player != null)
                {
                    GameServices.CombatWorld?.SpawnDamageNumber(
                        new Vector2(player.Position.x, player.Position.y + 0.55f),
                        FallbackGoldAmount,
                        true,
                        false);
                }
                GameEvents.RaiseCombatSfxRequested(CombatSfxId.PowerupPickup);
            }
        }

        private void BindCards()
        {
            if (cards == null)
            {
                return;
            }

            if (_cachedSelectCallback == null)
            {
                _cachedSelectCallback = SelectOption;
            }

            for (int i = 0; i < cards.Length; i++)
            {
                UpgradeCardUI card = cards[i];
                if (card == null)
                {
                    continue;
                }

                if (i < _currentOptionCount)
                {
                    card.gameObject.SetActive(true);
                    UpgradeOption option = _cachedOptions[i];
                    card.Bind(i, in option, _cachedSelectCallback);
                }
                else
                {
                    card.gameObject.SetActive(false);
                }
            }
        }

        private void RefreshRerollButtonVisual()
        {
            if (rerollButton == null)
            {
                return;
            }

            bool canReroll = _isOpen && !_isFallbackDraft && _rerollsRemaining > 0;
            rerollButton.gameObject.SetActive(!_isFallbackDraft);
            rerollButton.interactable = canReroll;

            if (rerollButtonLabel != null)
            {
                if (_rerollsRemaining > 0)
                {
                    int pos = FastCharFormatter.WritePrefixInt(_rerollLabelBuffer, "REFRESH (", _rerollsRemaining);
                    if (pos < _rerollLabelBuffer.Length)
                    {
                        _rerollLabelBuffer[pos++] = ')';
                    }
                    rerollButtonLabel.SetCharArray(_rerollLabelBuffer, 0, pos);
                }
                else
                {
                    rerollButtonLabel.text = "REFRESH (0)";
                }
            }
        }

        private void CloseModalAndResume()
        {
            bool shouldRestoreTimeScale = _isOpen && _currentPhase == GamePhase.LevelUpDraft;

            _isOpen = false;
            _isFallbackDraft = false;
            _currentOptionCount = 0;

            if (modalRoot != null)
            {
                modalRoot.SetActive(false);
            }

            if (shouldRestoreTimeScale)
            {
                Time.timeScale = 1f;
                _currentPhase = GamePhase.Playing;
                GameEvents.RaiseGamePhaseChanged(GamePhase.Playing);
            }
        }

        private void CacheModalAnimator()
        {
            _modalAnimator = null;
            if (modalRoot != null)
            {
                modalRoot.TryGetComponent(out _modalAnimator);
            }
        }

        private void CloseModalWithoutResume()
        {
            _isOpen = false;
            _isFallbackDraft = false;
            _currentOptionCount = 0;

            if (modalRoot != null)
            {
                modalRoot.SetActive(false);
            }
        }
    }
}
