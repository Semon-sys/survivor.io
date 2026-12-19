using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Live Companion Pets Equipment sub-view.
    /// Displays the equipped companion pet showcase (rarity frame, icon, name, rarity/level/stars,
    /// ATK/HP, combat skill, Feed/Level Up button, Merge All Pets button) and a clickable pooled grid
    /// of owned pets for deploying any companion.
    /// </summary>
    public sealed class PetsSubView : MonoBehaviour
    {
        [Header("Equipped Companion Showcase")]
        [SerializeField] private Image equippedRarityFrame;
        [SerializeField] private Image equippedPetIcon;
        [SerializeField] private TMP_Text equippedNameText;
        [SerializeField] private TMP_Text equippedRarityLevelText;
        [SerializeField] private TMP_Text equippedStatsText;
        [SerializeField] private TMP_Text equippedSkillText;
        [SerializeField] private Button feedLevelUpButton;
        [SerializeField] private TMP_Text feedLevelUpButtonText;
        [SerializeField] private Button levelDownPetButton;
        [SerializeField] private TMP_Text levelDownPetButtonText;
        [SerializeField] private Button mergeAllPetsButton;
        [SerializeField] private TMP_Text mergeAllPetsButtonText;

        [Header("Owned Pets Grid")]
        [SerializeField] private Transform petGridContainer;
        [SerializeField] private MetaItemSlotUI petSlotTemplate;

        [SerializeField] private Color emptyFrameColor = new Color(0.22f, 0.25f, 0.32f, 0.85f);

        private readonly List<FutureModuleItemSave> _sortedPets = new List<FutureModuleItemSave>(24);
        private readonly List<MetaItemSlotUI> _pooledPetSlots = new List<MetaItemSlotUI>(16);

        private bool _subscribed;
        private bool _listenersWired;

        private void Awake()
        {
            WireListeners();
            if (petSlotTemplate != null)
            {
                petSlotTemplate.gameObject.SetActive(false);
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
            Image rarityFrame,
            Image petIcon,
            TMP_Text petNameLabel,
            TMP_Text rarityLevelLabel,
            TMP_Text statsLabel,
            TMP_Text skillLabel,
            Button feedBtn,
            TMP_Text feedBtnLabel,
            Button mergeAllBtn,
            Transform gridContainer,
            MetaItemSlotUI slotTemplate,
            TMP_Text mergeAllBtnLabel = null)
        {
            UnwireListeners();

            equippedRarityFrame = rarityFrame;
            equippedPetIcon = petIcon;
            equippedNameText = petNameLabel;
            equippedRarityLevelText = rarityLevelLabel;
            equippedStatsText = statsLabel;
            equippedSkillText = skillLabel;
            feedLevelUpButton = feedBtn;
            feedLevelUpButtonText = feedBtnLabel;
            mergeAllPetsButton = mergeAllBtn;
            mergeAllPetsButtonText = mergeAllBtnLabel;
            petGridContainer = gridContainer;
            petSlotTemplate = slotTemplate;

            if (petSlotTemplate != null)
            {
                petSlotTemplate.gameObject.SetActive(false);
            }

            if (Application.isPlaying)
            {
                WireListeners();
                Refresh();
            }
        }

        public void SetupLevelDownButton(Button btn, TMP_Text label = null)
        {
            UnwireListeners();
            levelDownPetButton = btn;
            levelDownPetButtonText = label;
            if (Application.isPlaying)
            {
                WireListeners();
                RefreshEquippedShowcase();
            }
        }

        public void Refresh()
        {
            RefreshEquippedShowcase();
            RefreshOwnedPetsGrid();
        }

        public void TriggerFeedEquippedPet()
        {
            IPetService pets = MetaServices.Pets;
            if (pets == null)
            {
                return;
            }

            FutureModuleItemSave equipped = pets.GetEquippedPet();
            if (equipped == null)
            {
                MetaEvents.RaiseToastRequested("Equip a companion pet first!");
                return;
            }

            int maxLevel = MetaSlotUtility.GetRarityMaxLevel(equipped.rarity);
            if (equipped.level >= maxLevel)
            {
                MetaEvents.RaiseToastRequested("Pet is at max level for its rarity! Merge 3 copies to raise cap.");
                return;
            }

            if (pets.TryUpgradePet(equipped.instanceId))
            {
                MetaUIHelper.PlayUpgradeSfx();
                PetDefinitionSO def = ResolveDefinition(equipped.itemId);
                string petName = GetPetDisplayName(equipped, def);
                MetaEvents.RaiseToastRequested("Fed " + petName + " -> Lv." + equipped.level + "!");
                Refresh();
            }
            else
            {
                MetaUIHelper.PlayUiClick();
                int goldCost = pets.GetUpgradeGoldCost(equipped);
                int cookieCost = pets.GetUpgradeCookieCost(equipped);
                MetaEvents.RaiseToastRequested(string.Format(
                    "Need {0} Gold and {1} Cookies to level up!",
                    MetaUIHelper.FormatExact(goldCost),
                    cookieCost));
            }
        }

        public void TriggerLevelDownEquippedPet()
        {
            IPetService pets = MetaServices.Pets;
            if (pets == null)
            {
                return;
            }

            FutureModuleItemSave equipped = pets.GetEquippedPet();
            if (equipped == null)
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("No companion pet equipped.");
                return;
            }

            if (pets.TryLevelDownPet(equipped.instanceId, out int refundedGold, out int refundedCookies))
            {
                MetaUIHelper.PlayClaimSfx();
                MetaEvents.RaiseToastRequested(string.Format(
                    "Pet Level Down 100% Refund: +{0} Gold, +{1} Cookies!",
                    MetaUIHelper.FormatExact(refundedGold),
                    refundedCookies));
                Refresh();
            }
            else
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("Pet is already Level 1.");
            }
        }

        public void TriggerMergeAllPets()
        {
            IPetService pets = MetaServices.Pets;
            if (pets == null)
            {
                return;
            }

            int merges = pets.MergeAllPets(out int refundedGold, out int refundedCookies);
            if (merges <= 0)
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("No 3-of-a-kind pets ready to merge.");
                return;
            }

            MetaUIHelper.PlayUpgradeSfx();
            string refundSuffix = (refundedGold > 0 || refundedCookies > 0)
                ? string.Format(" (Refunded {0}G & {1} Cookies)", MetaUIHelper.FormatExact(refundedGold), refundedCookies)
                : string.Empty;
            MetaEvents.RaiseToastRequested("Merged " + merges + " companion pet(s)!" + refundSuffix);
            Refresh();
        }

        private void RefreshEquippedShowcase()
        {
            IPetService pets = MetaServices.Pets;
            FutureModuleItemSave equipped = pets != null ? pets.GetEquippedPet() : null;
            int ownedCookies = MetaServices.Save != null ? MetaServices.Save.GetCurrency(CurrencyType.PetCookie) : 0;

            if (mergeAllPetsButtonText != null)
            {
                mergeAllPetsButtonText.text = "MERGE ALL PETS";
            }

            if (equipped == null)
            {
                if (equippedRarityFrame != null) equippedRarityFrame.color = emptyFrameColor;
                if (equippedPetIcon != null)
                {
                    equippedPetIcon.sprite = null;
                    equippedPetIcon.enabled = false;
                }
                if (equippedNameText != null) equippedNameText.text = "No Companion Equipped";
                if (equippedRarityLevelText != null) equippedRarityLevelText.text = "Cookies: " + MetaUIHelper.FormatExact(ownedCookies);
                if (equippedStatsText != null) equippedStatsText.text = "ATK +0   |   HP +0";
                if (equippedSkillText != null) equippedSkillText.text = "Open Pet Supplies in the Shop or tap any owned pet below to deploy your battle companion!";
                if (feedLevelUpButton != null)
                {
                    feedLevelUpButton.interactable = false;
                    MetaUIHelper.ApplyButtonColor(feedLevelUpButton, MetaUIHelper.ColorBtnDisabled);
                }
                if (feedLevelUpButtonText != null) feedLevelUpButtonText.text = "NO PET EQUIPPED";
                if (levelDownPetButton != null)
                {
                    levelDownPetButton.interactable = false;
                    MetaUIHelper.ApplyButtonColor(levelDownPetButton, MetaUIHelper.ColorBtnDisabled);
                }
                if (levelDownPetButtonText != null) levelDownPetButtonText.text = "LV.1";
                return;
            }

            PetDefinitionSO def = ResolveDefinition(equipped.itemId);
            int maxLevel = MetaSlotUtility.GetRarityMaxLevel(equipped.rarity);
            float petAtk = pets.ComputePetAtk(equipped);
            float petHp = pets.ComputePetHp(equipped);

            if (equippedRarityFrame != null)
            {
                Sprite rarityFrame = MetaUIHelper.GetRarityFrame(equipped.rarity);
                if (rarityFrame != null)
                {
                    equippedRarityFrame.sprite = rarityFrame;
                    equippedRarityFrame.color = Color.white;
                }
                else
                {
                    equippedRarityFrame.color = MetaSlotUtility.GetRarityColor(equipped.rarity);
                }
            }

            if (equippedPetIcon != null)
            {
                Sprite sprite = def != null ? def.icon : null;
                equippedPetIcon.sprite = sprite;
                equippedPetIcon.enabled = sprite != null;
            }

            if (equippedNameText != null)
            {
                equippedNameText.text = GetPetDisplayName(equipped, def);
            }

            if (equippedRarityLevelText != null)
            {
                string starPart = equipped.stars > 0 ? "  |  " + equipped.stars + "-Star" : string.Empty;
                equippedRarityLevelText.text = string.Format(
                    "{0}  |  Lv.{1}/{2}{3}  |  Cookies: {4}",
                    MetaUIHelper.GetRarityDisplayName(equipped.rarity),
                    Mathf.Max(1, equipped.level),
                    maxLevel,
                    starPart,
                    MetaUIHelper.FormatExact(ownedCookies));
            }

            if (equippedStatsText != null)
            {
                equippedStatsText.text = string.Format(
                    "ATK +{0}   |   HP +{1}",
                    MetaUIHelper.FormatExact(Mathf.RoundToInt(petAtk)),
                    MetaUIHelper.FormatExact(Mathf.RoundToInt(petHp)));
            }

            if (equippedSkillText != null)
            {
                equippedSkillText.text = def != null && !string.IsNullOrEmpty(def.skillDescription)
                    ? def.skillDescription
                    : "Fights autonomously alongside your survivor in battle.";
            }

            bool atMax = equipped.level >= maxLevel;
            int goldCost = pets.GetUpgradeGoldCost(equipped);
            int cookieCost = pets.GetUpgradeCookieCost(equipped);
            bool canUpgrade = pets.CanUpgradePet(equipped.instanceId);

            if (feedLevelUpButton != null)
            {
                feedLevelUpButton.interactable = !atMax;
                MetaUIHelper.ApplyButtonColor(
                    feedLevelUpButton,
                    (!atMax && canUpgrade) ? MetaUIHelper.ColorBtnGreen : MetaUIHelper.ColorBtnDisabled);
            }

            if (feedLevelUpButtonText != null)
            {
                feedLevelUpButtonText.text = atMax
                    ? "MAX LEVEL"
                    : string.Format(
                        "FEED ({0}G + {1} Cookie)",
                        MetaUIHelper.FormatNumber(goldCost),
                        cookieCost);
            }

            bool canLevelDown = pets.CanLevelDownPet(equipped.instanceId);
            if (levelDownPetButton != null)
            {
                levelDownPetButton.interactable = canLevelDown;
                MetaUIHelper.ApplyButtonColor(
                    levelDownPetButton,
                    canLevelDown ? MetaUIHelper.ColorBtnBlue : MetaUIHelper.ColorBtnDisabled);
            }

            if (levelDownPetButtonText != null)
            {
                levelDownPetButtonText.text = canLevelDown ? "LEVEL DOWN (100%)" : "LV.1";
            }
        }

        private void RefreshOwnedPetsGrid()
        {
            if (petGridContainer == null || petSlotTemplate == null)
            {
                return;
            }

            IPetService pets = MetaServices.Pets;
            _sortedPets.Clear();
            if (pets != null && pets.OwnedPets != null)
            {
                for (int i = 0; i < pets.OwnedPets.Count; i++)
                {
                    if (pets.OwnedPets[i] != null)
                    {
                        _sortedPets.Add(pets.OwnedPets[i]);
                    }
                }
            }

            _sortedPets.Sort((a, b) =>
            {
                bool eqA = pets != null && pets.IsEquipped(a.instanceId);
                bool eqB = pets != null && pets.IsEquipped(b.instanceId);
                int cmp = eqB.CompareTo(eqA);
                if (cmp != 0) return cmp;
                cmp = b.rarity.CompareTo(a.rarity);
                if (cmp != 0) return cmp;
                cmp = b.level.CompareTo(a.level);
                if (cmp != 0) return cmp;
                return string.CompareOrdinal(a.itemId, b.itemId);
            });

            int visibleCount = 0;
            for (int i = 0; i < _sortedPets.Count; i++)
            {
                FutureModuleItemSave pet = _sortedPets[i];
                PetDefinitionSO def = ResolveDefinition(pet.itemId);
                bool isEquipped = pets != null && pets.IsEquipped(pet.instanceId);
                string capturedId = pet.instanceId;

                MetaItemSlotUI slot = GetOrCreatePetSlot(visibleCount++);
                // P2-3: Pass isSelected: false so active pet keeps its true rarity border and relies on EQ badge
                slot.BindCustom(
                    pet.instanceId,
                    pet.rarity,
                    def != null ? def.icon : null,
                    false,
                    isEquipped,
                    "Lv." + Mathf.Max(1, pet.level),
                    GetPetDisplayName(pet, def),
                    () => HandlePetSlotClicked(capturedId),
                    false);
            }

            for (int i = visibleCount; i < _pooledPetSlots.Count; i++)
            {
                if (_pooledPetSlots[i] != null)
                {
                    _pooledPetSlots[i].gameObject.SetActive(false);
                }
            }
        }

        private void HandlePetSlotClicked(string instanceId)
        {
            IPetService pets = MetaServices.Pets;
            if (pets == null || string.IsNullOrEmpty(instanceId))
            {
                return;
            }

            FutureModuleItemSave pet = pets.GetPetByInstanceId(instanceId);
            if (pet == null)
            {
                return;
            }

            string name = GetPetDisplayName(pet, ResolveDefinition(pet.itemId));
            if (pets.IsEquipped(instanceId))
            {
                MetaEvents.RaiseToastRequested(name + " is already deployed as your active companion!");
                return;
            }

            if (pets.EquipPet(instanceId))
            {
                MetaEvents.RaiseToastRequested("Deployed " + name + "!");
                Refresh();
            }
        }

        private PetDefinitionSO ResolveDefinition(string petId)
        {
            if (string.IsNullOrEmpty(petId))
            {
                return null;
            }

            PetDefinitionSO def = MetaServices.Pets != null ? MetaServices.Pets.GetDefinition(petId) : null;
            if (def == null && MetaServices.Database != null)
            {
                def = MetaServices.Database.FindPet(petId);
            }

            return def;
        }

        private static string GetPetDisplayName(FutureModuleItemSave pet, PetDefinitionSO def)
        {
            if (def != null && !string.IsNullOrEmpty(def.displayName))
            {
                return def.displayName;
            }

            return pet != null && !string.IsNullOrEmpty(pet.itemId) ? pet.itemId : "Companion Pet";
        }

        private MetaItemSlotUI GetOrCreatePetSlot(int index)
        {
            while (_pooledPetSlots.Count <= index)
            {
                MetaItemSlotUI instance = Instantiate(petSlotTemplate, petGridContainer);
                _pooledPetSlots.Add(instance);
            }

            MetaItemSlotUI slot = _pooledPetSlots[index];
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
            MetaEvents.OnCurrencyChanged += HandleCurrencyChanged;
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
            MetaEvents.OnCurrencyChanged -= HandleCurrencyChanged;
            MetaEvents.OnStatsRecalculated -= HandleStatsRecalculated;
            _subscribed = false;
        }

        private void HandleRefreshEvent() => Refresh();
        private void HandleCurrencyChanged(CurrencyType type, int amount)
        {
            if (type == CurrencyType.Gold || type == CurrencyType.PetCookie)
            {
                RefreshEquippedShowcase();
            }
        }
        private void HandleStatsRecalculated(PlayerMetaStats stats) => RefreshEquippedShowcase();

        private void WireListeners()
        {
            if (_listenersWired)
            {
                return;
            }

            if (feedLevelUpButton != null)
            {
                feedLevelUpButton.onClick.AddListener(TriggerFeedEquippedPet);
            }

            if (levelDownPetButton != null)
            {
                levelDownPetButton.onClick.AddListener(TriggerLevelDownEquippedPet);
            }

            if (mergeAllPetsButton != null)
            {
                mergeAllPetsButton.onClick.AddListener(TriggerMergeAllPets);
            }

            _listenersWired = true;
        }

        private void UnwireListeners()
        {
            if (!_listenersWired)
            {
                return;
            }

            if (feedLevelUpButton != null)
            {
                feedLevelUpButton.onClick.RemoveListener(TriggerFeedEquippedPet);
            }

            if (levelDownPetButton != null)
            {
                levelDownPetButton.onClick.RemoveListener(TriggerLevelDownEquippedPet);
            }

            if (mergeAllPetsButton != null)
            {
                mergeAllPetsButton.onClick.RemoveListener(TriggerMergeAllPets);
            }

            _listenersWired = false;
        }
    }
}
