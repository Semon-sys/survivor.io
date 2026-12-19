using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using TMPro;
using UnityEngine;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Evolve / Permanent Talents tab view.
    /// Displays all talent upgrade cards (ATK, HP, Patrol Yield, Heal on Level Up, Move Speed, Crit Chance),
    /// current level/max, next stat bonus, Account Level lock gate, Gold cost, and Upgrade button.
    /// </summary>
    public sealed class TalentsTabView : MonoBehaviour
    {
        [Header("Summary Header")]
        [SerializeField] private TMP_Text headerSummaryText;

        [Header("Talent Cards Container")]
        [SerializeField] private Transform talentListContainer;
        [SerializeField] private MetaCardRowUI talentCardTemplate;

        private readonly List<MetaCardRowUI> _pooledCards = new List<MetaCardRowUI>(8);
        private bool _subscribed;

        private void Awake()
        {
            if (talentCardTemplate != null)
            {
                talentCardTemplate.gameObject.SetActive(false);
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
        }

        public void SetupReferences(
            TMP_Text summaryLabel,
            Transform listContainer,
            MetaCardRowUI cardTemplate)
        {
            headerSummaryText = summaryLabel;
            talentListContainer = listContainer;
            talentCardTemplate = cardTemplate;

            if (talentCardTemplate != null)
            {
                talentCardTemplate.gameObject.SetActive(false);
            }

            if (Application.isPlaying)
            {
                Refresh();
            }
        }

        public void Refresh()
        {
            ITalentService talents = MetaServices.Talents;
            MetaGameDatabaseSO db = MetaServices.Database;
            TalentConfigSO[] configs = db != null ? db.talentConfigs : null;

            int totalLevels = 0;
            int maxLevels = 0;
            int accountLv = MetaServices.Save != null && MetaServices.Save.Data?.profile != null
                ? MetaServices.Save.Data.profile.accountLevel
                : 1;

            if (talentListContainer != null && talentCardTemplate != null && configs != null)
            {
                for (int i = 0; i < configs.Length; i++)
                {
                    TalentConfigSO cfg = configs[i];
                    if (cfg == null)
                    {
                        continue;
                    }

                    int currentLevel = talents != null ? talents.GetTalentLevel(cfg.talentId) : 0;
                    totalLevels += currentLevel;
                    maxLevels += cfg.maxLevel;

                    int goldCost = talents != null ? talents.GetUpgradeGoldCost(cfg) : cfg.baseGoldCost;
                    string lockReason = string.Empty;
                    bool canUpgrade = talents != null && talents.CanUpgradeTalent(cfg.talentId, out lockReason);
                    bool atMax = currentLevel >= cfg.maxLevel;
                    bool isLevelLocked = !atMax && accountLv < cfg.requiredAccountLevel;

                    string title = string.Format("{0}  (Lv.{1}/{2})", cfg.displayName, currentLevel, cfg.maxLevel);
                    string subtitle = FormatTalentBonus(cfg, currentLevel);
                    string detail = atMax
                        ? "MAXED OUT"
                        : (isLevelLocked
                            ? (!string.IsNullOrEmpty(lockReason) ? lockReason : "Requires Account Lv." + cfg.requiredAccountLevel)
                            : (!canUpgrade
                                ? "<color=#FF6B6B>Need " + MetaUIHelper.FormatExact(goldCost) + " Gold</color>"
                                : "Upgrade Cost: " + MetaUIHelper.FormatExact(goldCost) + " Gold"));

                    // P2-3: Show "LOCKED" ONLY when accountLevel < requiredAccountLevel; when short on Gold show Gold cost in dimmed style
                    string btnLabel = atMax
                        ? "MAX"
                        : (isLevelLocked ? "LOCKED" : MetaUIHelper.FormatNumber(goldCost) + " G");
                    Color btnColor = canUpgrade ? MetaUIHelper.ColorBtnGreen : MetaUIHelper.ColorBtnDisabled;
                    Sprite talentIcon = ResolveTalentIcon(cfg, db);

                    string capturedId = cfg.talentId;
                    MetaCardRowUI card = GetOrCreateCard(i);
                    card.Bind(
                        title,
                        subtitle,
                        detail,
                        btnLabel,
                        !atMax,
                        () => UpgradeTalent(capturedId),
                        cfg.maxLevel > 0 ? (float)currentLevel / cfg.maxLevel : 0f,
                        "Lv." + currentLevel,
                        canUpgrade
                            ? new Color(0.20f, 0.28f, 0.24f, 0.96f)
                            : new Color(0.17f, 0.20f, 0.28f, 0.94f),
                        talentIcon,
                        btnColor);
                }

                for (int i = configs.Length; i < _pooledCards.Count; i++)
                {
                    if (_pooledCards[i] != null)
                    {
                        _pooledCards[i].gameObject.SetActive(false);
                    }
                }
            }

            if (headerSummaryText != null)
            {
                headerSummaryText.text = string.Format("EVOLVE TALENTS  |  Total Rank: {0}/{1}  |  Account Lv.{2}", totalLevels, maxLevels, accountLv);
            }
        }

        public void UpgradeTalent(string talentId, string fallbackReason = null)
        {
            ITalentService talents = MetaServices.Talents;
            if (talents == null || string.IsNullOrEmpty(talentId))
            {
                return;
            }

            // P1-18: TalentSystem.TryUpgradeTalent already raises exact lock/gold error toast on failure
            if (talents.TryUpgradeTalent(talentId))
            {
                MetaUIHelper.PlayUpgradeSfx();
                TalentConfigSO cfg = MetaServices.Database != null ? MetaServices.Database.FindTalent(talentId) : null;
                string name = cfg != null ? cfg.displayName : talentId;
                MetaEvents.RaiseToastRequested("Upgraded " + name + "!");
                Refresh();
            }
        }

        private static Sprite ResolveTalentIcon(TalentConfigSO cfg, MetaGameDatabaseSO db)
        {
            if (cfg == null || db == null)
            {
                return null;
            }

            switch (cfg.statType)
            {
                case TalentStatType.PatrolYieldPct:
                    return db.iconPatrol != null ? db.iconPatrol : db.iconGold;
                case TalentStatType.FlatAtk:
                    return db.slotWeapon;
                case TalentStatType.FlatHp:
                    return db.slotSuit;
                case TalentStatType.MoveSpeedPct:
                    return db.slotBoots;
                case TalentStatType.CritChancePct:
                    return db.slotGloves;
                case TalentStatType.HealOnLevelUp:
                    return db.iconEnergy;
                default:
                    return db.iconGold;
            }
        }

        private string FormatTalentBonus(TalentConfigSO cfg, int currentLevel)
        {
            float currentVal = cfg.valuePerLevel * currentLevel;
            bool atMax = currentLevel >= cfg.maxLevel;
            float nextVal = cfg.valuePerLevel * (currentLevel + 1);

            switch (cfg.statType)
            {
                case TalentStatType.FlatAtk:
                    return atMax
                        ? string.Format("Current: +{0:0} ATK (MAX)", currentVal)
                        : string.Format("Current: +{0:0} ATK  ->  Next: +{1:0} ATK", currentVal, nextVal);
                case TalentStatType.FlatHp:
                    return atMax
                        ? string.Format("Current: +{0:0} HP (MAX)", currentVal)
                        : string.Format("Current: +{0:0} HP  ->  Next: +{1:0} HP", currentVal, nextVal);
                case TalentStatType.PatrolYieldPct:
                    return atMax
                        ? string.Format("Current: +{0:0.#}% Patrol Yield (MAX)", currentVal * 100f)
                        : string.Format("Current: +{0:0.#}% Patrol Yield  ->  Next: +{1:0.#}%", currentVal * 100f, nextVal * 100f);
                case TalentStatType.HealOnLevelUp:
                    return atMax
                        ? string.Format("Current: +{0:0} HP on LvUp (MAX)", currentVal)
                        : string.Format("Current: +{0:0} HP on LvUp  ->  Next: +{1:0} HP", currentVal, nextVal);
                case TalentStatType.MoveSpeedPct:
                    return atMax
                        ? string.Format("Current: +{0:0.#}% Move Speed (MAX)", currentVal * 100f)
                        : string.Format("Current: +{0:0.#}% Move Speed  ->  Next: +{1:0.#}%", currentVal * 100f, nextVal * 100f);
                case TalentStatType.CritChancePct:
                    return atMax
                        ? string.Format("Current: +{0:0.#}% Crit Chance (MAX)", currentVal * 100f)
                        : string.Format("Current: +{0:0.#}% Crit Chance  ->  Next: +{1:0.#}%", currentVal * 100f, nextVal * 100f);
                default:
                    return cfg.description;
            }
        }

        private MetaCardRowUI GetOrCreateCard(int index)
        {
            while (_pooledCards.Count <= index)
            {
                MetaCardRowUI instance = Instantiate(talentCardTemplate, talentListContainer);
                _pooledCards.Add(instance);
            }

            MetaCardRowUI card = _pooledCards[index];
            card.gameObject.SetActive(true);
            return card;
        }

        private void SubscribeEvents()
        {
            if (_subscribed)
            {
                return;
            }

            MetaEvents.OnCurrencyChanged += HandleCurrencyChanged;
            MetaEvents.OnProfileChanged += HandleRefreshEvent;
            MetaEvents.OnStatsRecalculated += HandleStatsChanged;
            _subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_subscribed)
            {
                return;
            }

            MetaEvents.OnCurrencyChanged -= HandleCurrencyChanged;
            MetaEvents.OnProfileChanged -= HandleRefreshEvent;
            MetaEvents.OnStatsRecalculated -= HandleStatsChanged;
            _subscribed = false;
        }

        private void HandleCurrencyChanged(CurrencyType type, int amount)
        {
            if (type == CurrencyType.Gold)
            {
                Refresh();
            }
        }

        private void HandleRefreshEvent() => Refresh();
        private void HandleStatsChanged(PlayerMetaStats stats) => Refresh();
    }
}
