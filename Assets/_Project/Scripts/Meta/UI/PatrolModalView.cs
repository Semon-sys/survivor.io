using System.Collections.Generic;
using SurvivorIO.Meta.Battle;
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
        [SerializeField] private Transform idleRewardGridRoot;
        [SerializeField] private MetaItemSlotUI idleRewardSlotTemplate;
        [SerializeField] private Button claimIdleButton;
        [SerializeField] private TMP_Text claimIdleButtonText;

        [Header("Quick Patrol (300m) Section")]
        [SerializeField] private TMP_Text quickPatrolPreviewText;
        [SerializeField] private Button quickEnergyButton;
        [SerializeField] private TMP_Text quickEnergyButtonText;
        [SerializeField] private Button quickAdButton;
        [SerializeField] private TMP_Text quickAdButtonText;

        private readonly List<MetaItemSlotUI> _pooledPreviewSlots = new List<MetaItemSlotUI>(8);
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

        public void SetupRewardPreviewGrid(Transform gridRoot, MetaItemSlotUI slotTemplate)
        {
            idleRewardGridRoot = gridRoot;
            idleRewardSlotTemplate = slotTemplate;
            if (idleRewardSlotTemplate != null)
            {
                idleRewardSlotTemplate.gameObject.SetActive(false);
            }

            if (Application.isPlaying && IsOpen)
            {
                RefreshIdleTimerAndPreview(forceRefresh: true);
            }
        }

        public void OpenModal()
        {
            GameObject target = modalRoot != null ? modalRoot : gameObject;
            target.SetActive(true);
            transform.SetAsLastSibling();
            if (target != gameObject)
            {
                target.transform.SetAsLastSibling();
            }
            if (target.TryGetComponent(out CanvasGroup cg))
            {
                cg.interactable = true;
                cg.blocksRaycasts = true;
            }

            _lastElapsedSeconds = -1;
            Refresh();
        }

        public void CloseModal()
        {
            MetaUIHelper.PlayUiClick();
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

            // P1-18: PatrolSystem.ClaimIdlePatrol already emits RewardPopup and empty-accumulating toast
            RewardBundle rewards = patrol.ClaimIdlePatrol();
            if (rewards != null && !rewards.IsEmpty)
            {
                MetaUIHelper.PlayClaimSfx();
                _lastElapsedSeconds = -1;
                Refresh();
            }
            else
            {
                MetaUIHelper.PlayUiClick();
            }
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
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("Daily Energy Quick Patrol limit reached!");
                return;
            }

            // P1-18: PatrolSystem.TryClaimQuickPatrolWithEnergy emits RewardPopup & energy error toast
            if (patrol.TryClaimQuickPatrolWithEnergy(out _))
            {
                MetaUIHelper.PlayClaimSfx();
                Refresh();
            }
            else
            {
                MetaUIHelper.PlayUiClick();
            }
        }

        public void ClaimQuickPatrolWithAd()
        {
            MetaUIHelper.PlayUiClick();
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

            // P1-18: PatrolSystem.ClaimQuickPatrolWithAd emits RewardPopup via GrantRewardBundle(rewards, true)
            patrol.ClaimQuickPatrolWithAd(_ =>
            {
                MetaUIHelper.PlayClaimSfx();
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
            bool meetsMinTime = elapsed >= PatrolSystem.MinClaimableSeconds;
            bool canClaim = meetsMinTime && hasRewards;

            PopulateIdlePreviewGrid(preview);

            bool hasVisualGrid = idleRewardGridRoot != null && idleRewardSlotTemplate != null && hasRewards;
            if (idleRewardPreviewText != null)
            {
                idleRewardPreviewText.gameObject.SetActive(!hasVisualGrid);
                if (!hasVisualGrid)
                {
                    idleRewardPreviewText.text = hasRewards
                        ? MetaUIHelper.FormatRewardSummary(preview, "  |  ")
                        : "Accumulating patrol supplies...";
                }
            }

            if (claimIdleButton != null)
            {
                claimIdleButton.interactable = canClaim;
                MetaUIHelper.ApplyButtonColor(claimIdleButton, canClaim ? MetaUIHelper.ColorBtnGreen : MetaUIHelper.ColorBtnDisabled);
            }

            if (claimIdleButtonText != null)
            {
                if (canClaim)
                {
                    claimIdleButtonText.text = "CLAIM";
                }
                else if (!meetsMinTime)
                {
                    long waitSeconds = System.Math.Max(1L, PatrolSystem.MinClaimableSeconds - elapsed);
                    claimIdleButtonText.text = "WAIT " + waitSeconds + "s";
                }
                else
                {
                    claimIdleButtonText.text = "PATROLLING...";
                }
            }
        }

        private void PopulateIdlePreviewGrid(RewardBundle preview)
        {
            if (idleRewardGridRoot == null || idleRewardSlotTemplate == null)
            {
                return;
            }

            idleRewardSlotTemplate.gameObject.SetActive(false);
            int slotCursor = 0;

            if (preview != null && preview.currencies != null)
            {
                for (int i = 0; i < preview.currencies.Count; i++)
                {
                    CurrencyAmount entry = preview.currencies[i];
                    if (entry.amount <= 0)
                    {
                        continue;
                    }

                    MetaItemSlotUI slot = GetOrCreatePreviewSlot(slotCursor++);
                    slot.BindCurrencyReward(entry.currency, entry.amount, MetaUIHelper.GetCurrencyIcon(entry.currency));
                }
            }

            if (preview != null && preview.equipmentDrops != null)
            {
                for (int i = 0; i < preview.equipmentDrops.Count; i++)
                {
                    EquipmentRewardGrant drop = preview.equipmentDrops[i];
                    EquipmentItemSO def = MetaServices.Database != null
                        ? MetaServices.Database.FindEquipment(drop.itemId)
                        : MetaServices.Equipment?.GetDefinition(drop.itemId);
                    MetaItemSlotUI slot = GetOrCreatePreviewSlot(slotCursor++);
                    slot.BindEquipmentReward(drop, def);
                }
            }

            for (int i = slotCursor; i < _pooledPreviewSlots.Count; i++)
            {
                if (_pooledPreviewSlots[i] != null)
                {
                    _pooledPreviewSlots[i].gameObject.SetActive(false);
                }
            }
        }

        private MetaItemSlotUI GetOrCreatePreviewSlot(int index)
        {
            while (_pooledPreviewSlots.Count <= index)
            {
                MetaItemSlotUI instance = Instantiate(idleRewardSlotTemplate, idleRewardGridRoot);
                _pooledPreviewSlots.Add(instance);
            }

            MetaItemSlotUI slot = _pooledPreviewSlots[index];
            slot.gameObject.SetActive(true);
            return slot;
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
            bool canAffordEnergy = MetaServices.TimeEnergy == null || MetaServices.TimeEnergy.CanAffordEnergy(patrol.QuickPatrolEnergyCost);
            if (quickEnergyButtonText != null)
            {
                quickEnergyButtonText.text = string.Format("{0} Energy ({1}/{2})", patrol.QuickPatrolEnergyCost, energyRem, energyLimit);
            }

            if (quickEnergyButton != null)
            {
                quickEnergyButton.interactable = energyRem > 0;
                MetaUIHelper.ApplyButtonColor(
                    quickEnergyButton,
                    (energyRem > 0 && canAffordEnergy) ? MetaUIHelper.ColorBtnGold : MetaUIHelper.ColorBtnDisabled);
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
                MetaUIHelper.ApplyButtonColor(
                    quickAdButton,
                    adRem > 0 ? MetaUIHelper.ColorBtnGreen : MetaUIHelper.ColorBtnDisabled);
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
