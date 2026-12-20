using SurvivorIO.Meta.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Center Battle tab controller.
    /// Displays Chapter selection carousel, 3 survival milestone chests (5m/10m/15m),
    /// Patrol & Quick Patrol buttons with live HH:MM:SS elapsed timer and red dot,
    /// prominent START button (5 Energy), and side shortcut buttons (Settings, Mail, Missions, 7-Day Login).
    /// </summary>
    public sealed class BattleTabView : MonoBehaviour
    {
        private static readonly string[] BiomeNames =
        {
            "Urban Asphalt",
            "Neon Sewer",
            "Wasteland Sand",
            "Bio-Lab Grid",
            "Frozen Highway",
            "Citadel Floor"
        };

        private static readonly Color[] BiomeAccentColors =
        {
            new Color(0.12f, 0.13f, 0.16f, 0.96f),
            new Color(0.13f, 0.15f, 0.18f, 0.96f),
            new Color(0.15f, 0.15f, 0.17f, 0.96f),
            new Color(0.13f, 0.14f, 0.18f, 0.96f),
            new Color(0.14f, 0.16f, 0.20f, 0.96f),
            new Color(0.16f, 0.16f, 0.19f, 0.96f)
        };

        [Header("Chapter Card")]
        [SerializeField] private TMP_Text chapterNumberText;
        [SerializeField] private TMP_Text chapterNameText;
        [SerializeField] private TMP_Text chapterSubtitleText;
        [SerializeField] private TMP_Text chapterBestRecordText;
        [SerializeField] private TMP_Text chapterPreviewText;
        [SerializeField] private Image chapterBiomeBannerImage;
        [SerializeField] private TMP_Text chapterBiomeTagText;
        [SerializeField] private Button prevChapterButton;
        [SerializeField] private Button nextChapterButton;

        [Header("Active Hero & Companion Preview")]
        [SerializeField] private Image activeHeroPreviewImage;
        [SerializeField] private TMP_Text activeLoadoutBadgeText;

        [Header("Survival Milestone Chests (5m, 10m, 15m)")]
        [SerializeField] private Button[] milestoneButtons = new Button[3];
        [SerializeField] private TMP_Text[] milestoneLabels = new TMP_Text[3];
        [SerializeField] private Image[] milestoneIcons = new Image[3];
        [SerializeField] private Color milestoneLockedColor = new Color(0.14f, 0.15f, 0.18f, 0.92f);
        [SerializeField] private Color milestoneClaimableColor = new Color(0.45f, 0.48f, 0.54f, 0.98f);
        [SerializeField] private Color milestoneClaimedColor = new Color(0.28f, 0.31f, 0.36f, 0.95f);

        [Header("Patrol & Start")]
        [SerializeField] private Button patrolButton;
        [SerializeField] private TMP_Text patrolTimerText;
        [SerializeField] private GameObject patrolRedDot;
        [SerializeField] private Button quickPatrolButton;
        [SerializeField] private Button startBattleButton;
        [SerializeField] private TMP_Text startBattleLabelText;
        [SerializeField] private Button unlimitedModeButton;

        [Header("Side Shortcuts")]
        [SerializeField] private Button settingsButton;
        [SerializeField] private Button mailButton;
        [SerializeField] private GameObject mailRedDot;
        [SerializeField] private Button missionsButton;
        [SerializeField] private GameObject missionsRedDot;
        [SerializeField] private Button loginButton;
        [SerializeField] private GameObject loginRedDot;

        [Header("Modal Views")]
        [SerializeField] private PatrolModalView patrolModal;
        [SerializeField] private MissionsModalView missionsModal;
        [SerializeField] private MailAndLoginModalView mailAndLoginModal;
        [SerializeField] private SettingsModalView settingsModal;

        private UnityAction[] _milestoneActions;
        private bool _subscribed;
        private bool _listenersWired;
        private float _timerAccumulator;
        private long _lastDisplayedPatrolSeconds = -1;

        private void Awake()
        {
            WireListeners();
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
            _timerAccumulator += Time.unscaledDeltaTime;
            if (_timerAccumulator >= 1f)
            {
                _timerAccumulator -= 1f;
                RefreshPatrolTimerOnly();
            }
        }

        public void SetupReferences(
            TMP_Text chapterNum,
            TMP_Text chapterName,
            TMP_Text chapterSubtitle,
            TMP_Text bestRecord,
            TMP_Text chapterPreview,
            Button prevChapterBtn,
            Button nextChapterBtn,
            Button[] milestoneBtns,
            TMP_Text[] milestoneLbls,
            Image[] milestoneIconImgs,
            Button patrolBtn,
            TMP_Text patrolTimerLbl,
            GameObject patrolDot,
            Button quickPatrolBtn,
            Button startBtn,
            TMP_Text startLabel,
            Button settingsBtn,
            Button mailBtn,
            GameObject mailDot,
            Button missionsBtn,
            GameObject missionsDot,
            Button loginBtn,
            GameObject loginDot,
            PatrolModalView patrolModalView,
            MissionsModalView missionsModalView,
            MailAndLoginModalView mailLoginModalView,
            SettingsModalView settingsModalView)
        {
            UnwireListeners();

            chapterNumberText = chapterNum;
            chapterNameText = chapterName;
            chapterSubtitleText = chapterSubtitle;
            chapterBestRecordText = bestRecord;
            chapterPreviewText = chapterPreview;
            prevChapterButton = prevChapterBtn;
            nextChapterButton = nextChapterBtn;

            milestoneButtons = milestoneBtns;
            milestoneLabels = milestoneLbls;
            milestoneIcons = milestoneIconImgs;

            patrolButton = patrolBtn;
            patrolTimerText = patrolTimerLbl;
            patrolRedDot = patrolDot;
            quickPatrolButton = quickPatrolBtn;
            startBattleButton = startBtn;
            startBattleLabelText = startLabel;

            settingsButton = settingsBtn;
            mailButton = mailBtn;
            mailRedDot = mailDot;
            missionsButton = missionsBtn;
            missionsRedDot = missionsDot;
            loginButton = loginBtn;
            loginRedDot = loginDot;

            patrolModal = patrolModalView;
            missionsModal = missionsModalView;
            mailAndLoginModal = mailLoginModalView;
            settingsModal = settingsModalView;

            if (Application.isPlaying)
            {
                WireListeners();
                Refresh();
            }
        }

        public void SetupHeroPreviewReferences(Image heroImg, TMP_Text loadoutBadge)
        {
            activeHeroPreviewImage = heroImg;
            activeLoadoutBadgeText = loadoutBadge;

            if (Application.isPlaying)
            {
                RefreshHeroPreview();
            }
        }

        public void SetupBiomePreview(Image biomeBannerImage, TMP_Text biomeTagLabel)
        {
            chapterBiomeBannerImage = biomeBannerImage;
            chapterBiomeTagText = biomeTagLabel;

            if (Application.isPlaying)
            {
                RefreshChapterCard();
            }
        }

        public void Refresh()
        {
            RefreshChapterCard();
            RefreshHeroPreview();
            RefreshMilestones();
            RefreshStartButton();
            RefreshRedDots();
            _lastDisplayedPatrolSeconds = -1;
            RefreshPatrolTimerOnly();
        }

        public void SelectPreviousChapter()
        {
            MetaUIHelper.PlayUiClick();
            IChapterService chapters = MetaServices.Chapters;
            if (chapters == null)
            {
                return;
            }

            if (chapters.SelectedChapterIndex > 1)
            {
                chapters.SelectChapter(chapters.SelectedChapterIndex - 1);
                Refresh();
            }
        }

        public void SelectNextChapter()
        {
            MetaUIHelper.PlayUiClick();
            IChapterService chapters = MetaServices.Chapters;
            if (chapters == null)
            {
                return;
            }

            int next = chapters.SelectedChapterIndex + 1;
            if (next <= chapters.HighestUnlockedChapter && next <= chapters.ChapterCount)
            {
                chapters.SelectChapter(next);
                Refresh();
            }
            else if (next <= chapters.ChapterCount)
            {
                MetaEvents.RaiseToastRequested("Clear Chapter " + chapters.HighestUnlockedChapter + " to unlock Chapter " + next + "!");
            }
        }

        public void ClaimMilestone(int milestoneIndex)
        {
            IChapterService chapters = MetaServices.Chapters;
            if (chapters == null)
            {
                return;
            }

            int selected = chapters.SelectedChapterIndex;
            if (chapters.IsMilestoneClaimed(selected, milestoneIndex))
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("Milestone chest already claimed.");
                return;
            }

            if (!chapters.IsMilestoneUnlocked(selected, milestoneIndex))
            {
                MetaUIHelper.PlayUiClick();
                ChapterConfigSO config = chapters.GetSelectedChapter();
                float mins = config != null && config.milestoneMinutes != null && milestoneIndex < config.milestoneMinutes.Length
                    ? config.milestoneMinutes[milestoneIndex]
                    : (milestoneIndex + 1) * 5f;
                MetaEvents.RaiseToastRequested("Survive " + Mathf.RoundToInt(mins) + " minutes in Chapter " + selected + " to unlock!");
                return;
            }

            // P1-18: ChapterManager.TryClaimMilestone already emits RewardPopup via GrantRewardBundle(..., true)
            if (chapters.TryClaimMilestone(selected, milestoneIndex, out _))
            {
                MetaUIHelper.PlayClaimSfx();
                Refresh();
            }
        }

        public void StartSelectedChapter()
        {
            MetaUIHelper.PlayUiClick();
            IChapterService chapters = MetaServices.Chapters;
            if (chapters == null)
            {
                MetaEvents.RaiseToastRequested("Chapter service not ready.");
                return;
            }

            // P1-18: ChapterManager.TryStartSelectedChapter already raises exact locked-chapter / energy toasts
            chapters.TryStartSelectedChapter();
        }

        public void OpenPatrolModal()
        {
            MetaUIHelper.PlayUiClick();
            if (patrolModal != null)
            {
                patrolModal.OpenModal();
            }
            else
            {
                MetaEvents.RaiseToastRequested("Patrol Earnings panel is loading.");
            }
        }

        public void OpenMissionsModal()
        {
            MetaUIHelper.PlayUiClick();
            if (missionsModal != null)
            {
                missionsModal.OpenModal();
            }
            else
            {
                MetaEvents.RaiseToastRequested("Missions panel is loading.");
            }
        }

        public void OpenMailModal()
        {
            MetaUIHelper.PlayUiClick();
            if (mailAndLoginModal != null)
            {
                mailAndLoginModal.OpenMail();
            }
            else
            {
                MetaEvents.RaiseToastRequested("Mailbox is loading.");
            }
        }

        public void OpenLoginModal()
        {
            MetaUIHelper.PlayUiClick();
            if (mailAndLoginModal != null)
            {
                mailAndLoginModal.OpenLogin();
            }
            else
            {
                MetaEvents.RaiseToastRequested("7-Day Login panel is loading.");
            }
        }

        public void OpenSettingsModal()
        {
            MetaUIHelper.PlayUiClick();
            if (settingsModal != null)
            {
                settingsModal.OpenModal();
            }
            else
            {
                MetaEvents.RaiseToastRequested("Settings panel is loading.");
            }
        }

        private void RefreshChapterCard()
        {
            IChapterService chapters = MetaServices.Chapters;
            ChapterConfigSO cfg = chapters != null ? chapters.GetSelectedChapter() : null;
            int index = chapters != null ? chapters.SelectedChapterIndex : 1;

            if (chapterNumberText != null)
            {
                chapterNumberText.text = "CHAPTER " + index;
            }

            if (chapterNameText != null)
            {
                chapterNameText.text = cfg != null ? cfg.chapterName : "Urban Outskirts";
            }

            if (chapterSubtitleText != null)
            {
                chapterSubtitleText.text = cfg != null ? cfg.subtitle : "Survive the outbreak.";
            }

            if (chapterBestRecordText != null)
            {
                float bestSec = 0f;
                bool cleared = false;
                ISaveService save = MetaServices.Save;
                if (save != null && save.IsLoaded && save.Data?.profile?.chapterRecords != null)
                {
                    var records = save.Data.profile.chapterRecords;
                    for (int i = 0; i < records.Count; i++)
                    {
                        if (records[i].chapterIndex == index)
                        {
                            bestSec = records[i].bestSurvivalSeconds;
                            cleared = records[i].cleared;
                            break;
                        }
                    }
                }

                string timeStr = MetaUIHelper.FormatMMSS(Mathf.FloorToInt(bestSec));
                chapterBestRecordText.text = cleared
                    ? "Best: " + timeStr + " (CLEARED)"
                    : "Best Survival: " + timeStr;
            }

            if (chapterPreviewText != null && cfg != null)
            {
                chapterPreviewText.text = string.Format(
                    "Difficulty x{0:0.0}  |  Gold +{1}  |  Patrol {2}/hr",
                    cfg.difficultyHpMult,
                    MetaUIHelper.FormatExact(cfg.baseGoldReward),
                    MetaUIHelper.FormatExact(cfg.patrolGoldPerHour));
            }

            int biomeIdx = Mathf.Clamp(index - 1, 0, BiomeNames.Length - 1);
            if (chapterBiomeBannerImage != null)
            {
                chapterBiomeBannerImage.color = BiomeAccentColors[biomeIdx];
            }

            if (chapterBiomeTagText != null)
            {
                chapterBiomeTagText.text = "BIOME: " + BiomeNames[biomeIdx].ToUpperInvariant();
            }

            if (prevChapterButton != null)
            {
                prevChapterButton.interactable = chapters != null && chapters.SelectedChapterIndex > 1;
            }

            if (nextChapterButton != null)
            {
                nextChapterButton.interactable = chapters != null && chapters.SelectedChapterIndex < chapters.ChapterCount;
            }
        }

        private void RefreshHeroPreview()
        {
            string heroName = "Common";
            Sprite heroSprite = null;

            ISurvivorService survivors = MetaServices.Survivors;
            string selectedId = survivors != null ? survivors.SelectedSurvivorId : null;
            SurvivorDefinitionSO survDef = null;
            if (survivors != null && !string.IsNullOrEmpty(selectedId))
            {
                survDef = survivors.GetDefinition(selectedId);
            }

            if (survDef == null && MetaServices.Database != null && !string.IsNullOrEmpty(selectedId))
            {
                survDef = MetaServices.Database.FindSurvivor(selectedId);
            }

            if (survDef != null)
            {
                if (!string.IsNullOrEmpty(survDef.displayName))
                {
                    heroName = survDef.displayName;
                }
                heroSprite = survDef.portraitIcon;
            }

            if (activeHeroPreviewImage != null && heroSprite != null)
            {
                activeHeroPreviewImage.sprite = heroSprite;
                activeHeroPreviewImage.enabled = true;
            }

            if (activeLoadoutBadgeText != null)
            {
                string petName = "None";
                IPetService pets = MetaServices.Pets;
                FutureModuleItemSave equippedPet = pets != null ? pets.GetEquippedPet() : null;
                if (equippedPet != null)
                {
                    PetDefinitionSO petDef = pets.GetDefinition(equippedPet.itemId)
                        ?? (MetaServices.Database != null ? MetaServices.Database.FindPet(equippedPet.itemId) : null);
                    petName = petDef != null && !string.IsNullOrEmpty(petDef.displayName)
                        ? petDef.displayName
                        : equippedPet.itemId;
                }

                activeLoadoutBadgeText.text = string.Format("Hero: {0}  |  Pet: {1}", heroName, petName);
            }
        }

        private void RefreshMilestones()
        {
            IChapterService chapters = MetaServices.Chapters;
            ChapterConfigSO cfg = chapters != null ? chapters.GetSelectedChapter() : null;
            int chapterIdx = chapters != null ? chapters.SelectedChapterIndex : 1;

            int count = milestoneButtons != null ? milestoneButtons.Length : 0;
            for (int i = 0; i < count; i++)
            {
                float mins = cfg != null && cfg.milestoneMinutes != null && i < cfg.milestoneMinutes.Length
                    ? cfg.milestoneMinutes[i]
                    : (i + 1) * 5f;

                bool claimed = chapters != null && chapters.IsMilestoneClaimed(chapterIdx, i);
                bool unlocked = chapters != null && chapters.IsMilestoneUnlocked(chapterIdx, i);

                if (milestoneLabels != null && i < milestoneLabels.Length && milestoneLabels[i] != null)
                {
                    string state = claimed ? "Claimed" : (unlocked ? "CLAIM!" : "Locked");
                    milestoneLabels[i].text = Mathf.RoundToInt(mins) + "m\n" + state;
                }

                if (milestoneIcons != null && i < milestoneIcons.Length && milestoneIcons[i] != null)
                {
                    milestoneIcons[i].color = claimed
                        ? milestoneClaimedColor
                        : (unlocked ? milestoneClaimableColor : milestoneLockedColor);
                }
            }
        }

        private void RefreshStartButton()
        {
            IChapterService chapters = MetaServices.Chapters;
            ChapterConfigSO cfg = chapters != null ? chapters.GetSelectedChapter() : null;
            int cost = cfg != null ? cfg.energyCost : 5;

            if (startBattleLabelText != null)
            {
                startBattleLabelText.text = "START (" + cost + " Energy)";
            }

            if (startBattleButton != null)
            {
                bool canAfford = MetaServices.TimeEnergy == null || MetaServices.TimeEnergy.CanAffordEnergy(cost);
                startBattleButton.interactable = true; // Keep clickable so tapping with low energy displays helpful toast
                Image bg = startBattleButton.GetComponent<Image>();
                if (bg != null)
                {
                    bg.color = canAfford
                        ? MetaUIHelper.ColorBtnGoldBright
                        : MetaUIHelper.ColorBtnDisabled;
                }
            }
        }

        private void RefreshPatrolTimerOnly()
        {
            if (patrolTimerText == null)
            {
                return;
            }

            IPatrolService patrol = MetaServices.Patrol;
            long seconds = patrol != null
                ? patrol.GetCappedPatrolElapsedSeconds()
                : (MetaServices.TimeEnergy != null ? MetaServices.TimeEnergy.PatrolElapsedSeconds : 0L);

            if (seconds != _lastDisplayedPatrolSeconds)
            {
                _lastDisplayedPatrolSeconds = seconds;
                patrolTimerText.text = MetaUIHelper.FormatHHMMSS(seconds);
            }
        }

        private void RefreshRedDots()
        {
            IRedDotRegistry dots = MetaServices.RedDots;
            if (patrolRedDot != null)
            {
                patrolRedDot.SetActive(dots != null && dots.HasRedDot(RedDotCategory.Patrol));
            }

            if (mailRedDot != null)
            {
                mailRedDot.SetActive(dots != null && dots.HasRedDot(RedDotCategory.Mail));
            }

            if (missionsRedDot != null)
            {
                missionsRedDot.SetActive(dots != null && dots.HasRedDot(RedDotCategory.Missions));
            }

            if (loginRedDot != null)
            {
                loginRedDot.SetActive(dots != null && dots.HasRedDot(RedDotCategory.Login));
            }
        }

        private void SubscribeEvents()
        {
            if (_subscribed)
            {
                return;
            }

            MetaEvents.OnProfileChanged += HandleRefreshEvent;
            MetaEvents.OnInventoryChanged += HandleRefreshEvent;
            MetaEvents.OnStatsRecalculated += HandleStatsRecalculated;
            MetaEvents.OnRedDotsUpdated += HandleRedDotsUpdated;
            MetaEvents.OnCurrencyChanged += HandleCurrencyChanged;
            _subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_subscribed)
            {
                return;
            }

            MetaEvents.OnProfileChanged -= HandleRefreshEvent;
            MetaEvents.OnInventoryChanged -= HandleRefreshEvent;
            MetaEvents.OnStatsRecalculated -= HandleStatsRecalculated;
            MetaEvents.OnRedDotsUpdated -= HandleRedDotsUpdated;
            MetaEvents.OnCurrencyChanged -= HandleCurrencyChanged;
            _subscribed = false;
        }

        private void HandleRefreshEvent() => Refresh();
        private void HandleStatsRecalculated(PlayerMetaStats stats) => RefreshHeroPreview();
        private void HandleRedDotsUpdated() => RefreshRedDots();
        private void HandleCurrencyChanged(CurrencyType type, int amount)
        {
            if (type == CurrencyType.Energy)
            {
                RefreshStartButton();
            }
        }

        private void WireListeners()
        {
            if (_listenersWired)
            {
                return;
            }

            if (prevChapterButton != null)
            {
                prevChapterButton.onClick.AddListener(SelectPreviousChapter);
            }

            if (nextChapterButton != null)
            {
                nextChapterButton.onClick.AddListener(SelectNextChapter);
            }

            if (milestoneButtons != null)
            {
                _milestoneActions = new UnityAction[milestoneButtons.Length];
                for (int i = 0; i < milestoneButtons.Length; i++)
                {
                    if (milestoneButtons[i] != null)
                    {
                        int captured = i;
                        UnityAction action = () => ClaimMilestone(captured);
                        _milestoneActions[i] = action;
                        milestoneButtons[i].onClick.AddListener(action);
                    }
                }
            }

            if (patrolButton != null)
            {
                patrolButton.onClick.AddListener(OpenPatrolModal);
            }

            if (quickPatrolButton != null)
            {
                quickPatrolButton.onClick.AddListener(OpenPatrolModal);
            }

            if (startBattleButton != null)
            {
                startBattleButton.onClick.AddListener(StartSelectedChapter);
            }

            if (unlimitedModeButton != null)
            {
                unlimitedModeButton.onClick.AddListener(StartUnlimitedMode);
            }

            if (settingsButton != null)
            {
                settingsButton.onClick.AddListener(OpenSettingsModal);
            }

            if (mailButton != null)
            {
                mailButton.onClick.AddListener(OpenMailModal);
            }

            if (missionsButton != null)
            {
                missionsButton.onClick.AddListener(OpenMissionsModal);
            }

            if (loginButton != null)
            {
                loginButton.onClick.AddListener(OpenLoginModal);
            }

            _listenersWired = true;
        }

        private void UnwireListeners()
        {
            if (!_listenersWired)
            {
                return;
            }

            if (prevChapterButton != null)
            {
                prevChapterButton.onClick.RemoveListener(SelectPreviousChapter);
            }

            if (nextChapterButton != null)
            {
                nextChapterButton.onClick.RemoveListener(SelectNextChapter);
            }

            if (milestoneButtons != null && _milestoneActions != null)
            {
                int len = Mathf.Min(milestoneButtons.Length, _milestoneActions.Length);
                for (int i = 0; i < len; i++)
                {
                    if (milestoneButtons[i] != null && _milestoneActions[i] != null)
                    {
                        milestoneButtons[i].onClick.RemoveListener(_milestoneActions[i]);
                    }
                }
            }

            if (patrolButton != null)
            {
                patrolButton.onClick.RemoveListener(OpenPatrolModal);
            }

            if (quickPatrolButton != null)
            {
                quickPatrolButton.onClick.RemoveListener(OpenPatrolModal);
            }

            if (startBattleButton != null)
            {
                startBattleButton.onClick.RemoveListener(StartSelectedChapter);
            }

            if (unlimitedModeButton != null)
            {
                unlimitedModeButton.onClick.RemoveListener(StartUnlimitedMode);
            }

            if (settingsButton != null)
            {
                settingsButton.onClick.RemoveListener(OpenSettingsModal);
            }

            if (mailButton != null)
            {
                mailButton.onClick.RemoveListener(OpenMailModal);
            }

            if (missionsButton != null)
            {
                missionsButton.onClick.RemoveListener(OpenMissionsModal);
            }

            if (loginButton != null)
            {
                loginButton.onClick.RemoveListener(OpenLoginModal);
            }

            _listenersWired = false;
        }

        public void SetupUnlimitedButton(Button btn)
        {
            UnwireListeners();
            unlimitedModeButton = btn;
            if (Application.isPlaying)
            {
                WireListeners();
            }
        }

        public void StartUnlimitedMode()
        {
            MetaUIHelper.PlayUiClick();
            MetaServices.Chapters?.TryStartUnlimitedMode();
        }
    }
}
