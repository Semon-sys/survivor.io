using System;
using System.Collections.Generic;
using SurvivorIO.Core;
using TMPro;
using UnityEngine;

namespace SurvivorIO.UI
{
    /// <summary>
    /// Controls the Level-Up Upgrade Draft modal with multi-level queueing support.
    /// Pauses gameplay via Time.timeScale = 0f while drafting and resumes cleanly after all queued level-ups resolve.
    /// </summary>
    public sealed class LevelUpModalController : MonoBehaviour
    {
        private const int MaxDraftOptions = 3;

        [SerializeField] private GameObject modalRoot;
        [SerializeField] private UpgradeCardUI[] cards;
        [SerializeField] private TMP_Text headerText;

        private readonly List<UpgradeOption> _cachedOptions = new List<UpgradeOption>(MaxDraftOptions);
        private Action<int> _cachedSelectCallback;

        private int _pendingLevelUps;
        private int _currentOptionCount;
        private bool _isOpen;
        private bool _isSessionEnded;

        public bool IsOpen => _isOpen;
        public int CurrentOptionCount => _currentOptionCount;

        private void Awake()
        {
            _cachedSelectCallback = SelectOption;
        }

        private void OnEnable()
        {
            GameEvents.OnPlayerLevelUp += HandlePlayerLevelUp;
            GameEvents.OnPlayerDied += HandleSessionEnded;
            GameEvents.OnVictoryAchieved += HandleSessionEnded;
        }

        private void OnDisable()
        {
            GameEvents.OnPlayerLevelUp -= HandlePlayerLevelUp;
            GameEvents.OnPlayerDied -= HandleSessionEnded;
            GameEvents.OnVictoryAchieved -= HandleSessionEnded;
        }

        private void Start()
        {
            if (!_isOpen && modalRoot != null)
            {
                modalRoot.SetActive(false);
            }
        }

        public void SetupReferences(GameObject root, UpgradeCardUI[] upgradeCards, TMP_Text titleLabel = null)
        {
            modalRoot = root;
            cards = upgradeCards;
            headerText = titleLabel;
        }

        public void SelectOption(int index)
        {
            if (!_isOpen || index < 0 || index >= _currentOptionCount || index >= _cachedOptions.Count)
            {
                return;
            }

            UpgradeOption chosen = _cachedOptions[index];
            _currentOptionCount = 0;

            IUpgradeProvider provider = GameServices.UpgradeProvider;
            if (provider != null)
            {
                provider.ApplyUpgrade(in chosen);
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
            GameEvents.RaiseGamePhaseChanged(GamePhase.LevelUpDraft);

            if (modalRoot != null)
            {
                modalRoot.SetActive(true);
            }

            if (headerText != null)
            {
                headerText.text = "LEVEL UP!";
            }

            if (cards != null)
            {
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
        }

        private void CloseModalAndResume()
        {
            _isOpen = false;
            _currentOptionCount = 0;

            if (modalRoot != null)
            {
                modalRoot.SetActive(false);
            }

            Time.timeScale = 1f;
            GameEvents.RaiseGamePhaseChanged(GamePhase.Playing);
        }

        private void CloseModalWithoutResume()
        {
            _isOpen = false;
            _currentOptionCount = 0;

            if (modalRoot != null)
            {
                modalRoot.SetActive(false);
            }
        }
    }
}
