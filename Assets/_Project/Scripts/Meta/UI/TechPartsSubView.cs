using System.Collections.Generic;
using System.Text;
using SurvivorIO.Core;
using SurvivorIO.Meta.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Live Tech Parts Equipment sub-view.
    /// Displays 3 Attack + 3 Defense Tech Part slots, active Weapon Resonance bonuses,
    /// Merge All Tech button, and a clickable pooled bag grid for slotting/unslotting owned Tech Parts.
    /// </summary>
    public sealed class TechPartsSubView : MonoBehaviour
    {
        public const int SlotsPerCategory = 3;

        [Header("Slotted Tech Parts (3 Attack + 3 Defense)")]
        [SerializeField] private MetaItemSlotUI[] attackSlots = new MetaItemSlotUI[SlotsPerCategory];
        [SerializeField] private MetaItemSlotUI[] defenseSlots = new MetaItemSlotUI[SlotsPerCategory];

        [Header("Weapon Resonance Summary & Controls")]
        [SerializeField] private TMP_Text resonanceSummaryText;
        [SerializeField] private Button mergeAllTechButton;
        [SerializeField] private TMP_Text mergeAllTechButtonText;

        [Header("Owned Tech Parts Bag Grid")]
        [SerializeField] private Transform bagGridContainer;
        [SerializeField] private MetaItemSlotUI bagItemTemplate;

        private readonly List<FutureModuleItemSave> _sortedParts = new List<FutureModuleItemSave>(32);
        private readonly List<MetaItemSlotUI> _pooledBagSlots = new List<MetaItemSlotUI>(24);

        private bool _subscribed;
        private bool _listenersWired;

        private void Awake()
        {
            WireListeners();
            if (bagItemTemplate != null)
            {
                bagItemTemplate.gameObject.SetActive(false);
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
            MetaItemSlotUI[] atkSlots,
            MetaItemSlotUI[] defSlots,
            TMP_Text resonanceText,
            Button mergeAllBtn,
            Transform bagContainer,
            MetaItemSlotUI bagSlotTemplate,
            TMP_Text mergeAllBtnLabel = null)
        {
            UnwireListeners();

            attackSlots = atkSlots;
            defenseSlots = defSlots;
            resonanceSummaryText = resonanceText;
            mergeAllTechButton = mergeAllBtn;
            mergeAllTechButtonText = mergeAllBtnLabel;
            bagGridContainer = bagContainer;
            bagItemTemplate = bagSlotTemplate;

            if (bagItemTemplate != null)
            {
                bagItemTemplate.gameObject.SetActive(false);
            }

            if (Application.isPlaying)
            {
                WireListeners();
                Refresh();
            }
        }

        public void Refresh()
        {
            RefreshSlotRow(attackSlots, true);
            RefreshSlotRow(defenseSlots, false);
            RefreshResonanceSummary();
            RefreshBagGrid();
        }

        public void TriggerMergeAllTech()
        {
            ITechPartService tech = MetaServices.TechParts;
            if (tech == null)
            {
                return;
            }

            int merges = tech.MergeAllTechParts();
            if (merges <= 0)
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("No 3-of-a-kind Tech Parts ready to merge.");
                return;
            }

            MetaUIHelper.PlayUpgradeSfx();
            MetaEvents.RaiseToastRequested("Merged " + merges + " Tech Part(s) to higher rarity!");
            Refresh();
        }

        private void RefreshSlotRow(MetaItemSlotUI[] slots, bool isAttackRow)
        {
            if (slots == null)
            {
                return;
            }

            ITechPartService tech = MetaServices.TechParts;
            string prefix = isAttackRow ? "ATK " : "DEF ";
            int count = Mathf.Min(slots.Length, SlotsPerCategory);

            for (int i = 0; i < count; i++)
            {
                MetaItemSlotUI slotUI = slots[i];
                if (slotUI == null)
                {
                    continue;
                }

                int capturedSlot = i;
                FutureModuleItemSave part = tech != null ? tech.GetSlottedPart(isAttackRow, i) : null;
                if (part != null)
                {
                    TechPartDefinitionSO def = ResolveDefinition(part.itemId);
                    string name = GetPartDisplayName(part, def);
                    string primary = MetaUIHelper.GetRarityDisplayName(part.rarity);
                    slotUI.BindCustom(
                        part.instanceId,
                        part.rarity,
                        def != null ? def.icon : null,
                        false,
                        true,
                        primary,
                        name,
                        () => HandleUnequipSlot(isAttackRow, capturedSlot));
                }
                else
                {
                    string emptyLabel = prefix + (i + 1);
                    slotUI.SetEmpty(
                        emptyLabel,
                        () => MetaEvents.RaiseToastRequested("Tap an owned " + (isAttackRow ? "Attack" : "Defense") + " Tech Part below to slot it!"));
                }
            }
        }

        private void RefreshResonanceSummary()
        {
            if (resonanceSummaryText == null)
            {
                return;
            }

            resonanceSummaryText.enableAutoSizing = true;
            resonanceSummaryText.fontSizeMin = 14f;
            resonanceSummaryText.fontSizeMax = 19f;
            resonanceSummaryText.overflowMode = TextOverflowModes.Ellipsis;

            ITechPartService tech = MetaServices.TechParts;
            if (tech == null)
            {
                resonanceSummaryText.text = "Tech Parts service unavailable.";
                return;
            }

            StringBuilder atkLine = new StringBuilder(96);
            StringBuilder defLine = new StringBuilder(96);
            int activeCount = 0;
            int atkCount = 0;
            int defCount = 0;
            float totalAtk = 0f;
            float totalHp = 0f;

            for (int pass = 0; pass < 2; pass++)
            {
                bool isAtk = pass == 0;
                for (int i = 0; i < SlotsPerCategory; i++)
                {
                    FutureModuleItemSave part = tech.GetSlottedPart(isAtk, i);
                    if (part == null)
                    {
                        continue;
                    }

                    TechPartDefinitionSO def = ResolveDefinition(part.itemId);
                    float statVal = tech.ComputePartStat(part);
                    float mag = tech.ComputePartResonanceMagnitude(part);
                    int magPct = Mathf.Max(1, Mathf.RoundToInt(mag * 100f));
                    string tagLabel = def != null
                        ? GetShortWeaponName(def.targetWeapon)
                        : GetPartDisplayName(part, null);

                    activeCount++;
                    if (isAtk)
                    {
                        totalAtk += statVal;
                        if (atkCount > 0)
                        {
                            atkLine.Append("  |  ");
                        }
                        atkLine.Append(tagLabel).Append(" +").Append(magPct).Append('%');
                        atkCount++;
                    }
                    else
                    {
                        totalHp += statVal;
                        if (defCount > 0)
                        {
                            defLine.Append("  |  ");
                        }
                        defLine.Append(tagLabel).Append(" +").Append(magPct).Append('%');
                        defCount++;
                    }
                }
            }

            if (activeCount == 0)
            {
                resonanceSummaryText.text = "Resonances (0/6): None active.\nTap any owned Tech Part below to slot it.";
            }
            else
            {
                StringBuilder summary = new StringBuilder(192);
                summary.Append("Resonances (")
                       .Append(activeCount)
                       .Append("/6)  |  ATK +")
                       .Append(MetaUIHelper.FormatExact(Mathf.RoundToInt(totalAtk)))
                       .Append("  |  HP +")
                       .Append(MetaUIHelper.FormatExact(Mathf.RoundToInt(totalHp)));

                if (atkCount > 0)
                {
                    summary.Append("\nATK: ").Append(atkLine);
                }

                if (defCount > 0)
                {
                    summary.Append("\nDEF: ").Append(defLine);
                }

                resonanceSummaryText.text = summary.ToString();
            }

            if (mergeAllTechButtonText != null)
            {
                mergeAllTechButtonText.text = "MERGE ALL TECH";
            }
        }

        private static string GetShortWeaponName(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.Kunai: return "Kunai";
                case WeaponId.Forcefield: return "Forcefield";
                case WeaponId.Guardian: return "Guardian";
                case WeaponId.LightningEmitter: return "Lightning";
                case WeaponId.SoccerBall: return "Soccer";
                case WeaponId.Brick: return "Brick";
                case WeaponId.Boomerang: return "Boomerang";
                case WeaponId.Molotov: return "Molotov";
                default: return weaponId.ToString();
            }
        }

        private void RefreshBagGrid()
        {
            if (bagGridContainer == null || bagItemTemplate == null)
            {
                return;
            }

            ITechPartService tech = MetaServices.TechParts;
            _sortedParts.Clear();
            if (tech != null && tech.OwnedParts != null)
            {
                for (int i = 0; i < tech.OwnedParts.Count; i++)
                {
                    if (tech.OwnedParts[i] != null)
                    {
                        _sortedParts.Add(tech.OwnedParts[i]);
                    }
                }
            }

            _sortedParts.Sort((a, b) =>
            {
                bool slottedA = tech != null && tech.IsSlotted(a.instanceId);
                bool slottedB = tech != null && tech.IsSlotted(b.instanceId);
                int cmp = slottedB.CompareTo(slottedA);
                if (cmp != 0) return cmp;
                cmp = b.rarity.CompareTo(a.rarity);
                if (cmp != 0) return cmp;
                cmp = b.level.CompareTo(a.level);
                if (cmp != 0) return cmp;
                return string.CompareOrdinal(a.itemId, b.itemId);
            });

            int visibleCount = 0;
            for (int i = 0; i < _sortedParts.Count; i++)
            {
                FutureModuleItemSave part = _sortedParts[i];
                TechPartDefinitionSO def = ResolveDefinition(part.itemId);
                bool isSlotted = tech != null && tech.IsSlotted(part.instanceId);
                string capturedId = part.instanceId;
                string tag = def != null ? (def.isAttackSlot ? "ATK" : "DEF") : "TECH";

                MetaItemSlotUI slot = GetOrCreateBagSlot(visibleCount++);
                slot.BindCustom(
                    part.instanceId,
                    part.rarity,
                    def != null ? def.icon : null,
                    false,
                    isSlotted,
                    tag + " " + MetaUIHelper.GetRarityDisplayName(part.rarity),
                    GetPartDisplayName(part, def),
                    () => HandleBagPartClicked(capturedId));
            }

            for (int i = visibleCount; i < _pooledBagSlots.Count; i++)
            {
                if (_pooledBagSlots[i] != null)
                {
                    _pooledBagSlots[i].gameObject.SetActive(false);
                }
            }
        }

        private void HandleUnequipSlot(bool isAttackSlot, int slotIndex)
        {
            ITechPartService tech = MetaServices.TechParts;
            if (tech == null)
            {
                return;
            }

            FutureModuleItemSave part = tech.GetSlottedPart(isAttackSlot, slotIndex);
            string name = GetPartDisplayName(part, part != null ? ResolveDefinition(part.itemId) : null);

            if (tech.UnequipTechPart(isAttackSlot, slotIndex))
            {
                MetaEvents.RaiseToastRequested("Unequipped " + name + ".");
                Refresh();
            }
        }

        private void HandleBagPartClicked(string instanceId)
        {
            ITechPartService tech = MetaServices.TechParts;
            if (tech == null || string.IsNullOrEmpty(instanceId))
            {
                return;
            }

            FutureModuleItemSave part = tech.GetPartByInstanceId(instanceId);
            if (part == null)
            {
                return;
            }

            TechPartDefinitionSO def = ResolveDefinition(part.itemId);
            string name = GetPartDisplayName(part, def);

            if (tech.IsSlotted(instanceId))
            {
                // Find and unequip its active slot
                for (int pass = 0; pass < 2; pass++)
                {
                    bool isAtk = pass == 0;
                    for (int i = 0; i < SlotsPerCategory; i++)
                    {
                        FutureModuleItemSave slotted = tech.GetSlottedPart(isAtk, i);
                        if (slotted != null && slotted.instanceId == instanceId)
                        {
                            if (tech.UnequipTechPart(isAtk, i))
                            {
                                MetaEvents.RaiseToastRequested("Unequipped " + name + ".");
                                Refresh();
                            }
                            return;
                        }
                    }
                }
            }
            else
            {
                if (tech.EquipTechPart(instanceId))
                {
                    MetaEvents.RaiseToastRequested("Slotted " + name + "!");
                    Refresh();
                }
                else
                {
                    MetaEvents.RaiseToastRequested("Unable to equip " + name + " (check slots or duplicate type).");
                }
            }
        }

        private TechPartDefinitionSO ResolveDefinition(string partId)
        {
            if (string.IsNullOrEmpty(partId))
            {
                return null;
            }

            TechPartDefinitionSO def = MetaServices.TechParts != null ? MetaServices.TechParts.GetDefinition(partId) : null;
            if (def == null && MetaServices.Database != null)
            {
                def = MetaServices.Database.FindTechPart(partId);
            }

            return def;
        }

        private static string GetPartDisplayName(FutureModuleItemSave part, TechPartDefinitionSO def)
        {
            if (def != null && !string.IsNullOrEmpty(def.displayName))
            {
                return def.displayName;
            }

            return part != null && !string.IsNullOrEmpty(part.itemId) ? part.itemId : "Tech Part";
        }

        private MetaItemSlotUI GetOrCreateBagSlot(int index)
        {
            while (_pooledBagSlots.Count <= index)
            {
                MetaItemSlotUI instance = Instantiate(bagItemTemplate, bagGridContainer);
                _pooledBagSlots.Add(instance);
            }

            MetaItemSlotUI slot = _pooledBagSlots[index];
            slot.gameObject.SetActive(true);
            return slot;
        }

        private void SubscribeEvents()
        {
            if (_subscribed)
            {
                return;
            }

            MetaEvents.OnInventoryChanged += HandleRefreshEvent;
            MetaEvents.OnStatsRecalculated += HandleStatsRecalculated;
            _subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_subscribed)
            {
                return;
            }

            MetaEvents.OnInventoryChanged -= HandleRefreshEvent;
            MetaEvents.OnStatsRecalculated -= HandleStatsRecalculated;
            _subscribed = false;
        }

        private void HandleRefreshEvent() => Refresh();
        private void HandleStatsRecalculated(PlayerMetaStats stats) => RefreshResonanceSummary();

        private void WireListeners()
        {
            if (_listenersWired)
            {
                return;
            }

            if (mergeAllTechButton != null)
            {
                mergeAllTechButton.onClick.AddListener(TriggerMergeAllTech);
            }

            _listenersWired = true;
        }

        private void UnwireListeners()
        {
            if (!_listenersWired)
            {
                return;
            }

            if (mergeAllTechButton != null)
            {
                mergeAllTechButton.onClick.RemoveListener(TriggerMergeAllTech);
            }

            _listenersWired = false;
        }
    }
}
