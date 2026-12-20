using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Daily & Weekly Missions modal view.
    /// Displays Daily/Weekly mode tabs, Activity Point progress bar + 5 milestone chests (20/40/60/80/100),
    /// and pooled mission rows with live progress bars and Claim buttons.
    /// </summary>
    public sealed class MissionsModalView : MonoBehaviour
    {
        private static readonly int[] ChestThresholds = new int[] { 20, 40, 60, 80, 100 };

        [Header("Root & Mode Tabs")]
        [SerializeField] private GameObject modalRoot;
        [SerializeField] private Button closeButton;
        [SerializeField] private Button dailyTabButton;
        [SerializeField] private Button weeklyTabButton;
        [SerializeField] private Image dailyTabBg;
        [SerializeField] private Image weeklyTabBg;
        [SerializeField] private Sprite tabActiveSprite;
        [SerializeField] private Sprite tabInactiveSprite;
        [SerializeField] private Color activeTabColor = new Color(0.32f, 0.35f, 0.41f, 0.98f);
        [SerializeField] private Color inactiveTabColor = new Color(0.11f, 0.12f, 0.15f, 0.92f);

        [Header("Activity Progress & 5 Milestone Chests")]
        [SerializeField] private TMP_Text activityPointsText;
        [SerializeField] private Image activityProgressFill;
        [SerializeField] private Button[] chestButtons = new Button[5];
        [SerializeField] private TMP_Text[] chestLabels = new TMP_Text[5];
        [SerializeField] private Image[] chestImages = new Image[5];
        [SerializeField] private Color chestLockedColor = new Color(0.14f, 0.15f, 0.18f, 0.92f);
        [SerializeField] private Color chestClaimableColor = new Color(0.45f, 0.48f, 0.54f, 0.98f);
        [SerializeField] private Color chestClaimedColor = new Color(0.28f, 0.31f, 0.36f, 0.95f);

        [Header("Mission Rows & Claim All")]
        [SerializeField] private Transform missionListContainer;
        [SerializeField] private MetaCardRowUI missionRowTemplate;
        [SerializeField] private Button claimAllButton;
        [SerializeField] private TMP_Text claimAllButtonText;

        private readonly List<MetaCardRowUI> _pooledRows = new List<MetaCardRowUI>(12);
        private UnityAction[] _chestActions;
        private bool _showingWeekly;
        private bool _subscribed;
        private bool _listenersWired;

        public bool IsOpen => modalRoot != null ? modalRoot.activeSelf : gameObject.activeSelf;
        public bool IsShowingWeekly => _showingWeekly;

        private void Awake()
        {
            CaptureInitialTabSprites();
            WireListeners();
            if (missionRowTemplate != null)
            {
                missionRowTemplate.gameObject.SetActive(false);
            }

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

        public void SetupReferences(
            GameObject root,
            Button closeBtn,
            Button dailyBtn,
            Button weeklyBtn,
            Image dailyBg,
            Image weeklyBg,
            TMP_Text activityPtsLabel,
            Image activityFillImg,
            Button[] milestoneChestBtns,
            TMP_Text[] milestoneChestLabels,
            Image[] milestoneChestImgs,
            Transform listContainer,
            MetaCardRowUI rowTemplate)
        {
            UnwireListeners();

            modalRoot = root;
            closeButton = closeBtn;
            dailyTabButton = dailyBtn;
            weeklyTabButton = weeklyBtn;
            dailyTabBg = dailyBg;
            weeklyTabBg = weeklyBg;
            activityPointsText = activityPtsLabel;
            activityProgressFill = activityFillImg;
            chestButtons = milestoneChestBtns;
            chestLabels = milestoneChestLabels;
            chestImages = milestoneChestImgs;
            missionListContainer = listContainer;
            missionRowTemplate = rowTemplate;
            CaptureInitialTabSprites();

            if (missionRowTemplate != null)
            {
                missionRowTemplate.gameObject.SetActive(false);
            }

            if (Application.isPlaying)
            {
                WireListeners();
            }
        }

        public void SetupTabSprites(Sprite activeSprite, Sprite inactiveSprite)
        {
            tabActiveSprite = activeSprite;
            tabInactiveSprite = inactiveSprite;
            if (Application.isPlaying)
            {
                RefreshTabHighlight();
            }
        }

        public void SetupClaimAllButton(Button btn, TMP_Text label = null)
        {
            UnwireListeners();
            claimAllButton = btn;
            claimAllButtonText = label;
            if (Application.isPlaying)
            {
                WireListeners();
                RefreshClaimAllButton();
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

        public void SelectMode(bool weekly)
        {
            if (_showingWeekly != weekly)
            {
                MetaUIHelper.PlayTabSwitchSfx();
            }
            _showingWeekly = weekly;
            Refresh();
        }

        public void Refresh()
        {
            RefreshTabHighlight();
            RefreshActivityBarAndChests();
            RefreshMissionList();
            RefreshClaimAllButton();
        }

        public void ClaimAllAvailable()
        {
            IMissionService missions = MetaServices.Missions;
            MetaGameDatabaseSO db = MetaServices.Database;
            if (missions == null)
            {
                return;
            }

            int claimedCount = 0;

            if (db != null && db.missionConfigs != null)
            {
                for (int i = 0; i < db.missionConfigs.Length; i++)
                {
                    MissionConfigSO cfg = db.missionConfigs[i];
                    if (cfg == null || cfg.isWeekly != _showingWeekly)
                    {
                        continue;
                    }

                    if (missions.CanClaimMission(cfg.missionId) && missions.TryClaimMission(cfg.missionId, out _))
                    {
                        claimedCount++;
                    }
                }
            }

            for (int i = 0; i < ChestThresholds.Length; i++)
            {
                int threshold = ChestThresholds[i];
                if (missions.CanClaimActivityChest(_showingWeekly, threshold)
                    && missions.TryClaimActivityChest(_showingWeekly, threshold, out _))
                {
                    claimedCount++;
                }
            }

            if (claimedCount > 0)
            {
                MetaUIHelper.PlayClaimSfx();
                MetaEvents.RaiseToastRequested("Claimed " + claimedCount + " mission reward(s)!");
                Refresh();
            }
            else
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("No completed missions ready to claim yet.");
            }
        }

        public void ClaimActivityChest(int chestIndex)
        {
            if (chestIndex < 0 || chestIndex >= ChestThresholds.Length)
            {
                return;
            }

            IMissionService missions = MetaServices.Missions;
            if (missions == null)
            {
                return;
            }

            int threshold = ChestThresholds[chestIndex];
            if (missions.IsActivityChestClaimed(_showingWeekly, threshold))
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("Activity chest (" + threshold + " pts) already claimed.");
                return;
            }

            if (!missions.CanClaimActivityChest(_showingWeekly, threshold))
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("Earn " + threshold + " Activity Points to unlock this chest!");
                return;
            }

            // P1-18: MissionSystem.TryClaimActivityChest emits RewardPopup via GrantRewardBundle(rewards, true)
            if (missions.TryClaimActivityChest(_showingWeekly, threshold, out _))
            {
                MetaUIHelper.PlayClaimSfx();
                Refresh();
            }
        }

        public void ClaimMission(string missionId)
        {
            IMissionService missions = MetaServices.Missions;
            if (missions == null || string.IsNullOrEmpty(missionId))
            {
                return;
            }

            // P1-18: MissionSystem.TryClaimMission emits RewardPopup via GrantRewardBundle(rewards, true)
            if (missions.TryClaimMission(missionId, out _))
            {
                MetaUIHelper.PlayClaimSfx();
                Refresh();
            }
        }

        private void NavigateToMissionObjective(MissionConfigSO cfg)
        {
            CloseModal();
            if (cfg == null)
            {
                return;
            }

            switch (cfg.missionType)
            {
                case MissionType.OpenChests:
                case MissionType.WatchAd:
                    MetaEvents.RaiseNavigateTabRequested(MetaNavigationController.TabShop);
                    break;
                case MissionType.UpgradeGear:
                    MetaEvents.RaiseNavigateTabRequested(MetaNavigationController.TabEquipment);
                    break;
                case MissionType.DoQuickPatrol:
                    MetaEvents.RaiseNavigateTabRequested(MetaNavigationController.TabBattle);
                    Transform root = transform.root != null ? transform.root : transform;
                    PatrolModalView patrol = root.GetComponentInChildren<PatrolModalView>(true);
                    if (patrol != null)
                    {
                        patrol.OpenModal();
                    }
                    break;
                case MissionType.KillEnemies:
                case MissionType.PlayBattle:
                default:
                    MetaEvents.RaiseNavigateTabRequested(MetaNavigationController.TabBattle);
                    break;
            }
        }

        private void RefreshTabHighlight()
        {
            bool hasBothSprites = tabActiveSprite != null && tabInactiveSprite != null;
            if (dailyTabBg != null)
            {
                if (hasBothSprites)
                {
                    dailyTabBg.sprite = !_showingWeekly ? tabActiveSprite : tabInactiveSprite;
                    dailyTabBg.color = !_showingWeekly ? MetaUIHelper.ColorTabSpriteActive : MetaUIHelper.ColorTabSpriteInactive;
                }
                else
                {
                    dailyTabBg.color = !_showingWeekly ? activeTabColor : inactiveTabColor;
                }
            }

            if (weeklyTabBg != null)
            {
                if (hasBothSprites)
                {
                    weeklyTabBg.sprite = _showingWeekly ? tabActiveSprite : tabInactiveSprite;
                    weeklyTabBg.color = _showingWeekly ? MetaUIHelper.ColorTabSpriteActive : MetaUIHelper.ColorTabSpriteInactive;
                }
                else
                {
                    weeklyTabBg.color = _showingWeekly ? activeTabColor : inactiveTabColor;
                }
            }
        }

        private void CaptureInitialTabSprites()
        {
            if (tabActiveSprite == null && dailyTabBg != null)
            {
                tabActiveSprite = dailyTabBg.sprite;
            }

            if (tabInactiveSprite == null && weeklyTabBg != null && weeklyTabBg.sprite != tabActiveSprite)
            {
                tabInactiveSprite = weeklyTabBg.sprite;
            }
        }

        private void RefreshClaimAllButton()
        {
            if (claimAllButton == null)
            {
                return;
            }

            IMissionService missions = MetaServices.Missions;
            MetaGameDatabaseSO db = MetaServices.Database;
            bool anyClaimable = false;

            if (missions != null)
            {
                if (db != null && db.missionConfigs != null)
                {
                    for (int i = 0; i < db.missionConfigs.Length; i++)
                    {
                        MissionConfigSO cfg = db.missionConfigs[i];
                        if (cfg != null && cfg.isWeekly == _showingWeekly && missions.CanClaimMission(cfg.missionId))
                        {
                            anyClaimable = true;
                            break;
                        }
                    }
                }

                if (!anyClaimable)
                {
                    for (int i = 0; i < ChestThresholds.Length; i++)
                    {
                        if (missions.CanClaimActivityChest(_showingWeekly, ChestThresholds[i]))
                        {
                            anyClaimable = true;
                            break;
                        }
                    }
                }
            }

            claimAllButton.interactable = anyClaimable;
            MetaUIHelper.ApplyButtonColor(claimAllButton, anyClaimable ? MetaUIHelper.ColorBtnGreen : MetaUIHelper.ColorBtnDisabled);
            if (claimAllButtonText != null)
            {
                claimAllButtonText.text = anyClaimable ? "CLAIM ALL" : "ALL CLAIMED";
            }
        }

        private void RefreshActivityBarAndChests()
        {
            IMissionService missions = MetaServices.Missions;
            int points = missions != null
                ? (_showingWeekly ? missions.WeeklyActivityPoints : missions.DailyActivityPoints)
                : 0;

            if (activityPointsText != null)
            {
                activityPointsText.text = (_showingWeekly ? "Weekly Activity: " : "Daily Activity: ") + points + " / 100";
            }

            if (activityProgressFill != null)
            {
                activityProgressFill.fillAmount = Mathf.Clamp01(points / 100f);
            }

            for (int i = 0; i < ChestThresholds.Length; i++)
            {
                int threshold = ChestThresholds[i];
                bool claimed = missions != null && missions.IsActivityChestClaimed(_showingWeekly, threshold);
                bool claimable = missions != null && missions.CanClaimActivityChest(_showingWeekly, threshold);

                if (chestLabels != null && i < chestLabels.Length && chestLabels[i] != null)
                {
                    string state = claimed ? "OK" : (claimable ? "OPEN" : threshold.ToString());
                    chestLabels[i].text = state;
                }

                if (chestImages != null && i < chestImages.Length && chestImages[i] != null)
                {
                    chestImages[i].color = claimed
                        ? chestClaimedColor
                        : (claimable ? chestClaimableColor : chestLockedColor);
                }
            }
        }

        private void RefreshMissionList()
        {
            if (missionListContainer == null || missionRowTemplate == null)
            {
                return;
            }

            MetaGameDatabaseSO db = MetaServices.Database;
            IMissionService missions = MetaServices.Missions;
            MissionConfigSO[] configs = db != null ? db.missionConfigs : null;

            int activeIndex = 0;
            if (configs != null)
            {
                for (int i = 0; i < configs.Length; i++)
                {
                    MissionConfigSO cfg = configs[i];
                    if (cfg == null || cfg.isWeekly != _showingWeekly)
                    {
                        continue;
                    }

                    MetaCardRowUI row = GetOrCreateRow(activeIndex++);
                    int progress = missions != null ? missions.GetMissionProgress(cfg.missionId) : 0;
                    int target = Mathf.Max(1, cfg.targetCount);
                    bool claimed = missions != null && missions.IsMissionClaimed(cfg.missionId);
                    bool canClaim = missions != null && missions.CanClaimMission(cfg.missionId);

                    string subtitle = string.Format("Progress: {0}/{1}  |  +{2} Activity", Mathf.Min(progress, target), target, cfg.activityPoints);
                    string detail = string.Format("Reward: +{0} Gold, +{1} Gems", cfg.goldReward, cfg.gemReward);
                    string btnLabel = claimed ? "CLAIMED" : (canClaim ? "CLAIM" : "GO");
                    Color btnColor = claimed
                        ? MetaUIHelper.ColorBtnDisabled
                        : (canClaim ? MetaUIHelper.ColorBtnGreen : MetaUIHelper.ColorBtnBlue);
                    string capturedId = cfg.missionId;
                    MissionConfigSO capturedCfg = cfg;
                    Sprite missionIcon = db != null && db.iconMission != null
                        ? db.iconMission
                        : MetaUIHelper.GetCurrencyIcon(cfg.gemReward > 0 ? CurrencyType.Gems : CurrencyType.Gold);

                    row.Bind(
                        cfg.title,
                        subtitle,
                        detail,
                        btnLabel,
                        !claimed,
                        () =>
                        {
                            if (canClaim)
                            {
                                ClaimMission(capturedId);
                            }
                            else
                            {
                                NavigateToMissionObjective(capturedCfg);
                            }
                        },
                        Mathf.Clamp01((float)progress / target),
                        "+" + cfg.activityPoints + " pts",
                        claimed ? MetaUIHelper.ColorCardGlassDim : MetaUIHelper.ColorCardGlassActive,
                        missionIcon,
                        btnColor);
                }
            }

            for (int i = activeIndex; i < _pooledRows.Count; i++)
            {
                if (_pooledRows[i] != null)
                {
                    _pooledRows[i].gameObject.SetActive(false);
                }
            }
        }

        private MetaCardRowUI GetOrCreateRow(int index)
        {
            while (_pooledRows.Count <= index)
            {
                MetaCardRowUI instance = Instantiate(missionRowTemplate, missionListContainer);
                _pooledRows.Add(instance);
            }

            MetaCardRowUI row = _pooledRows[index];
            row.gameObject.SetActive(true);
            return row;
        }

        private void SubscribeEvents()
        {
            if (_subscribed)
            {
                return;
            }

            MetaEvents.OnRedDotsUpdated += HandleRefreshEvent;
            MetaEvents.OnProfileChanged += HandleRefreshEvent;
            _subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_subscribed)
            {
                return;
            }

            MetaEvents.OnRedDotsUpdated -= HandleRefreshEvent;
            MetaEvents.OnProfileChanged -= HandleRefreshEvent;
            _subscribed = false;
        }

        private void HandleRefreshEvent()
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

            if (dailyTabButton != null)
            {
                dailyTabButton.onClick.AddListener(SelectDaily);
            }

            if (weeklyTabButton != null)
            {
                weeklyTabButton.onClick.AddListener(SelectWeekly);
            }

            if (claimAllButton != null)
            {
                claimAllButton.onClick.AddListener(ClaimAllAvailable);
            }

            if (chestButtons != null)
            {
                _chestActions = new UnityAction[chestButtons.Length];
                for (int i = 0; i < chestButtons.Length; i++)
                {
                    if (chestButtons[i] != null)
                    {
                        int captured = i;
                        UnityAction action = () => ClaimActivityChest(captured);
                        _chestActions[i] = action;
                        chestButtons[i].onClick.AddListener(action);
                    }
                }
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

            if (dailyTabButton != null)
            {
                dailyTabButton.onClick.RemoveListener(SelectDaily);
            }

            if (weeklyTabButton != null)
            {
                weeklyTabButton.onClick.RemoveListener(SelectWeekly);
            }

            if (claimAllButton != null)
            {
                claimAllButton.onClick.RemoveListener(ClaimAllAvailable);
            }

            if (chestButtons != null && _chestActions != null)
            {
                int len = Mathf.Min(chestButtons.Length, _chestActions.Length);
                for (int i = 0; i < len; i++)
                {
                    if (chestButtons[i] != null && _chestActions[i] != null)
                    {
                        chestButtons[i].onClick.RemoveListener(_chestActions[i]);
                    }
                }
            }

            _listenersWired = false;
        }

        private void SelectDaily() => SelectMode(false);
        private void SelectWeekly() => SelectMode(true);
    }
}
