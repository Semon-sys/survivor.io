using SurvivorIO.Core;
using SurvivorIO.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.UI
{
    /// <summary>
    /// Once-per-run 5-second countdown Revive modal triggered by GameEvents.OnRevivePromptRequested.
    /// Pauses gameplay via Time.timeScale = 0f, offers "REVIVE (FREE AD)" and "GIVE UP".
    /// Tapping Revive calls PlayerController.RevivePlayer() and resumes; timer expiry or Give Up
    /// calls PlayerController.DeclineRevive() to finalize death and show EndScreen.
    /// Zero GC allocations in Update().
    /// </summary>
    public sealed class RevivePromptModal : MonoBehaviour
    {
        private const float DefaultCountdownSeconds = 5f;

        [Header("Modal Root & Labels")]
        [SerializeField] private GameObject modalRoot;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text subtitleText;
        [SerializeField] private TMP_Text countdownText;
        [SerializeField] private Image countdownFillImage;

        [Header("Buttons")]
        [SerializeField] private Button reviveButton;
        [SerializeField] private TMP_Text reviveButtonLabel;
        [SerializeField] private Button giveUpButton;
        [SerializeField] private TMP_Text giveUpButtonLabel;

        [Header("Tuning & References")]
        [SerializeField] private float countdownDurationSeconds = DefaultCountdownSeconds;
        [SerializeField] private GameSessionController sessionController;

        private readonly char[] _countdownBuffer = new char[8];

        private bool _isOpen;
        private bool _isSessionEnded;
        private bool _hasPushedModalBlock;
        private float _remainingSeconds;
        private int _lastDisplayedSecond = -1;

        public bool IsOpen => _isOpen;
        public float RemainingSeconds => _remainingSeconds;

        private void Awake()
        {
            if (modalRoot != null)
            {
                modalRoot.SetActive(false);
            }
        }

        private void OnEnable()
        {
            GameEvents.OnRevivePromptRequested += HandleRevivePromptRequested;
            GameEvents.OnPlayerDied += HandleSessionEnded;
            GameEvents.OnVictoryAchieved += HandleSessionEnded;

            if (reviveButton != null)
            {
                reviveButton.onClick.AddListener(HandleReviveClicked);
            }

            if (giveUpButton != null)
            {
                giveUpButton.onClick.AddListener(HandleGiveUpClicked);
            }
        }

        private void OnDisable()
        {
            GameEvents.OnRevivePromptRequested -= HandleRevivePromptRequested;
            GameEvents.OnPlayerDied -= HandleSessionEnded;
            GameEvents.OnVictoryAchieved -= HandleSessionEnded;

            if (reviveButton != null)
            {
                reviveButton.onClick.RemoveListener(HandleReviveClicked);
            }

            if (giveUpButton != null)
            {
                giveUpButton.onClick.RemoveListener(HandleGiveUpClicked);
            }

            ReleaseModalBlockIfHeld();
        }

        public void SetupReferences(
            GameObject root,
            TMP_Text titleLabel,
            TMP_Text subtitleLabel,
            TMP_Text countdownLabel,
            Image countdownFill,
            Button reviveBtn,
            TMP_Text reviveLabel,
            Button giveUpBtn,
            TMP_Text giveUpLabel = null,
            GameSessionController session = null)
        {
            if (Application.isPlaying && isActiveAndEnabled)
            {
                if (reviveButton != null) reviveButton.onClick.RemoveListener(HandleReviveClicked);
                if (giveUpButton != null) giveUpButton.onClick.RemoveListener(HandleGiveUpClicked);
            }

            modalRoot = root;
            titleText = titleLabel;
            subtitleText = subtitleLabel;
            countdownText = countdownLabel;
            countdownFillImage = countdownFill;
            reviveButton = reviveBtn;
            reviveButtonLabel = reviveLabel;
            giveUpButton = giveUpBtn;
            giveUpButtonLabel = giveUpLabel;
            sessionController = session;

            if (modalRoot != null && !_isOpen)
            {
                modalRoot.SetActive(false);
            }

            if (Application.isPlaying && isActiveAndEnabled)
            {
                if (reviveButton != null) reviveButton.onClick.AddListener(HandleReviveClicked);
                if (giveUpButton != null) giveUpButton.onClick.AddListener(HandleGiveUpClicked);
            }
        }

        private void Update()
        {
            if (!_isOpen)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
            {
                return;
            }

            _remainingSeconds -= dt;
            float duration = Mathf.Max(0.1f, countdownDurationSeconds);

            if (countdownFillImage != null)
            {
                countdownFillImage.fillAmount = Mathf.Clamp01(_remainingSeconds / duration);
            }

            int displaySecond = Mathf.Max(0, Mathf.CeilToInt(_remainingSeconds));
            if (displaySecond != _lastDisplayedSecond)
            {
                _lastDisplayedSecond = displaySecond;
                UpdateCountdownText(displaySecond);
            }

            if (countdownText != null)
            {
                float frac = _remainingSeconds - Mathf.Floor(_remainingSeconds);
                float pulse = 1f + 0.14f * Mathf.Clamp01(frac);
                countdownText.rectTransform.localScale = new Vector3(pulse, pulse, 1f);
            }

            if (_remainingSeconds <= 0f)
            {
                HandleGiveUpClicked();
            }
        }

        public void HandleReviveClicked()
        {
            if (!_isOpen)
            {
                return;
            }

            _isOpen = false;

            if (modalRoot != null)
            {
                modalRoot.SetActive(false);
            }

            if (countdownText != null)
            {
                countdownText.rectTransform.localScale = Vector3.one;
            }

            ReleaseModalBlockIfHeld();
            Time.timeScale = 1f;

            GameEvents.RaiseCombatSfxRequested(CombatSfxId.PowerupPickup);

            PlayerController player = ResolvePlayerController();
            if (player != null)
            {
                player.RevivePlayer();
            }
            else
            {
                GameEvents.RaisePlayerRevived();
            }

            GameEvents.RaiseGamePhaseChanged(GamePhase.Playing);
        }

        public void HandleGiveUpClicked()
        {
            if (!_isOpen)
            {
                return;
            }

            _isOpen = false;

            if (modalRoot != null)
            {
                modalRoot.SetActive(false);
            }

            if (countdownText != null)
            {
                countdownText.rectTransform.localScale = Vector3.one;
            }

            ReleaseModalBlockIfHeld();
            GameEvents.RaiseCombatSfxRequested(CombatSfxId.UiClick);

            PlayerController player = ResolvePlayerController();
            if (player != null)
            {
                player.DeclineRevive();
            }
            else
            {
                GameEvents.RaisePlayerDied();
            }
        }

        private void HandleRevivePromptRequested()
        {
            if (_isOpen || _isSessionEnded)
            {
                return;
            }

            _isOpen = true;
            _remainingSeconds = Mathf.Max(1f, countdownDurationSeconds);
            _lastDisplayedSecond = -1;

            ResolveSessionController();
            if (sessionController != null && !_hasPushedModalBlock)
            {
                sessionController.PushModalPauseBlock();
                _hasPushedModalBlock = true;
            }

            Time.timeScale = 0f;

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
                titleText.text = "SECOND CHANCE!";
            }

            if (subtitleText != null)
            {
                subtitleText.text = "Restore 100% HP + 3s Shield & Shockwave";
            }

            if (reviveButtonLabel != null)
            {
                reviveButtonLabel.text = "REVIVE (FREE AD)";
            }

            if (giveUpButtonLabel != null)
            {
                giveUpButtonLabel.text = "GIVE UP";
            }

            if (countdownFillImage != null)
            {
                countdownFillImage.fillAmount = 1f;
            }

            int initialSec = Mathf.CeilToInt(_remainingSeconds);
            _lastDisplayedSecond = initialSec;
            UpdateCountdownText(initialSec);
        }

        private void HandleSessionEnded()
        {
            _isSessionEnded = true;
            if (_isOpen)
            {
                _isOpen = false;
                if (modalRoot != null)
                {
                    modalRoot.SetActive(false);
                }
                ReleaseModalBlockIfHeld();
            }
        }

        private void UpdateCountdownText(int seconds)
        {
            if (countdownText == null)
            {
                return;
            }

            int len = FastCharFormatter.WriteInt(_countdownBuffer, 0, Mathf.Max(0, seconds));
            countdownText.SetCharArray(_countdownBuffer, 0, len);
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

        private static PlayerController ResolvePlayerController()
        {
            if (GameServices.Player is PlayerController pc)
            {
                return pc;
            }

            return FindFirstObjectByType<PlayerController>();
        }
    }
}
