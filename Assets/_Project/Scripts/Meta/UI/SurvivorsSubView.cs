using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using SurvivorIO.Meta.Survivors;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Live Playable Survivors Roster & Upgrade sub-view.
    /// Displays all playable heroes (Common, Tsukuyomi, King, Master Yang S-Grade) via pooled MetaCardRowUI,
    /// with portrait icons, grade badges, innate skills, shard progress, Recruit / Select Hero / Active actions,
    /// and an Active Hero Upgrade bar for Level Up (Gold + Essence) and Star Up (Shards).
    /// </summary>
    public sealed class SurvivorsSubView : MonoBehaviour
    {
        [Header("Hero Roster List")]
        [SerializeField] private Transform rosterContainer;
        [SerializeField] private MetaCardRowUI heroCardTemplate;

        [Header("Active Hero Upgrade Bar")]
        [SerializeField] private Image activeHeroPortraitImage;
        [SerializeField] private TMP_Text activeHeroHeaderText;
        [SerializeField] private TMP_Text activeHeroStatsText;
        [SerializeField] private Button levelUpButton;
        [SerializeField] private TMP_Text levelUpButtonText;
        [SerializeField] private Button starUpButton;
        [SerializeField] private TMP_Text starUpButtonText;

        private readonly List<MetaCardRowUI> _pooledHeroCards = new List<MetaCardRowUI>(8);

        private bool _subscribed;
        private bool _listenersWired;

        private void Awake()
        {
            WireListeners();
            if (heroCardTemplate != null)
            {
                heroCardTemplate.gameObject.SetActive(false);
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
            Transform rosterRoot,
            MetaCardRowUI cardTemplate,
            TMP_Text activeHeaderLabel,
            TMP_Text activeStatsLabel,
            Button levelUpBtn,
            TMP_Text levelUpBtnLabel,
            Button starUpBtn,
            TMP_Text starUpBtnLabel,
            Image activePortraitImg = null)
        {
            UnwireListeners();

            rosterContainer = rosterRoot;
            heroCardTemplate = cardTemplate;
            activeHeroHeaderText = activeHeaderLabel;
            activeHeroStatsText = activeStatsLabel;
            levelUpButton = levelUpBtn;
            levelUpButtonText = levelUpBtnLabel;
            starUpButton = starUpBtn;
            starUpButtonText = starUpBtnLabel;
            activeHeroPortraitImage = activePortraitImg;

            if (heroCardTemplate != null)
            {
                heroCardTemplate.gameObject.SetActive(false);
            }

            if (Application.isPlaying)
            {
                WireListeners();
                Refresh();
            }
        }

        public void Refresh()
        {
            RefreshRosterCards();
            RefreshActiveHeroBar();
        }

        public void TriggerLevelUpActiveHero()
        {
            ISurvivorService surv = MetaServices.Survivors;
            if (surv == null)
            {
                return;
            }

            string selectedId = surv.SelectedSurvivorId;
            if (string.IsNullOrEmpty(selectedId))
            {
                return;
            }

            if (surv.TryUpgradeLevel(selectedId))
            {
                MetaUIHelper.PlayUpgradeSfx();
                SurvivorDefinitionSO def = ResolveDefinition(selectedId);
                SurvivorSaveEntry entry = surv.GetSaveEntry(selectedId);
                string heroName = def != null && !string.IsNullOrEmpty(def.displayName) ? def.displayName : selectedId;
                int lv = entry != null ? entry.level : 1;
                MetaEvents.RaiseToastRequested(heroName + " upgraded to Lv." + lv + "!");
                Refresh();
            }
            else
            {
                MetaUIHelper.PlayUiClick();
                SurvivorSaveEntry entry = surv.GetSaveEntry(selectedId);
                if (entry != null && entry.level >= SurvivorManager.MaxSurvivorLevel)
                {
                    MetaEvents.RaiseToastRequested("Hero is already at maximum level (Lv." + SurvivorManager.MaxSurvivorLevel + ")!");
                    return;
                }

                int goldCost = surv.GetUpgradeGoldCost(selectedId);
                int essenceCost = surv.GetUpgradeEssenceCost(selectedId);
                MetaEvents.RaiseToastRequested(string.Format(
                    "Need {0} Gold and {1} Energy Essence to level up!",
                    MetaUIHelper.FormatExact(goldCost),
                    essenceCost));
            }
        }

        public void TriggerStarUpActiveHero()
        {
            ISurvivorService surv = MetaServices.Survivors;
            if (surv == null)
            {
                return;
            }

            string selectedId = surv.SelectedSurvivorId;
            if (string.IsNullOrEmpty(selectedId))
            {
                return;
            }

            int reqShards = surv.GetStarUpShardCost(selectedId);
            if (reqShards <= 0)
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("Hero is already at maximum star rank!");
                return;
            }

            if (surv.TryStarUp(selectedId))
            {
                MetaUIHelper.PlayUpgradeSfx();
                SurvivorDefinitionSO def = ResolveDefinition(selectedId);
                SurvivorSaveEntry entry = surv.GetSaveEntry(selectedId);
                string heroName = def != null && !string.IsNullOrEmpty(def.displayName) ? def.displayName : selectedId;
                int stars = entry != null ? entry.stars : 1;
                MetaEvents.RaiseToastRequested(heroName + " ascended to " + stars + "-Star!");
                Refresh();
            }
            else
            {
                MetaUIHelper.PlayUiClick();
                SurvivorSaveEntry entry = surv.GetSaveEntry(selectedId);
                int owned = entry != null ? entry.shards : 0;
                MetaEvents.RaiseToastRequested(string.Format(
                    "Need {0} Hero Shards for Star Up (Have {1}/{0}).",
                    reqShards,
                    owned));
            }
        }

        private void RefreshRosterCards()
        {
            if (rosterContainer == null || heroCardTemplate == null)
            {
                return;
            }

            ISurvivorService surv = MetaServices.Survivors;
            IReadOnlyList<SurvivorDefinitionSO> definitions = surv != null && surv.AllDefinitions != null
                ? surv.AllDefinitions
                : (IReadOnlyList<SurvivorDefinitionSO>)(MetaServices.Database != null ? MetaServices.Database.survivorDefinitions : null);

            int visibleCount = 0;
            if (definitions != null)
            {
                string selectedId = surv != null ? surv.SelectedSurvivorId : null;

                for (int i = 0; i < definitions.Count; i++)
                {
                    SurvivorDefinitionSO def = definitions[i];
                    if (def == null || string.IsNullOrEmpty(def.survivorId))
                    {
                        continue;
                    }

                    string capturedId = def.survivorId;
                    SurvivorSaveEntry entry = surv != null ? surv.GetSaveEntry(capturedId) : null;
                    bool unlocked = entry != null && entry.unlocked;
                    bool isSelected = unlocked && selectedId == capturedId;
                    bool isSGrade = def.grade == ItemGrade.SGrade;
                    bool canUnlock = !unlocked && surv != null && surv.CanUnlock(capturedId);

                    int shards = entry != null ? entry.shards : 0;
                    int unlockCost = Mathf.Max(1, def.unlockShardCost);
                    int starCost = surv != null ? surv.GetStarUpShardCost(capturedId) : 0;

                    string heroName = string.IsNullOrEmpty(def.displayName) ? capturedId : def.displayName;
                    string titlePrefix = isSGrade ? "[S] " : string.Empty;
                    string titleSuffix = unlocked && entry != null
                        ? string.Format("  Lv.{0} ({1}*)", Mathf.Max(1, entry.level), Mathf.Max(1, entry.stars))
                        : string.Empty;
                    string title = titlePrefix + heroName + titleSuffix;

                    string subtitle = !string.IsNullOrEmpty(def.innateDescription)
                        ? def.innateDescription
                        : (!string.IsNullOrEmpty(def.title) ? def.title : "Playable Survivor");

                    string detail;
                    float progressNormalized;
                    if (unlocked && surv != null)
                    {
                        float atk = surv.ComputeSurvivorAtk(capturedId);
                        float hp = surv.ComputeSurvivorHp(capturedId);
                        string shardLabel = starCost > 0
                            ? string.Format("Shards: {0}/{1}", shards, starCost)
                            : "MAX STARS";
                        detail = string.Format(
                            "ATK +{0}  |  HP +{1}  |  {2}",
                            MetaUIHelper.FormatExact(Mathf.RoundToInt(atk)),
                            MetaUIHelper.FormatExact(Mathf.RoundToInt(hp)),
                            shardLabel);
                        progressNormalized = starCost > 0 ? Mathf.Clamp01((float)shards / starCost) : 1f;
                    }
                    else
                    {
                        detail = string.Format(
                            "Shards: {0}/{1}  |  All-Hero Bonus: +{2:0.#}% ATK",
                            shards,
                            unlockCost,
                            def.allSurvivorBonusAtkPct * 100f);
                        progressNormalized = Mathf.Clamp01((float)shards / unlockCost);
                    }

                    string badge;
                    if (isSelected)
                    {
                        badge = isSGrade ? "S ACTIVE" : "ACTIVE";
                    }
                    else if (canUnlock)
                    {
                        badge = "RECRUIT!";
                    }
                    else if (isSGrade)
                    {
                        badge = "S-GRADE";
                    }
                    else if (!unlocked)
                    {
                        badge = "LOCKED";
                    }
                    else
                    {
                        badge = null;
                    }

                    string btnLabel;
                    bool btnInteractable;
                    System.Action onClick;
                    Color btnColor;

                    if (isSelected)
                    {
                        btnLabel = "ACTIVE";
                        btnInteractable = false;
                        onClick = null;
                        btnColor = MetaUIHelper.ColorBtnDisabled;
                    }
                    else if (unlocked)
                    {
                        btnLabel = "SELECT HERO";
                        btnInteractable = true;
                        onClick = () => HandleSelectHero(capturedId);
                        btnColor = MetaUIHelper.ColorBtnBlue;
                    }
                    else if (canUnlock)
                    {
                        btnLabel = "RECRUIT";
                        btnInteractable = true;
                        onClick = () => HandleRecruitHero(capturedId);
                        btnColor = MetaUIHelper.ColorBtnGreen;
                    }
                    else
                    {
                        btnLabel = shards + "/" + unlockCost;
                        btnInteractable = false;
                        onClick = null;
                        btnColor = MetaUIHelper.ColorBtnDisabled;
                    }

                    Color cardBg;
                    if (isSelected)
                    {
                        cardBg = new Color(0.28f, 0.24f, 0.14f, 0.98f);
                    }
                    else if (isSGrade)
                    {
                        cardBg = new Color(0.28f, 0.18f, 0.36f, 0.96f);
                    }
                    else if (unlocked)
                    {
                        cardBg = new Color(0.18f, 0.24f, 0.34f, 0.96f);
                    }
                    else
                    {
                        cardBg = new Color(0.14f, 0.16f, 0.22f, 0.90f);
                    }

                    MetaCardRowUI card = GetOrCreateHeroCard(visibleCount++);
                    card.Bind(
                        title,
                        subtitle,
                        detail,
                        btnLabel,
                        btnInteractable,
                        onClick,
                        progressNormalized,
                        badge,
                        cardBg,
                        def.portraitIcon,
                        btnColor);
                }
            }

            for (int i = visibleCount; i < _pooledHeroCards.Count; i++)
            {
                if (_pooledHeroCards[i] != null)
                {
                    _pooledHeroCards[i].gameObject.SetActive(false);
                }
            }
        }

        private void RefreshActiveHeroBar()
        {
            ISurvivorService surv = MetaServices.Survivors;
            string selectedId = surv != null ? surv.SelectedSurvivorId : null;
            SurvivorDefinitionSO def = ResolveDefinition(selectedId);
            SurvivorSaveEntry entry = surv != null && !string.IsNullOrEmpty(selectedId)
                ? surv.GetSaveEntry(selectedId)
                : null;

            if (activeHeroPortraitImage != null)
            {
                Sprite portrait = def != null ? def.portraitIcon : null;
                activeHeroPortraitImage.sprite = portrait;
                activeHeroPortraitImage.enabled = portrait != null;
            }

            if (surv == null || string.IsNullOrEmpty(selectedId) || entry == null)
            {
                if (activeHeroHeaderText != null) activeHeroHeaderText.text = "No Active Survivor";
                if (activeHeroStatsText != null) activeHeroStatsText.text = string.Empty;
                if (levelUpButton != null) levelUpButton.interactable = false;
                if (levelUpButtonText != null) levelUpButtonText.text = "LEVEL UP";
                if (starUpButton != null) starUpButton.interactable = false;
                if (starUpButtonText != null) starUpButtonText.text = "STAR UP";
                return;
            }

            string heroName = def != null && !string.IsNullOrEmpty(def.displayName) ? def.displayName : selectedId;
            string gradeTag = def != null && def.grade == ItemGrade.SGrade ? "[S-GRADE] " : string.Empty;
            int level = Mathf.Max(1, entry.level);
            int stars = Mathf.Max(1, entry.stars);
            int essenceOwned = MetaServices.Save != null ? MetaServices.Save.GetCurrency(CurrencyType.EnergyEssence) : 0;

            if (activeHeroHeaderText != null)
            {
                activeHeroHeaderText.text = string.Format("{0}{1}  |  Lv.{2}  ({3}-Star)", gradeTag, heroName, level, stars);
            }

            if (activeHeroStatsText != null)
            {
                float atk = surv.ComputeSurvivorAtk(selectedId);
                float hp = surv.ComputeSurvivorHp(selectedId);
                activeHeroStatsText.text = string.Format(
                    "ATK +{0}  |  HP +{1}  |  Essence: {2}  |  Shards: {3}",
                    MetaUIHelper.FormatExact(Mathf.RoundToInt(atk)),
                    MetaUIHelper.FormatExact(Mathf.RoundToInt(hp)),
                    MetaUIHelper.FormatExact(essenceOwned),
                    entry.shards);
            }

            int goldCost = surv.GetUpgradeGoldCost(selectedId);
            int essenceCost = surv.GetUpgradeEssenceCost(selectedId);
            bool atMaxLevel = level >= SurvivorManager.MaxSurvivorLevel || goldCost <= 0;
            bool canLevelUp = !atMaxLevel && surv.CanUpgradeLevel(selectedId);

            if (levelUpButton != null)
            {
                levelUpButton.interactable = !atMaxLevel;
                MetaUIHelper.ApplyButtonColor(
                    levelUpButton,
                    canLevelUp ? MetaUIHelper.ColorBtnGreen : MetaUIHelper.ColorBtnDisabled);
            }

            if (levelUpButtonText != null)
            {
                levelUpButtonText.text = atMaxLevel
                    ? "MAX LEVEL"
                    : string.Format(
                        "LEVEL UP ({0}G + {1} Ess)",
                        MetaUIHelper.FormatNumber(goldCost),
                        essenceCost);
            }

            int starCost = surv.GetStarUpShardCost(selectedId);
            bool atMaxStars = stars >= SurvivorManager.MaxSurvivorStars || starCost <= 0;
            bool canStarUp = !atMaxStars && surv.CanStarUp(selectedId);

            if (starUpButton != null)
            {
                starUpButton.interactable = !atMaxStars;
                MetaUIHelper.ApplyButtonColor(
                    starUpButton,
                    canStarUp ? MetaUIHelper.ColorBtnGold : MetaUIHelper.ColorBtnDisabled);
            }

            if (starUpButtonText != null)
            {
                starUpButtonText.text = atMaxStars
                    ? "MAX STARS"
                    : string.Format("STAR UP ({0}/{1} Shards)", entry.shards, starCost);
            }
        }

        private void HandleRecruitHero(string survivorId)
        {
            ISurvivorService surv = MetaServices.Survivors;
            if (surv == null || string.IsNullOrEmpty(survivorId))
            {
                return;
            }

            if (surv.TryUnlockSurvivor(survivorId))
            {
                MetaUIHelper.PlayUpgradeSfx();
                SurvivorDefinitionSO def = ResolveDefinition(survivorId);
                string heroName = def != null && !string.IsNullOrEmpty(def.displayName) ? def.displayName : survivorId;
                surv.SelectSurvivor(survivorId);
                MetaEvents.RaiseToastRequested("Recruited & selected " + heroName + "!");
                Refresh();
            }
            else
            {
                MetaEvents.RaiseToastRequested("Not enough Survivor Shards to recruit!");
            }
        }

        private void HandleSelectHero(string survivorId)
        {
            ISurvivorService surv = MetaServices.Survivors;
            if (surv == null || string.IsNullOrEmpty(survivorId))
            {
                return;
            }

            if (surv.SelectSurvivor(survivorId))
            {
                SurvivorDefinitionSO def = ResolveDefinition(survivorId);
                string heroName = def != null && !string.IsNullOrEmpty(def.displayName) ? def.displayName : survivorId;
                MetaEvents.RaiseToastRequested("Selected Hero: " + heroName + "!");
                Refresh();
            }
        }

        private SurvivorDefinitionSO ResolveDefinition(string survivorId)
        {
            if (string.IsNullOrEmpty(survivorId))
            {
                return null;
            }

            SurvivorDefinitionSO def = MetaServices.Survivors != null ? MetaServices.Survivors.GetDefinition(survivorId) : null;
            if (def == null && MetaServices.Database != null)
            {
                def = MetaServices.Database.FindSurvivor(survivorId);
            }

            return def;
        }

        private MetaCardRowUI GetOrCreateHeroCard(int index)
        {
            while (_pooledHeroCards.Count <= index)
            {
                MetaCardRowUI instance = Instantiate(heroCardTemplate, rosterContainer);
                _pooledHeroCards.Add(instance);
            }

            MetaCardRowUI card = _pooledHeroCards[index];
            card.gameObject.SetActive(true);
            return card;
        }

        private void SubscribeEvents()
        {
            if (_subscribed)
            {
                return;
            }

            MetaEvents.OnInventoryChanged += HandleRefreshEvent;
            MetaEvents.OnCurrencyChanged += HandleCurrencyChanged;
            MetaEvents.OnStatsRecalculated += HandleStatsRecalculated;
            MetaEvents.OnProfileChanged += HandleRefreshEvent;
            _subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_subscribed)
            {
                return;
            }

            MetaEvents.OnInventoryChanged -= HandleRefreshEvent;
            MetaEvents.OnCurrencyChanged -= HandleCurrencyChanged;
            MetaEvents.OnStatsRecalculated -= HandleStatsRecalculated;
            MetaEvents.OnProfileChanged -= HandleRefreshEvent;
            _subscribed = false;
        }

        private void HandleRefreshEvent() => Refresh();
        private void HandleStatsRecalculated(PlayerMetaStats stats) => RefreshActiveHeroBar();
        private void HandleCurrencyChanged(CurrencyType type, int amount)
        {
            if (type == CurrencyType.Gold || type == CurrencyType.EnergyEssence)
            {
                RefreshActiveHeroBar();
            }
        }

        private void WireListeners()
        {
            if (_listenersWired)
            {
                return;
            }

            if (levelUpButton != null)
            {
                levelUpButton.onClick.AddListener(TriggerLevelUpActiveHero);
            }

            if (starUpButton != null)
            {
                starUpButton.onClick.AddListener(TriggerStarUpActiveHero);
            }

            _listenersWired = true;
        }

        private void UnwireListeners()
        {
            if (!_listenersWired)
            {
                return;
            }

            if (levelUpButton != null)
            {
                levelUpButton.onClick.RemoveListener(TriggerLevelUpActiveHero);
            }

            if (starUpButton != null)
            {
                starUpButton.onClick.RemoveListener(TriggerStarUpActiveHero);
            }

            _listenersWired = false;
        }
    }
}
