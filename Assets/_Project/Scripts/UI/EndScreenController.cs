using SurvivorIO.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SurvivorIO.UI
{
    /// <summary>
    /// Displays the Victory or Defeated summary screen with Survival Time, Level Reached, Total Kills,
    /// and an instant Restart button.
    /// </summary>
    public sealed class EndScreenController : MonoBehaviour
    {
        [SerializeField] private GameObject endScreenRoot;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text survivalTimeText;
        [SerializeField] private TMP_Text levelReachedText;
        [SerializeField] private TMP_Text totalKillsText;
        [SerializeField] private Button restartButton;
        [SerializeField] private GameSessionController sessionController;

        [Header("Styling")]
        [SerializeField] private Color victoryTitleColor = new Color(1f, 0.85f, 0.25f, 1f);
        [SerializeField] private Color defeatTitleColor = new Color(1f, 0.30f, 0.30f, 1f);

        private readonly char[] _timeBuffer = new char[5];
        private readonly char[] _levelBuffer = new char[12];
        private readonly char[] _killsBuffer = new char[12];

        private float _elapsedSeconds;
        private int _levelReached = 1;
        private int _totalKills;
        private bool _isShown;

        public bool IsShown => _isShown;

        private void Awake()
        {
            if (endScreenRoot != null)
            {
                endScreenRoot.SetActive(false);
            }
        }

        private void OnEnable()
        {
            GameEvents.OnPlayerDied += HandlePlayerDied;
            GameEvents.OnVictoryAchieved += HandleVictoryAchieved;
            GameEvents.OnWaveTimeUpdated += HandleWaveTimeUpdated;
            GameEvents.OnKillCountChanged += HandleKillCountChanged;
            GameEvents.OnPlayerXPChanged += HandlePlayerXPChanged;
            GameEvents.OnPlayerLevelUp += HandlePlayerLevelUp;

            if (restartButton != null)
            {
                restartButton.onClick.AddListener(HandleRestartClicked);
            }
        }

        private void OnDisable()
        {
            GameEvents.OnPlayerDied -= HandlePlayerDied;
            GameEvents.OnVictoryAchieved -= HandleVictoryAchieved;
            GameEvents.OnWaveTimeUpdated -= HandleWaveTimeUpdated;
            GameEvents.OnKillCountChanged -= HandleKillCountChanged;
            GameEvents.OnPlayerXPChanged -= HandlePlayerXPChanged;
            GameEvents.OnPlayerLevelUp -= HandlePlayerLevelUp;

            if (restartButton != null)
            {
                restartButton.onClick.RemoveListener(HandleRestartClicked);
            }
        }

        public void SetupReferences(
            GameObject root,
            TMP_Text titleLabel,
            TMP_Text survivalTimeLabel,
            TMP_Text levelReachedLabel,
            TMP_Text totalKillsLabel,
            Button restartBtn,
            GameSessionController session = null)
        {
            if (Application.isPlaying && isActiveAndEnabled && restartButton != null)
            {
                restartButton.onClick.RemoveListener(HandleRestartClicked);
            }

            endScreenRoot = root;
            titleText = titleLabel;
            survivalTimeText = survivalTimeLabel;
            levelReachedText = levelReachedLabel;
            totalKillsText = totalKillsLabel;
            restartButton = restartBtn;
            sessionController = session;

            if (Application.isPlaying && isActiveAndEnabled && restartButton != null)
            {
                restartButton.onClick.AddListener(HandleRestartClicked);
            }
        }

        private void HandleWaveTimeUpdated(float elapsedSeconds, float totalSeconds)
        {
            _elapsedSeconds = elapsedSeconds;
        }

        private void HandleKillCountChanged(int totalKills)
        {
            _totalKills = totalKills;
        }

        private void HandlePlayerXPChanged(int currentXp, int xpToNext, int level)
        {
            if (level > _levelReached)
            {
                _levelReached = level;
            }
        }

        private void HandlePlayerLevelUp(int newLevel)
        {
            if (newLevel > _levelReached)
            {
                _levelReached = newLevel;
            }
        }

        private void HandlePlayerDied()
        {
            ShowEndScreen(false);
        }

        private void HandleVictoryAchieved()
        {
            ShowEndScreen(true);
        }

        private void ShowEndScreen(bool isVictory)
        {
            if (_isShown)
            {
                return;
            }

            _isShown = true;
            Time.timeScale = 0f;
            GameEvents.RaiseGamePhaseChanged(isVictory ? GamePhase.Victory : GamePhase.GameOver);

            if (GameServices.Player != null && GameServices.Player.CurrentLevel > _levelReached)
            {
                _levelReached = GameServices.Player.CurrentLevel;
            }

            if (endScreenRoot != null)
            {
                endScreenRoot.SetActive(true);
            }

            if (titleText != null)
            {
                titleText.text = isVictory ? "VICTORY!" : "DEFEATED";
                titleText.color = isVictory ? victoryTitleColor : defeatTitleColor;
            }

            if (survivalTimeText != null)
            {
                int len = FastCharFormatter.WriteTimeMMSS(_timeBuffer, _elapsedSeconds);
                survivalTimeText.SetCharArray(_timeBuffer, 0, len);
            }

            if (levelReachedText != null)
            {
                int len = FastCharFormatter.WritePrefixInt(_levelBuffer, "Lv.", Mathf.Max(1, _levelReached));
                levelReachedText.SetCharArray(_levelBuffer, 0, len);
            }

            if (totalKillsText != null)
            {
                int len = FastCharFormatter.WriteInt(_killsBuffer, 0, Mathf.Max(0, _totalKills));
                totalKillsText.SetCharArray(_killsBuffer, 0, len);
            }
        }

        private void HandleRestartClicked()
        {
            if (sessionController == null)
            {
                sessionController = FindFirstObjectByType<GameSessionController>();
            }

            if (sessionController != null)
            {
                sessionController.RestartGame();
                return;
            }

            Time.timeScale = 1f;
            GameEvents.ClearAllListeners();
            GameServices.Reset();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}
