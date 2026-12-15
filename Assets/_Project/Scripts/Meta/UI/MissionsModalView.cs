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
        [SerializeField] private Color activeTabColor = new Color(0.98f, 0.72f, 0.18f, 1f);
        [SerializeField] private Color inactiveTabColor = new Color(0.20f, 0.24f, 0.32f, 1f);

        [Header("Activity Progress & 5 Milestone Chests")]
        [SerializeField] private TMP_Text activityPointsText;
        [SerializeField] private Image activityProgressFill;
        [SerializeField] private Button[] chestButtons = new Button[5];
        [SerializeField] private TMP_Text[] chestLabels = new TMP_Text[5];
        [SerializeField] private Image[] chestImages = new Image[5];
        [SerializeField] private Color chestLockedColor = new Color(0.32f, 0.36f, 0.44f, 1f);
        [SerializeField] private Color chestClaimableColor = new Color(0.98f, 0.78f, 0.20f, 1f);
        [SerializeField] private Color chestClaimedColor = new Color(0.28f, 0.78f, 0.42f, 1f);

        [Header("Mission Rows")]
        [SerializeField] private Transform missionListContainer;
        [SerializeField] private MetaCardRowUI missionRowTemplate;

        private readonly List<MetaCardRowUI> _pooledRows = new List<MetaCardRowUI>(12);
        private UnityAction[] _chestActions;
        private bool _showingWeekly;
        private bool _subscribed;
        private bool _listenersWired;

        public bool IsOpen => modalRoot != null ? modalRoot.activeSelf : gameObject.activeSelf;
        public bool IsShowingWeekly => _showingWeekly;

        private void Awake()
        {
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

            if (missionRowTemplate != null)
            {
                missionRowTemplate.gameObject.SetActive(false);
            }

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

        public void SelectMode(bool weekly)
        {
            _showingWeekly = weekly;
            Refresh();
        }

        public void Refresh()
        {
            RefreshTabHighlight();
            RefreshActivityBarAndChests();
            RefreshMissionList();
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
                MetaEvents.RaiseToastRequested("Activity chest (" + threshold + " pts) already claimed.");
                return;
            }

            if (!missions.CanClaimActivityChest(_showingWeekly, threshold))
            {
                MetaEvents.RaiseToastRequested("Earn " + threshold + " Activity Points to unlock this chest!");
                return;
            }

            if (missions.TryClaimActivityChest(_showingWeekly, threshold, out RewardBundle rewards))
            {
                if (rewards != null && !rewards.IsEmpty)
                {
                    MetaEvents.RaiseRewardPopupRequested(rewards);
                }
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

            if (missions.TryClaimMission(missionId, out RewardBundle rewards))
            {
                if (rewards != null && !rewards.IsEmpty)
                {
                    MetaEvents.RaiseRewardPopupRequested(rewards);
                }
                Refresh();
            }
        }

        private void RefreshTabHighlight()
        {
            if (dailyTabBg != null)
            {
                dailyTabBg.color = !_showingWeekly ? activeTabColor : inactiveTabColor;
            }

            if (weeklyTabBg != null)
            {
                weeklyTabBg.color = _showingWeekly ? activeTabColor : inactiveTabColor;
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
                    string capturedId = cfg.missionId;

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
                                MetaEvents.RaiseToastRequested("Complete \"" + cfg.title + "\" to claim!");
                            }
                        },
                        Mathf.Clamp01((float)progress / target),
                        "+" + cfg.activityPoints + " pts",
                        claimed ? new Color(0.16f, 0.22f, 0.20f, 0.9f) : new Color(0.17f, 0.21f, 0.29f, 0.95f));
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
