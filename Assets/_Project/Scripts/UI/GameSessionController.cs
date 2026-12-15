using SurvivorIO.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SurvivorIO.UI
{
    /// <summary>
    /// Manages frame rate target, active GamePhase, Pause overlay, Resume, and clean Scene Restart.
    /// </summary>
    public sealed class GameSessionController : MonoBehaviour
    {
        [SerializeField] private GameObject pauseOverlayRoot;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button restartButton;

        private GamePhase _currentPhase = GamePhase.Playing;

        public GamePhase CurrentPhase => _currentPhase;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            Time.timeScale = 1f;
            _currentPhase = GamePhase.Playing;

            if (pauseOverlayRoot != null)
            {
                pauseOverlayRoot.SetActive(false);
            }
        }

        private void OnEnable()
        {
            GameEvents.OnGamePhaseChanged += HandleGamePhaseChanged;
            GameEvents.OnPlayerDied += HandlePlayerDied;
            GameEvents.OnVictoryAchieved += HandleVictoryAchieved;
            GameEvents.OnRestartRequested += RestartGame;

            if (resumeButton != null)
            {
                resumeButton.onClick.AddListener(ResumeGame);
            }

            if (restartButton != null)
            {
                restartButton.onClick.AddListener(RestartGame);
            }
        }

        private void OnDisable()
        {
            GameEvents.OnGamePhaseChanged -= HandleGamePhaseChanged;
            GameEvents.OnPlayerDied -= HandlePlayerDied;
            GameEvents.OnVictoryAchieved -= HandleVictoryAchieved;
            GameEvents.OnRestartRequested -= RestartGame;

            if (resumeButton != null)
            {
                resumeButton.onClick.RemoveListener(ResumeGame);
            }

            if (restartButton != null)
            {
                restartButton.onClick.RemoveListener(RestartGame);
            }
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                TogglePause();
            }
        }

        public void SetupReferences(GameObject pauseRoot, Button resumeBtn, Button restartBtn)
        {
            if (Application.isPlaying && isActiveAndEnabled)
            {
                if (resumeButton != null) resumeButton.onClick.RemoveListener(ResumeGame);
                if (restartButton != null) restartButton.onClick.RemoveListener(RestartGame);
            }

            pauseOverlayRoot = pauseRoot;
            resumeButton = resumeBtn;
            restartButton = restartBtn;

            if (Application.isPlaying && isActiveAndEnabled)
            {
                if (resumeButton != null) resumeButton.onClick.AddListener(ResumeGame);
                if (restartButton != null) restartButton.onClick.AddListener(RestartGame);
            }
        }

        public void TogglePause()
        {
            if (_currentPhase == GamePhase.Playing)
            {
                PauseGame();
            }
            else if (_currentPhase == GamePhase.Paused)
            {
                ResumeGame();
            }
        }

        public void PauseGame()
        {
            if (_currentPhase != GamePhase.Playing)
            {
                return;
            }

            _currentPhase = GamePhase.Paused;
            Time.timeScale = 0f;

            if (pauseOverlayRoot != null)
            {
                pauseOverlayRoot.SetActive(true);
            }

            GameEvents.RaiseGamePhaseChanged(GamePhase.Paused);
        }

        public void ResumeGame()
        {
            if (_currentPhase != GamePhase.Paused)
            {
                return;
            }

            _currentPhase = GamePhase.Playing;

            if (pauseOverlayRoot != null)
            {
                pauseOverlayRoot.SetActive(false);
            }

            Time.timeScale = 1f;
            GameEvents.RaiseGamePhaseChanged(GamePhase.Playing);
        }

        public void RestartGame()
        {
            Time.timeScale = 1f;
            GameEvents.ClearAllListeners();
            GameServices.Reset();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        private void HandleGamePhaseChanged(GamePhase phase)
        {
            _currentPhase = phase;

            if (phase != GamePhase.Paused && pauseOverlayRoot != null && pauseOverlayRoot.activeSelf)
            {
                pauseOverlayRoot.SetActive(false);
            }
        }

        private void HandlePlayerDied()
        {
            _currentPhase = GamePhase.GameOver;
            if (pauseOverlayRoot != null)
            {
                pauseOverlayRoot.SetActive(false);
            }
        }

        private void HandleVictoryAchieved()
        {
            _currentPhase = GamePhase.Victory;
            if (pauseOverlayRoot != null)
            {
                pauseOverlayRoot.SetActive(false);
            }
        }
    }
}
