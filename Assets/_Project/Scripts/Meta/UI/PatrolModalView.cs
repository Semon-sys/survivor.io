using SurvivorIO.Meta.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Patrol Earnings & Quick Patrol modal view.
    /// Shows live Idle Patrol elapsed timer + preview rewards + Claim button,
    /// plus Quick Patrol (300m) section with 15 Energy (X/3) and Free Ad (X/1) buttons.
    /// </summary>
    public sealed class PatrolModalView : MonoBehaviour
    {
        [Header("Root & Close")]
        [SerializeField] private GameObject modalRoot;
        [SerializeField] private Button closeButton;

        [Header("Idle Patrol Section")]
        [SerializeField] private TMP_Text elapsedTimerText;
        [SerializeField] private TMP_Text idleRateText;
        [SerializeField] private TMP_Text idleRewardPreviewText;
        [SerializeField] private Button claimIdleButton;
        [SerializeField] private TMP_Text claimIdleButtonText;

        [Header("Quick Patrol (300m) Section")]
        [SerializeField] private TMP_Text quickPatrolPreviewText;
        [SerializeField] private Button quickEnergyButton;
        [SerializeField] private TMP_Text quickEnergyButtonText;
        [SerializeField] private Button quickAdButton;
        [SerializeField] private TMP_Text quickAdButtonText;

        private bool _subscribed;
        private bool _listenersWired;
        private float _secondAccumulator;
        private long _lastElapsedSeconds = -1;

        public bool IsOpen => modalRoot != null ? modalRoot.activeSelf : gameObject.activeSelf;

        private void Awake()
        {
            WireListeners();
            if (modalRoot != null && modalRoot != gameObject)
            {
                modalRoot.SetActive(false);
            }
        }

        private void OnEnable()
        {
            SubscribeEvents();
            Refresh();
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
            UnwireListeners();
        }

        private void Update()
        {
            if (!IsOpen)
            {
                return;
            }

            _secondAccumulator += Time.unscaledDeltaTime;
            if (_secondAccumulator >= 1f)
            {
                _secondAccumulator -= 1f;
                RefreshIdleTimerAndPreview();
            }
        }

        public void SetupReferences(
            GameObject root,
            Button closeBtn,
            TMP_Text elapsedTimer,
            TMP_Text idleRate,
            TMP_Text idlePreview,
            Button claimIdleBtn,
            TMP_Text claimIdleBtnLabel,
            TMP_Text quickPreview,
            Button quickEnergyBtn,
            TMP_Text quickEnergyBtnLabel,
            Button quickAdBtn,
            TMP_Text quickAdBtnLabel)
        {
            UnwireListeners();

            modalRoot = root;
            closeButton = closeBtn;
            elapsedTimerText = elapsedTimer;
            idleRateText = idleRate;
            idleRewardPreviewText = idlePreview;
            claimIdleButton = claimIdleBtn;
            claimIdleButtonText = claimIdleBtnLabel;
            quickPatrolPreviewText = quickPreview;
            quickEnergyButton = quickEnergyBtn;
            quickEnergyButtonText = quickEnergyBtnLabel;
            quickAdButton = quickAdBtn;
            quickAdButtonText = quickAdBtnLabel;

            if (Application.isPlaying)
            {
                WireListeners();
            }
        }

        public void OpenModal()
        {
            if (modalRoot != null)
            {
                modalRoot.SetActive(true);
            }
            else
            {
                gameObject.SetActive(true);
            }

            _lastElapsedSeconds = -1;
            Refresh();
        }

        public void CloseModal()
        {
            if (modalRoot != null)
            {
                modalRoot.SetActive(false);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }

        public void Refresh()
        {
            RefreshIdleTimerAndPreview(forceRefresh: true);
            RefreshQuickPatrolSection();
        }

        public void ClaimIdlePatrol()
        {
            IPatrolService patrol = MetaServices.Patrol;
            if (patrol == null)
            {
                return;
            }

            RewardBundle rewards = patrol.ClaimIdlePatrol();
            if (rewards == null || rewards.IsEmpty)
            {
                MetaEvents.RaiseToastRequested("Patrol rewards still accumulating — check back in a moment!");
                return;
            }

            MetaEvents.RaiseRewardPopupRequested(rewards);
            _lastElapsedSeconds = -1;
            Refresh();
        }

        public void ClaimQuickPatrolWithEnergy()
        {
            IPatrolService patrol = MetaServices.Patrol;
            if (patrol == null)
            {
                return;
            }

            if (patrol.QuickPatrolEnergyRemainingToday <= 0)
            {
                MetaEvents.RaiseToastRequested("Daily Energy Quick Patrol limit reached!");
                return;
            }

            if (patrol.TryClaimQuickPatrolWithEnergy(out RewardBundle rewards))
            {
                if (rewards != null && !rewards.IsEmpty)
                {
                    MetaEvents.RaiseRewardPopupRequested(rewards);
                }
                Refresh();
            }
            else
            {
                MetaEvents.RaiseToastRequested("Need " + patrol.QuickPatrolEnergyCost + " Energy for Quick Patrol!");
            }
        }

        public void ClaimQuickPatrolWithAd()
        {
            IPatrolService patrol = MetaServices.Patrol;
            if (patrol == null)
            {
                return;
            }

            if (patrol.QuickPatrolAdRemainingToday <= 0)
            {
                MetaEvents.RaiseToastRequested("Daily Free Ad Quick Patrol already used!");
                return;
            }

            patrol.ClaimQuickPatrolWithAd(rewards =>
            {
                if (rewards != null && !rewards.IsEmpty)
                {
                    MetaEvents.RaiseRewardPopupRequested(rewards);
                }
                Refresh();
            });
        }

        private void RefreshIdleTimerAndPreview(bool forceRefresh = false)
        {
            IPatrolService patrol = MetaServices.Patrol;
            if (patrol == null)
            {
                return;
            }

            long elapsed = patrol.GetCappedPatrolElapsedSeconds();
            if (!forceRefresh && elapsed == _lastElapsedSeconds)
            {
                return;
            }

            _lastElapsedSeconds = elapsed;

            if (elapsedTimerText != null)
            {
                elapsedTimerText.text = "Patrol Time: " + MetaUIHelper.FormatHHMMSS(elapsed);
            }

            if (idleRateText != null)
            {
                IChapterService chapters = MetaServices.Chapters;
                ChapterConfigSO cfg = chapters != null
                    ? chapters.GetChapter(chapters.HighestUnlockedChapter)
                    : null;
                float yieldBonusPct = MetaServices.Stats != null ? MetaServices.Stats.CurrentStats.patrolYieldBonusPct : 0f;
                int goldHr = cfg != null ? Mathf.RoundToInt(cfg.patrolGoldPerHour * (1f + yieldBonusPct)) : 180;
                int xpHr = cfg != null ? Mathf.RoundToInt(cfg.patrolXpPerHour * (1f + yieldBonusPct)) : 25;
                idleRateText.text = string.Format("Yield: {0} Gold/hr  |  {1} XP/hr", MetaUIHelper.FormatExact(goldHr), xpHr);
            }

            RewardBundle preview = patrol.PreviewIdlePatrolRewards();
            bool hasRewards = preview != null && !preview.IsEmpty;

            if (idleRewardPreviewText != null)
            {
                idleRewardPreviewText.text = hasRewards
                    ? MetaUIHelper.FormatRewardSummary(preview, "  |  ")
                    : "Accumulating patrol supplies...";
            }

            if (claimIdleButton != null)
            {
                claimIdleButton.interactable = hasRewards;
            }

            if (claimIdleButtonText != null)
            {
                claimIdleButtonText.text = hasRewards ? "CLAIM" : "PATROLLING...";
            }
        }

        private void RefreshQuickPatrolSection()
        {
            IPatrolService patrol = MetaServices.Patrol;
            if (patrol == null)
            {
                return;
            }

            if (quickPatrolPreviewText != null)
            {
                RewardBundle quickPreview = patrol.PreviewQuickPatrolRewards();
                quickPatrolPreviewText.text = "Instant 300m Yield: " + MetaUIHelper.FormatRewardSummary(quickPreview, "  |  ");
            }

            int energyRem = patrol.QuickPatrolEnergyRemainingToday;
            int energyLimit = patrol.QuickPatrolDailyEnergyLimit;
            if (quickEnergyButtonText != null)
            {
                quickEnergyButtonText.text = string.Format("{0} Energy ({1}/{2})", patrol.QuickPatrolEnergyCost, energyRem, energyLimit);
            }

            if (quickEnergyButton != null)
            {
                quickEnergyButton.interactable = energyRem > 0;
            }

            int adRem = patrol.QuickPatrolAdRemainingToday;
            int adLimit = patrol.QuickPatrolDailyAdLimit;
            if (quickAdButtonText != null)
            {
                quickAdButtonText.text = string.Format("Free Ad ({0}/{1})", adRem, adLimit);
            }

            if (quickAdButton != null)
            {
                quickAdButton.interactable = adRem > 0;
            }
        }

        private void SubscribeEvents()
        {
            if (_subscribed)
            {
                return;
            }

            MetaEvents.OnCurrencyChanged += HandleCurrencyChanged;
            MetaEvents.OnProfileChanged += HandleProfileChanged;
            _subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_subscribed)
            {
                return;
            }

            MetaEvents.OnCurrencyChanged -= HandleCurrencyChanged;
            MetaEvents.OnProfileChanged -= HandleProfileChanged;
            _subscribed = false;
        }

        private void HandleCurrencyChanged(CurrencyType type, int amount)
        {
            if (IsOpen && type == CurrencyType.Energy)
            {
                RefreshQuickPatrolSection();
            }
        }

        private void HandleProfileChanged()
        {
            if (IsOpen)
            {
                Refresh();
            }
        }

        private void WireListeners()
        {
            if (_listenersWired)
            {
                return;
            }

            if (closeButton != null)
            {
                closeButton.onClick.AddListener(CloseModal);
            }

            if (claimIdleButton != null)
            {
                claimIdleButton.onClick.AddListener(ClaimIdlePatrol);
            }

            if (quickEnergyButton != null)
            {
                quickEnergyButton.onClick.AddListener(ClaimQuickPatrolWithEnergy);
            }

            if (quickAdButton != null)
            {
                quickAdButton.onClick.AddListener(ClaimQuickPatrolWithAd);
            }

            _listenersWired = true;
        }

        private void UnwireListeners()
        {
            if (!_listenersWired)
            {
                return;
            }

            if (closeButton != null)
            {
                closeButton.onClick.RemoveListener(CloseModal);
            }

            if (claimIdleButton != null)
            {
                claimIdleButton.onClick.RemoveListener(ClaimIdlePatrol);
            }

            if (quickEnergyButton != null)
            {
                quickEnergyButton.onClick.RemoveListener(ClaimQuickPatrolWithEnergy);
            }

            if (quickAdButton != null)
            {
                quickAdButton.onClick.RemoveListener(ClaimQuickPatrolWithAd);
            }

            _listenersWired = false;
        }
    }
}
