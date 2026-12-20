using System.Collections.Generic;
using System.Text;
using SurvivorIO.Meta.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Equipment, Paper-Doll Loadout, Sortable Bag Grid, Merge All / Merge Mode,
    /// Future Sub-Tab Roadmap Drawer (Tech Parts, Pets, Collectibles), and Item Detail Inspector Modal.
    /// </summary>
    public sealed class EquipmentTabView : MonoBehaviour
    {
        public const int SubTabGear = 0;
        public const int SubTabTechParts = 1;
        public const int SubTabPets = 2;
        public const int SubTabSurvivors = 3;
        public const int SubTabCollectibles = 3;

        [Header("Paper-Doll & Live Stats")]
        [SerializeField] private MetaItemSlotUI[] equippedSlots = new MetaItemSlotUI[MetaSlotUtility.EquipmentSlotCount];
        [SerializeField] private Image heroPaperDollImage;
        [SerializeField] private TMP_Text totalAtkText;
        [SerializeField] private TMP_Text totalHpText;
        [SerializeField] private TMP_Text bonusStatsText;

        [Header("Expansion Live Sub-Views (1:TechParts 2:Pets 3:Survivors)")]
        [SerializeField] private TechPartsSubView techPartsSubView;
        [SerializeField] private PetsSubView petsSubView;
        [SerializeField] private SurvivorsSubView survivorsSubView;

        [Header("Sub-Tab Switcher (0:Gear 1:TechParts 2:Pets 3:Survivors)")]
        [SerializeField] private Button[] subTabButtons = new Button[4];
        [SerializeField] private Image[] subTabBackgrounds = new Image[4];
        [SerializeField] private GameObject[] subTabRedDots = new GameObject[4];
        [SerializeField] private Sprite subTabActiveSprite;
        [SerializeField] private Sprite subTabInactiveSprite;
        [SerializeField] private GameObject gearContentRoot;
        [SerializeField] private GameObject roadmapDrawerRoot;
        [SerializeField] private TMP_Text roadmapTitleText;
        [SerializeField] private TMP_Text roadmapBodyText;
        [SerializeField] private Button roadmapBackToGearButton;
        [SerializeField] private Color activeSubTabColor = new Color(0.32f, 0.35f, 0.41f, 0.98f);
        [SerializeField] private Color inactiveSubTabColor = new Color(0.11f, 0.12f, 0.15f, 0.92f);

        [Header("Bag Controls & Grid")]
        [SerializeField] private Button sortCycleButton;
        [SerializeField] private TMP_Text sortCycleButtonText;
        [SerializeField] private Button equipBestButton;
        [SerializeField] private Button mergeAllButton;
        [SerializeField] private Button mergeModeToggleButton;
        [SerializeField] private TMP_Text mergeModeToggleText;
        [SerializeField] private RectTransform bagScrollRectTransform;
        [SerializeField] private Transform bagGridContainer;
        [SerializeField] private MetaItemSlotUI bagItemTemplate;

        [Header("Merge Mode Panel")]
        [SerializeField] private GameObject mergeModePanel;
        [SerializeField] private TMP_Text mergeModeStatusText;
        [SerializeField] private Button mergeModeConfirmButton;
        [SerializeField] private Button mergeModeCancelButton;

        [Header("Item Detail Inspector Modal")]
        [SerializeField] private GameObject inspectorModalRoot;
        [SerializeField] private Image inspectorRarityFrame;
        [SerializeField] private Image inspectorItemIcon;
        [SerializeField] private GameObject inspectorSGradeBadge;
        [SerializeField] private TMP_Text inspectorItemNameText;
        [SerializeField] private TMP_Text inspectorRarityLevelText;
        [SerializeField] private TMP_Text inspectorStatText;
        [SerializeField] private TMP_Text inspectorPerksText;
        [SerializeField] private Button inspectorEquipButton;
        [SerializeField] private TMP_Text inspectorEquipButtonText;
        [SerializeField] private Button inspectorUpgradeButton;
        [SerializeField] private TMP_Text inspectorUpgradeButtonText;
        [SerializeField] private Button inspectorLevelDownButton;
        [SerializeField] private TMP_Text inspectorLevelDownButtonText;
        [SerializeField] private Button inspectorMergeButton;
        [SerializeField] private TMP_Text inspectorMergeButtonText;
        [SerializeField] private Button inspectorCloseButton;

        private readonly List<EquipmentInstanceData> _sortedBuffer = new List<EquipmentInstanceData>(64);
        private readonly List<MetaItemSlotUI> _pooledBagSlots = new List<MetaItemSlotUI>(32);

        private UnityAction[] _subTabActions;
        private EquipmentSortMode _sortMode = EquipmentSortMode.ByRarity;
        private int _activeSubTab = SubTabGear;
        private bool _mergeModeActive;
        private string _mergePrimaryId;
        private string _mergeFodderAId;
        private string _mergeFodderBId;
        private string _inspectedInstanceId;

        private bool _subscribed;
        private bool _listenersWired;

        public EquipmentSortMode CurrentSortMode => _sortMode;
        public int ActiveSubTab => _activeSubTab;
        public bool IsMergeModeActive => _mergeModeActive;
        public bool IsInspectorOpen => inspectorModalRoot != null && inspectorModalRoot.activeSelf;

        private void Awake()
        {
            CaptureInitialSubTabSprites();
            WireListeners();
            if (bagItemTemplate != null)
            {
                bagItemTemplate.gameObject.SetActive(false);
            }

            if (inspectorModalRoot != null)
            {
                inspectorModalRoot.SetActive(false);
            }

            if (mergeModePanel != null)
            {
                mergeModePanel.SetActive(false);
            }

            if (roadmapDrawerRoot != null)
            {
                roadmapDrawerRoot.SetActive(false);
            }

            if (techPartsSubView != null)
            {
                techPartsSubView.gameObject.SetActive(false);
            }

            if (petsSubView != null)
            {
                petsSubView.gameObject.SetActive(false);
            }

            if (survivorsSubView != null)
            {
                survivorsSubView.gameObject.SetActive(false);
            }
        }

        private void OnEnable()
        {
            SubscribeEvents();
            SelectSubTabInternal(_activeSubTab, playAudio: false);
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

        public void SetupMainReferences(
            MetaItemSlotUI[] sixEquippedSlots,
            TMP_Text atkText,
            TMP_Text hpText,
            TMP_Text extraStatsText,
            Button[] subTabs,
            Image[] subTabBgs,
            GameObject gearRoot,
            GameObject roadmapRoot,
            TMP_Text roadmapTitle,
            TMP_Text roadmapBody,
            Button roadmapBackBtn,
            Button sortBtn,
            TMP_Text sortBtnLabel,
            Button mergeAllBtn,
            Button mergeModeBtn,
            TMP_Text mergeModeBtnLabel,
            Transform bagContainer,
            MetaItemSlotUI bagSlotTemplate,
            GameObject mergePanel,
            TMP_Text mergeStatusLabel,
            Button mergeConfirmBtn,
            Button mergeCancelBtn)
        {
            UnwireListeners();

            equippedSlots = sixEquippedSlots;
            totalAtkText = atkText;
            totalHpText = hpText;
            bonusStatsText = extraStatsText;
            subTabButtons = subTabs;
            subTabBackgrounds = subTabBgs;
            gearContentRoot = gearRoot;
            roadmapDrawerRoot = roadmapRoot;
            roadmapTitleText = roadmapTitle;
            roadmapBodyText = roadmapBody;
            roadmapBackToGearButton = roadmapBackBtn;
            sortCycleButton = sortBtn;
            sortCycleButtonText = sortBtnLabel;
            mergeAllButton = mergeAllBtn;
            mergeModeToggleButton = mergeModeBtn;
            mergeModeToggleText = mergeModeBtnLabel;
            bagGridContainer = bagContainer;
            bagItemTemplate = bagSlotTemplate;
            mergeModePanel = mergePanel;
            mergeModeStatusText = mergeStatusLabel;
            mergeModeConfirmButton = mergeConfirmBtn;
            mergeModeCancelButton = mergeCancelBtn;
            CaptureInitialSubTabSprites();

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

        public void SetupTabSprites(Sprite activeSprite, Sprite inactiveSprite)
        {
            subTabActiveSprite = activeSprite;
            subTabInactiveSprite = inactiveSprite;
            if (Application.isPlaying)
            {
                ApplySubTabVisuals(_activeSubTab);
            }
        }

        public void SetupEquipBestButton(Button btn)
        {
            UnwireListeners();
            equipBestButton = btn;
            if (Application.isPlaying)
            {
                WireListeners();
            }
        }

        public void SetupSubTabRedDots(GameObject[] dots)
        {
            subTabRedDots = dots;
            if (Application.isPlaying)
            {
                RefreshSubTabRedDots();
            }
        }

        public void SetupInspectorReferences(
            GameObject modalRoot,
            Image rarityFrame,
            Image itemIcon,
            GameObject sGradeBadge,
            TMP_Text itemNameLabel,
            TMP_Text rarityLevelLabel,
            TMP_Text statLabel,
            TMP_Text perksLabel,
            Button equipBtn,
            TMP_Text equipBtnLabel,
            Button upgradeBtn,
            TMP_Text upgradeBtnLabel,
            Button levelDownBtn,
            TMP_Text levelDownBtnLabel,
            Button mergeBtn,
            TMP_Text mergeBtnLabel,
            Button closeBtn)
        {
            UnwireListeners();

            inspectorModalRoot = modalRoot;
            inspectorRarityFrame = rarityFrame;
            inspectorItemIcon = itemIcon;
            inspectorSGradeBadge = sGradeBadge;
            inspectorItemNameText = itemNameLabel;
            inspectorRarityLevelText = rarityLevelLabel;
            inspectorStatText = statLabel;
            inspectorPerksText = perksLabel;
            inspectorEquipButton = equipBtn;
            inspectorEquipButtonText = equipBtnLabel;
            inspectorUpgradeButton = upgradeBtn;
            inspectorUpgradeButtonText = upgradeBtnLabel;
            inspectorLevelDownButton = levelDownBtn;
            inspectorLevelDownButtonText = levelDownBtnLabel;
            inspectorMergeButton = mergeBtn;
            inspectorMergeButtonText = mergeBtnLabel;
            inspectorCloseButton = closeBtn;

            if (inspectorModalRoot != null)
            {
                inspectorModalRoot.SetActive(false);
            }

            if (Application.isPlaying)
            {
                WireListeners();
            }
        }

        public void SetupExpansionSubViews(
            TechPartsSubView techView,
            PetsSubView petsView,
            SurvivorsSubView survivorsView,
            Image paperDollHeroImg)
        {
            techPartsSubView = techView;
            petsSubView = petsView;
            survivorsSubView = survivorsView;
            heroPaperDollImage = paperDollHeroImg;

            if (Application.isPlaying)
            {
                SelectSubTab(_activeSubTab);
                RefreshHeroPaperDoll();
            }
            else
            {
                if (techPartsSubView != null) techPartsSubView.gameObject.SetActive(false);
                if (petsSubView != null) petsSubView.gameObject.SetActive(false);
                if (survivorsSubView != null) survivorsSubView.gameObject.SetActive(false);
            }
        }

        public void Refresh()
        {
            RefreshStatsHeader();
            RefreshHeroPaperDoll();
            RefreshEquippedPaperDoll();
            RefreshBagGrid();
            RefreshMergeModePanel();
            RefreshSubTabRedDots();
            if (IsInspectorOpen)
            {
                RefreshInspectorModal();
            }

            if (_activeSubTab == SubTabTechParts && techPartsSubView != null && techPartsSubView.gameObject.activeInHierarchy)
            {
                techPartsSubView.Refresh();
            }
            else if (_activeSubTab == SubTabPets && petsSubView != null && petsSubView.gameObject.activeInHierarchy)
            {
                petsSubView.Refresh();
            }
            else if (_activeSubTab == SubTabSurvivors && survivorsSubView != null && survivorsSubView.gameObject.activeInHierarchy)
            {
                survivorsSubView.Refresh();
            }
        }

        public void SelectSubTab(int subTabIndex)
        {
            SelectSubTabInternal(subTabIndex, playAudio: true);
        }

        private void SelectSubTabInternal(int subTabIndex, bool playAudio)
        {
            int clamped = Mathf.Clamp(subTabIndex, SubTabGear, SubTabSurvivors);
            bool changed = clamped != _activeSubTab;
            _activeSubTab = clamped;

            if (playAudio && changed)
            {
                MetaUIHelper.PlayTabSwitchSfx();
            }

            ApplySubTabVisuals(_activeSubTab);

            bool isGear = _activeSubTab == SubTabGear;
            bool showTechLive = _activeSubTab == SubTabTechParts && techPartsSubView != null;
            bool showPetsLive = _activeSubTab == SubTabPets && petsSubView != null;
            bool showSurvivorsLive = _activeSubTab == SubTabSurvivors && survivorsSubView != null;

            if (gearContentRoot != null)
            {
                gearContentRoot.SetActive(isGear);
            }

            if (techPartsSubView != null)
            {
                techPartsSubView.gameObject.SetActive(showTechLive);
            }

            if (petsSubView != null)
            {
                petsSubView.gameObject.SetActive(showPetsLive);
            }

            if (survivorsSubView != null)
            {
                survivorsSubView.gameObject.SetActive(showSurvivorsLive);
            }

            if (roadmapDrawerRoot != null)
            {
                roadmapDrawerRoot.SetActive(false);
            }

            if (!isGear)
            {
                SetMergeMode(false);
            }

            if (showTechLive)
            {
                techPartsSubView.Refresh();
            }
            else if (showPetsLive)
            {
                petsSubView.Refresh();
            }
            else if (showSurvivorsLive)
            {
                survivorsSubView.Refresh();
            }
        }

        private void ApplySubTabVisuals(int activeIndex)
        {
            if (subTabBackgrounds == null)
            {
                return;
            }

            bool hasBothSprites = subTabActiveSprite != null && subTabInactiveSprite != null;
            for (int i = 0; i < subTabBackgrounds.Length; i++)
            {
                Image bg = subTabBackgrounds[i];
                if (bg == null)
                {
                    continue;
                }

                bool isActive = i == activeIndex;
                if (hasBothSprites)
                {
                    bg.sprite = isActive ? subTabActiveSprite : subTabInactiveSprite;
                    bg.color = isActive ? MetaUIHelper.ColorTabSpriteActive : MetaUIHelper.ColorTabSpriteInactive;
                }
                else
                {
                    bg.color = isActive ? activeSubTabColor : inactiveSubTabColor;
                }
            }
        }

        private void CaptureInitialSubTabSprites()
        {
            if (subTabBackgrounds == null || subTabBackgrounds.Length == 0)
            {
                return;
            }

            if (subTabActiveSprite == null && subTabBackgrounds[0] != null)
            {
                subTabActiveSprite = subTabBackgrounds[0].sprite;
            }

            if (subTabInactiveSprite == null)
            {
                for (int i = 1; i < subTabBackgrounds.Length; i++)
                {
                    if (subTabBackgrounds[i] != null && subTabBackgrounds[i].sprite != null && subTabBackgrounds[i].sprite != subTabActiveSprite)
                    {
                        subTabInactiveSprite = subTabBackgrounds[i].sprite;
                        break;
                    }
                }
            }
        }

        public void CycleSortMode()
        {
            MetaUIHelper.PlayUiClick();
            int next = ((int)_sortMode + 1) % 3;
            _sortMode = (EquipmentSortMode)next;
            RefreshBagGrid();
        }

        public void TriggerEquipBest()
        {
            IEquipmentService eq = MetaServices.Equipment;
            if (eq == null)
            {
                return;
            }

            int swapped = eq.EquipBestAll();
            if (swapped > 0)
            {
                MetaUIHelper.PlayUpgradeSfx();
                MetaEvents.RaiseToastRequested("Equipped " + swapped + " stronger gear item(s)!");
                Refresh();
            }
            else
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("Your strongest gear is already equipped!");
            }
        }

        public void SetMergeMode(bool active)
        {
            _mergeModeActive = active;
            _mergePrimaryId = null;
            _mergeFodderAId = null;
            _mergeFodderBId = null;

            if (active)
            {
                CloseInspector();
            }

            // P0-1: Shift BagScrollView down and bring MergeModePanel to front so it is visible & clickable
            RectTransform bagScrollRt = ResolveBagScrollRectTransform();
            if (bagScrollRt != null)
            {
                bagScrollRt.offsetMax = new Vector2(0f, active ? -196f : -84f);
            }

            if (mergeModePanel != null && active)
            {
                mergeModePanel.transform.SetAsLastSibling();
            }

            RefreshMergeModePanel();
            RefreshBagGrid();
        }

        private RectTransform ResolveBagScrollRectTransform()
        {
            if (bagScrollRectTransform != null)
            {
                return bagScrollRectTransform;
            }

            if (bagGridContainer != null)
            {
                ScrollRect sr = bagGridContainer.GetComponentInParent<ScrollRect>();
                if (sr != null)
                {
                    bagScrollRectTransform = sr.GetComponent<RectTransform>();
                }
            }

            return bagScrollRectTransform;
        }

        public void ToggleMergeMode()
        {
            MetaUIHelper.PlayUiClick();
            SetMergeMode(!_mergeModeActive);
        }

        public void TriggerMergeAll()
        {
            IEquipmentService eq = MetaServices.Equipment;
            if (eq == null)
            {
                return;
            }

            int merges = eq.MergeAllLowTiers(out int refundedGold, out int refundedDesigns);
            if (merges <= 0)
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("No 3-of-a-kind low-tier items ready to Merge All.");
                return;
            }

            MetaUIHelper.PlayUpgradeSfx();
            string refundSuffix = (refundedGold > 0 || refundedDesigns > 0)
                ? string.Format(" (Refunded {0} Gold & {1} Designs)", MetaUIHelper.FormatExact(refundedGold), refundedDesigns)
                : string.Empty;
            MetaEvents.RaiseToastRequested("Merged " + merges + " item(s)!" + refundSuffix);
            Refresh();
        }

        public void ConfirmMergeMode()
        {
            IEquipmentService eq = MetaServices.Equipment;
            if (eq == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(_mergePrimaryId) || string.IsNullOrEmpty(_mergeFodderAId) || string.IsNullOrEmpty(_mergeFodderBId))
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("Select 1 primary item and 2 matching fodder items to merge.");
                return;
            }

            if (eq.TryMerge(_mergePrimaryId, _mergeFodderAId, _mergeFodderBId, out int refundedGold, out int refundedDesigns))
            {
                MetaUIHelper.PlayUpgradeSfx();
                string refundText = (refundedGold > 0 || refundedDesigns > 0)
                    ? string.Format(" Refunded {0} Gold & {1} Designs!", MetaUIHelper.FormatExact(refundedGold), refundedDesigns)
                    : string.Empty;
                MetaEvents.RaiseToastRequested("Equipment merged to next rarity!" + refundText);
                _mergePrimaryId = null;
                _mergeFodderAId = null;
                _mergeFodderBId = null;
                Refresh();
            }
            else
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("Selected items cannot be merged (need 3 identical items of same rarity).");
            }
        }

        public void OpenInspector(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId))
            {
                return;
            }

            _inspectedInstanceId = instanceId;
            if (inspectorModalRoot != null)
            {
                inspectorModalRoot.SetActive(true);
                inspectorModalRoot.transform.SetAsLastSibling();
                if (inspectorModalRoot.TryGetComponent(out CanvasGroup cg))
                {
                    cg.interactable = true;
                    cg.blocksRaycasts = true;
                }
            }

            RefreshInspectorModal();
        }

        public void CloseInspector()
        {
            _inspectedInstanceId = null;
            if (inspectorModalRoot != null)
            {
                inspectorModalRoot.SetActive(false);
            }
        }

        public void OnInspectorEquipToggle()
        {
            IEquipmentService eq = MetaServices.Equipment;
            if (eq == null || string.IsNullOrEmpty(_inspectedInstanceId))
            {
                return;
            }

            EquipmentInstanceData item = eq.GetItemByInstanceId(_inspectedInstanceId);
            if (item == null)
            {
                CloseInspector();
                return;
            }

            MetaUIHelper.PlayUiClick();
            if (eq.IsEquipped(item.instanceId))
            {
                if (eq.Unequip(item.slot))
                {
                    MetaEvents.RaiseToastRequested("Unequipped " + GetItemDisplayName(item));
                }
            }
            else
            {
                if (eq.Equip(item.instanceId))
                {
                    MetaEvents.RaiseToastRequested("Equipped " + GetItemDisplayName(item));
                }
            }

            Refresh();
        }

        public void OnInspectorUpgrade()
        {
            IEquipmentService eq = MetaServices.Equipment;
            if (eq == null || string.IsNullOrEmpty(_inspectedInstanceId))
            {
                return;
            }

            if (eq.TryUpgrade(_inspectedInstanceId))
            {
                MetaUIHelper.PlayUpgradeSfx();
                Refresh();
            }
            else
            {
                MetaUIHelper.PlayUiClick();
                EquipmentInstanceData item = eq.GetItemByInstanceId(_inspectedInstanceId);
                if (item != null && item.level >= MetaSlotUtility.GetRarityMaxLevel(item.rarity))
                {
                    MetaEvents.RaiseToastRequested("Item is at max level for its rarity! Merge to raise cap.");
                }
                else
                {
                    MetaEvents.RaiseToastRequested("Not enough Gold or Slot Designs to upgrade.");
                }
            }
        }

        public void OnInspectorLevelDown()
        {
            IEquipmentService eq = MetaServices.Equipment;
            if (eq == null || string.IsNullOrEmpty(_inspectedInstanceId))
            {
                return;
            }

            if (eq.TryLevelDown(_inspectedInstanceId, out int refundedGold, out int refundedDesigns))
            {
                MetaUIHelper.PlayClaimSfx();
                MetaEvents.RaiseToastRequested(string.Format(
                    "Level Down 100% Refund: +{0} Gold, +{1} Designs!",
                    MetaUIHelper.FormatExact(refundedGold),
                    refundedDesigns));
                Refresh();
            }
            else
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("Item is already Level 1.");
            }
        }

        public void OnInspectorMerge()
        {
            IEquipmentService eq = MetaServices.Equipment;
            if (eq == null || string.IsNullOrEmpty(_inspectedInstanceId))
            {
                return;
            }

            if (!TryFindMatchingFodder(_inspectedInstanceId, out string fodderA, out string fodderB))
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("Need 2 more identical copies of the same rarity to merge.");
                return;
            }

            if (eq.TryMerge(_inspectedInstanceId, fodderA, fodderB, out int refundedGold, out int refundedDesigns))
            {
                MetaUIHelper.PlayUpgradeSfx();
                string refundMsg = (refundedGold > 0 || refundedDesigns > 0)
                    ? string.Format(" Refunded {0} Gold & {1} Designs from fodder!", MetaUIHelper.FormatExact(refundedGold), refundedDesigns)
                    : string.Empty;
                MetaEvents.RaiseToastRequested("Merged to next rarity!" + refundMsg);
                Refresh();
            }
        }

        private void RefreshStatsHeader()
        {
            PlayerMetaStats stats = MetaServices.Stats != null
                ? MetaServices.Stats.CurrentStats
                : PlayerMetaStats.CreateDefault();

            if (totalAtkText != null)
            {
                totalAtkText.text = "ATK " + MetaUIHelper.FormatExact(Mathf.RoundToInt(stats.TotalAtk));
            }

            if (totalHpText != null)
            {
                totalHpText.text = "HP " + MetaUIHelper.FormatExact(Mathf.RoundToInt(stats.TotalHp));
            }

            if (bonusStatsText != null)
            {
                bonusStatsText.text = string.Format(
                    "Crit +{0:0.#}%  |  Speed +{1:0.#}%  |  Weapon: {2}",
                    stats.critChance * 100f,
                    stats.moveSpeedPct * 100f,
                    stats.startingWeaponId);
            }
        }

        private void RefreshHeroPaperDoll()
        {
            if (heroPaperDollImage == null)
            {
                return;
            }

            ISurvivorService survivors = MetaServices.Survivors;
            string selectedId = survivors != null ? survivors.SelectedSurvivorId : null;
            SurvivorDefinitionSO def = null;
            if (survivors != null && !string.IsNullOrEmpty(selectedId))
            {
                def = survivors.GetDefinition(selectedId);
            }

            if (def == null && MetaServices.Database != null && !string.IsNullOrEmpty(selectedId))
            {
                def = MetaServices.Database.FindSurvivor(selectedId);
            }

            if (def != null && def.portraitIcon != null)
            {
                heroPaperDollImage.sprite = def.portraitIcon;
                heroPaperDollImage.enabled = true;
            }
        }

        private void RefreshEquippedPaperDoll()
        {
            if (equippedSlots == null)
            {
                return;
            }

            IEquipmentService eq = MetaServices.Equipment;
            int count = Mathf.Min(equippedSlots.Length, MetaSlotUtility.EquipmentSlotCount);
            for (int i = 0; i < count; i++)
            {
                MetaItemSlotUI slotUI = equippedSlots[i];
                if (slotUI == null)
                {
                    continue;
                }

                EquipmentSlot slotType = (EquipmentSlot)i;
                EquipmentInstanceData equipped = eq != null ? eq.GetEquippedItem(slotType) : null;
                if (equipped != null)
                {
                    EquipmentItemSO def = eq.GetDefinition(equipped.itemId);
                    string capturedId = equipped.instanceId;
                    slotUI.BindEquipment(
                        equipped,
                        def,
                        true,
                        () => HandleItemClicked(capturedId),
                        _mergeModeActive && IsSelectedForMerge(capturedId));
                }
                else
                {
                    string slotName = MetaUIHelper.GetSlotDisplayName(slotType);
                    slotUI.SetEmpty(
                        slotName,
                        () => MetaEvents.RaiseToastRequested("Tap any " + slotName + " in your bag to equip!"),
                        MetaUIHelper.GetSlotSilhouette(slotType));
                }
            }
        }

        private void RefreshSubTabRedDots()
        {
            if (subTabRedDots == null || subTabRedDots.Length == 0)
            {
                return;
            }

            IRedDotRegistry dots = MetaServices.RedDots;
            SetSubTabDot(SubTabGear, dots != null && dots.HasRedDot(RedDotCategory.Equipment));
            SetSubTabDot(SubTabTechParts, dots != null && dots.HasRedDot(RedDotCategory.TechParts));
            SetSubTabDot(SubTabPets, dots != null && dots.HasRedDot(RedDotCategory.Pets));
            SetSubTabDot(SubTabSurvivors, dots != null && dots.HasRedDot(RedDotCategory.Survivors));
        }

        private void SetSubTabDot(int index, bool visible)
        {
            if (subTabRedDots != null && index >= 0 && index < subTabRedDots.Length && subTabRedDots[index] != null)
            {
                subTabRedDots[index].SetActive(visible);
            }
        }

        private void RefreshBagGrid()
        {
            if (sortCycleButtonText != null)
            {
                sortCycleButtonText.text = "Sort: " + GetSortModeLabel(_sortMode);
            }

            if (bagGridContainer == null || bagItemTemplate == null)
            {
                return;
            }

            IEquipmentService eq = MetaServices.Equipment;
            _sortedBuffer.Clear();
            if (eq != null)
            {
                eq.GetSortedInventory(_sortedBuffer, _sortMode);
            }

            int visibleCount = 0;
            for (int i = 0; i < _sortedBuffer.Count; i++)
            {
                EquipmentInstanceData item = _sortedBuffer[i];
                if (item == null)
                {
                    continue;
                }

                MetaItemSlotUI slot = GetOrCreateBagSlot(visibleCount++);
                EquipmentItemSO def = eq.GetDefinition(item.itemId);
                bool isEquipped = eq.IsEquipped(item.instanceId);
                string capturedId = item.instanceId;

                slot.BindEquipment(
                    item,
                    def,
                    isEquipped,
                    () => HandleItemClicked(capturedId),
                    _mergeModeActive && IsSelectedForMerge(capturedId));
            }

            for (int i = visibleCount; i < _pooledBagSlots.Count; i++)
            {
                if (_pooledBagSlots[i] != null)
                {
                    _pooledBagSlots[i].gameObject.SetActive(false);
                }
            }
        }

        private void RefreshMergeModePanel()
        {
            if (mergeModeToggleText != null)
            {
                mergeModeToggleText.text = _mergeModeActive ? "EXIT MERGE" : "MERGE MODE";
            }

            if (mergeModePanel != null)
            {
                mergeModePanel.SetActive(_mergeModeActive);
            }

            if (!_mergeModeActive)
            {
                return;
            }

            IEquipmentService eq = MetaServices.Equipment;
            if (mergeModeStatusText != null)
            {
                if (string.IsNullOrEmpty(_mergePrimaryId))
                {
                    mergeModeStatusText.text = "MERGE MODE: Tap Primary item, then 2 identical copies.";
                }
                else
                {
                    EquipmentInstanceData primary = eq?.GetItemByInstanceId(_mergePrimaryId);
                    int fodderCount = (string.IsNullOrEmpty(_mergeFodderAId) ? 0 : 1) + (string.IsNullOrEmpty(_mergeFodderBId) ? 0 : 1);
                    mergeModeStatusText.text = string.Format(
                        "Primary: {0} ({1}) | Fodder: {2}/2",
                        GetItemDisplayName(primary),
                        primary != null ? MetaUIHelper.GetRarityDisplayName(primary.rarity) : string.Empty,
                        fodderCount);
                }
            }

            if (mergeModeConfirmButton != null)
            {
                bool ready = eq != null
                    && !string.IsNullOrEmpty(_mergePrimaryId)
                    && !string.IsNullOrEmpty(_mergeFodderAId)
                    && !string.IsNullOrEmpty(_mergeFodderBId)
                    && eq.CanMerge(_mergePrimaryId, _mergeFodderAId, _mergeFodderBId);
                mergeModeConfirmButton.interactable = ready;
                MetaUIHelper.ApplyButtonColor(mergeModeConfirmButton, ready ? MetaUIHelper.ColorBtnGreen : MetaUIHelper.ColorBtnDisabled);
            }
        }

        private void HandleItemClicked(string instanceId)
        {
            if (!_mergeModeActive)
            {
                OpenInspector(instanceId);
                return;
            }

            IEquipmentService eq = MetaServices.Equipment;
            if (eq == null)
            {
                return;
            }

            EquipmentInstanceData clicked = eq.GetItemByInstanceId(instanceId);
            if (clicked == null)
            {
                return;
            }

            if (clicked.rarity >= ItemRarity.Legend)
            {
                MetaEvents.RaiseToastRequested("Legend rarity is already maximum tier!");
                return;
            }

            // Toggle off if already selected
            if (_mergePrimaryId == instanceId)
            {
                _mergePrimaryId = null;
                _mergeFodderAId = null;
                _mergeFodderBId = null;
                RefreshMergeModePanel();
                RefreshBagGrid();
                RefreshEquippedPaperDoll();
                return;
            }

            if (_mergeFodderAId == instanceId)
            {
                _mergeFodderAId = null;
                RefreshMergeModePanel();
                RefreshBagGrid();
                RefreshEquippedPaperDoll();
                return;
            }

            if (_mergeFodderBId == instanceId)
            {
                _mergeFodderBId = null;
                RefreshMergeModePanel();
                RefreshBagGrid();
                RefreshEquippedPaperDoll();
                return;
            }

            // Pick Primary first
            if (string.IsNullOrEmpty(_mergePrimaryId))
            {
                _mergePrimaryId = instanceId;
                // Auto-select matching fodder if available to save taps
                if (TryFindMatchingFodder(_mergePrimaryId, out string autoA, out string autoB))
                {
                    _mergeFodderAId = autoA;
                    _mergeFodderBId = autoB;
                }
            }
            else
            {
                EquipmentInstanceData primary = eq.GetItemByInstanceId(_mergePrimaryId);
                if (primary == null || primary.itemId != clicked.itemId || primary.rarity != clicked.rarity)
                {
                    MetaEvents.RaiseToastRequested("Fodder must match Primary item and rarity!");
                    return;
                }

                if (string.IsNullOrEmpty(_mergeFodderAId))
                {
                    _mergeFodderAId = instanceId;
                }
                else if (string.IsNullOrEmpty(_mergeFodderBId))
                {
                    _mergeFodderBId = instanceId;
                }
                else
                {
                    _mergeFodderBId = instanceId;
                }
            }

            RefreshMergeModePanel();
            RefreshBagGrid();
            RefreshEquippedPaperDoll();
        }

        private void RefreshInspectorModal()
        {
            IEquipmentService eq = MetaServices.Equipment;
            EquipmentInstanceData item = eq != null ? eq.GetItemByInstanceId(_inspectedInstanceId) : null;
            if (item == null)
            {
                CloseInspector();
                return;
            }

            EquipmentItemSO def = eq.GetDefinition(item.itemId);
            bool isEquipped = eq.IsEquipped(item.instanceId);
            int maxLevel = MetaSlotUtility.GetRarityMaxLevel(item.rarity);
            float statVal = eq.ComputeItemStatValue(item);
            bool isAtk = MetaSlotUtility.IsAttackSlot(item.slot);

            if (inspectorRarityFrame != null)
            {
                Sprite rarityFrame = MetaUIHelper.GetRarityFrame(item.rarity);
                if (rarityFrame != null)
                {
                    inspectorRarityFrame.sprite = rarityFrame;
                    inspectorRarityFrame.color = Color.white;
                }
                else
                {
                    inspectorRarityFrame.color = MetaSlotUtility.GetRarityColor(item.rarity);
                }
            }

            if (inspectorItemIcon != null)
            {
                Sprite icon = def != null ? def.icon : null;
                inspectorItemIcon.sprite = icon;
                inspectorItemIcon.enabled = icon != null;
            }

            if (inspectorSGradeBadge != null)
            {
                inspectorSGradeBadge.SetActive(item.grade == ItemGrade.SGrade || (def != null && def.grade == ItemGrade.SGrade));
            }

            if (inspectorItemNameText != null)
            {
                inspectorItemNameText.text = GetItemDisplayName(item);
            }

            if (inspectorRarityLevelText != null)
            {
                inspectorRarityLevelText.text = string.Format(
                    "{0} {1}  |  Lv.{2} / {3}",
                    MetaUIHelper.GetRarityDisplayName(item.rarity),
                    MetaUIHelper.GetSlotDisplayName(item.slot),
                    item.level,
                    maxLevel);
            }

            if (inspectorStatText != null)
            {
                string statKind = isAtk ? "ATK" : "HP";
                int roundedStat = Mathf.RoundToInt(statVal);
                string baseLine = statKind + " +" + MetaUIHelper.FormatExact(roundedStat);

                // P2-2: Stat Delta Comparison vs currently equipped item in same slot
                if (!isEquipped)
                {
                    EquipmentInstanceData currentEq = eq.GetEquippedItem(item.slot);
                    int eqStat = currentEq != null ? Mathf.RoundToInt(eq.ComputeItemStatValue(currentEq)) : 0;
                    int delta = roundedStat - eqStat;
                    if (delta > 0)
                    {
                        baseLine += string.Format("  <color=#E2E8F0>(+{0} {1})</color>", MetaUIHelper.FormatExact(delta), statKind);
                    }
                    else if (delta < 0)
                    {
                        baseLine += string.Format("  <color=#D4A5A5>(-{0} {1})</color>", MetaUIHelper.FormatExact(Mathf.Abs(delta)), statKind);
                    }
                    else
                    {
                        baseLine += "  <color=#8E96A4>(Same)</color>";
                    }
                }

                inspectorStatText.text = baseLine;
            }

            if (inspectorPerksText != null)
            {
                inspectorPerksText.text = BuildPerksDescription(item, def);
            }

            if (inspectorEquipButton != null)
            {
                MetaUIHelper.ApplyButtonColor(inspectorEquipButton, isEquipped ? MetaUIHelper.ColorBtnBlue : MetaUIHelper.ColorBtnGold);
            }

            if (inspectorEquipButtonText != null)
            {
                inspectorEquipButtonText.text = isEquipped ? "UNEQUIP" : "EQUIP";
            }

            // Upgrade button
            int goldCost = eq.GetUpgradeGoldCost(item);
            int designCost = eq.GetUpgradeDesignCost(item);
            bool atMax = item.level >= maxLevel;
            bool canUpgrade = eq.CanUpgrade(item.instanceId);
            if (inspectorUpgradeButton != null)
            {
                inspectorUpgradeButton.interactable = !atMax;
                MetaUIHelper.ApplyButtonColor(
                    inspectorUpgradeButton,
                    (!atMax && canUpgrade) ? MetaUIHelper.ColorBtnGreen : MetaUIHelper.ColorBtnDisabled);
            }

            if (inspectorUpgradeButtonText != null)
            {
                inspectorUpgradeButtonText.text = atMax
                    ? "MAX LEVEL"
                    : string.Format("UPGRADE ({0}G + {1} Des)", MetaUIHelper.FormatNumber(goldCost), designCost);
            }

            // Level Down (100% Free Refund) button
            bool canLevelDown = eq.CanLevelDown(item.instanceId);
            if (inspectorLevelDownButton != null)
            {
                inspectorLevelDownButton.interactable = canLevelDown;
                MetaUIHelper.ApplyButtonColor(
                    inspectorLevelDownButton,
                    canLevelDown ? MetaUIHelper.ColorBtnBlue : MetaUIHelper.ColorBtnDisabled);
            }

            if (inspectorLevelDownButtonText != null)
            {
                inspectorLevelDownButtonText.text = canLevelDown
                    ? "LEVEL DOWN (100% REFUND)"
                    : "LV.1 (NO REFUND)";
            }

            // Merge (+1 Rarity) button
            bool canMerge = TryFindMatchingFodder(item.instanceId, out _, out _);
            if (inspectorMergeButton != null)
            {
                inspectorMergeButton.interactable = item.rarity < ItemRarity.Legend && canMerge;
                MetaUIHelper.ApplyButtonColor(
                    inspectorMergeButton,
                    (item.rarity < ItemRarity.Legend && canMerge) ? MetaUIHelper.ColorBtnGold : MetaUIHelper.ColorBtnDisabled);
            }

            if (inspectorMergeButtonText != null)
            {
                if (item.rarity >= ItemRarity.Legend)
                {
                    inspectorMergeButtonText.text = "MAX RARITY";
                }
                else
                {
                    inspectorMergeButtonText.text = canMerge
                        ? "MERGE -> " + MetaUIHelper.GetRarityDisplayName(item.rarity + 1).ToUpperInvariant()
                        : "MERGE (NEED 2 COPIES)";
                }
            }
        }

        private bool TryFindMatchingFodder(string primaryId, out string fodderA, out string fodderB)
        {
            fodderA = null;
            fodderB = null;
            IEquipmentService eq = MetaServices.Equipment;
            if (eq == null)
            {
                return false;
            }

            EquipmentInstanceData primary = eq.GetItemByInstanceId(primaryId);
            if (primary == null || primary.rarity >= ItemRarity.Legend)
            {
                return false;
            }

            IReadOnlyList<EquipmentInstanceData> owned = eq.OwnedItems;
            if (owned == null)
            {
                return false;
            }

            // Prefer unequipped, lowest-level fodder first
            List<EquipmentInstanceData> candidates = new List<EquipmentInstanceData>(4);
            for (int i = 0; i < owned.Count; i++)
            {
                EquipmentInstanceData candidate = owned[i];
                if (candidate == null || candidate.instanceId == primaryId)
                {
                    continue;
                }

                if (candidate.itemId == primary.itemId && candidate.rarity == primary.rarity)
                {
                    candidates.Add(candidate);
                }
            }

            if (candidates.Count < 2)
            {
                return false;
            }

            candidates.Sort((a, b) =>
            {
                int eqA = eq.IsEquipped(a.instanceId) ? 1 : 0;
                int eqB = eq.IsEquipped(b.instanceId) ? 1 : 0;
                int cmp = eqA.CompareTo(eqB);
                return cmp != 0 ? cmp : a.level.CompareTo(b.level);
            });

            string candA = candidates[0].instanceId;
            string candB = candidates[1].instanceId;
            if (eq.CanMerge(primaryId, candA, candB))
            {
                fodderA = candA;
                fodderB = candB;
                return true;
            }

            return false;
        }

        private string BuildPerksDescription(EquipmentInstanceData item, EquipmentItemSO def)
        {
            if (def == null)
            {
                return "Standard survivor gear.";
            }

            StringBuilder sb = new StringBuilder(256);
            if (!string.IsNullOrEmpty(def.description))
            {
                sb.AppendLine(def.description);
            }

            ItemRarity[] milestones = { ItemRarity.Good, ItemRarity.Better, ItemRarity.Excellent, ItemRarity.Epic, ItemRarity.Legend };
            for (int i = 0; i < milestones.Length; i++)
            {
                string perk = def.GetRarityPerk(milestones[i]);
                if (string.IsNullOrEmpty(perk))
                {
                    continue;
                }

                // P2-2: Strip duplicate rarity prefixes like "Good: Good: +25%..."
                string rarityName = MetaUIHelper.GetRarityDisplayName(milestones[i]);
                string trimmedPerk = perk.Trim();
                string prefixWithColon = rarityName + ":";
                if (trimmedPerk.StartsWith(prefixWithColon, System.StringComparison.OrdinalIgnoreCase))
                {
                    trimmedPerk = trimmedPerk.Substring(prefixWithColon.Length).TrimStart();
                }

                bool unlocked = item.rarity >= milestones[i];
                if (unlocked)
                {
                    sb.Append("<color=#E5E7EB>[ACTIVE] ")
                      .Append(rarityName)
                      .Append(": ")
                      .Append(trimmedPerk)
                      .AppendLine("</color>");
                }
                else
                {
                    sb.Append("<color=#7B8494>[LOCKED] ")
                      .Append(rarityName)
                      .Append(": ")
                      .Append(trimmedPerk)
                      .AppendLine("</color>");
                }
            }

            return sb.ToString().TrimEnd();
        }

        private string GetItemDisplayName(EquipmentInstanceData item)
        {
            if (item == null)
            {
                return "Unknown Item";
            }

            EquipmentItemSO def = MetaServices.Equipment != null ? MetaServices.Equipment.GetDefinition(item.itemId) : null;
            return def != null && !string.IsNullOrEmpty(def.displayName) ? def.displayName : item.itemId;
        }

        private bool IsSelectedForMerge(string instanceId)
        {
            return !string.IsNullOrEmpty(instanceId)
                && (instanceId == _mergePrimaryId || instanceId == _mergeFodderAId || instanceId == _mergeFodderBId);
        }

        private string GetSortModeLabel(EquipmentSortMode mode)
        {
            switch (mode)
            {
                case EquipmentSortMode.ByRarity: return "Rarity";
                case EquipmentSortMode.BySlot: return "Slot";
                case EquipmentSortMode.ByLevel: return "Level";
                default: return mode.ToString();
            }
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

            MetaEvents.OnInventoryChanged += HandleInventoryChanged;
            MetaEvents.OnStatsRecalculated += HandleStatsRecalculated;
            MetaEvents.OnCurrencyChanged += HandleCurrencyChanged;
            MetaEvents.OnProfileChanged += HandleProfileChanged;
            MetaEvents.OnRedDotsUpdated += HandleRedDotsUpdated;
            _subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_subscribed)
            {
                return;
            }

            MetaEvents.OnInventoryChanged -= HandleInventoryChanged;
            MetaEvents.OnStatsRecalculated -= HandleStatsRecalculated;
            MetaEvents.OnCurrencyChanged -= HandleCurrencyChanged;
            MetaEvents.OnProfileChanged -= HandleProfileChanged;
            MetaEvents.OnRedDotsUpdated -= HandleRedDotsUpdated;
            _subscribed = false;
        }

        private void HandleInventoryChanged() => Refresh();
        private void HandleProfileChanged() => RefreshHeroPaperDoll();
        private void HandleStatsRecalculated(PlayerMetaStats stats) => RefreshStatsHeader();
        private void HandleRedDotsUpdated() => RefreshSubTabRedDots();
        private void HandleCurrencyChanged(CurrencyType type, int amount)
        {
            if (IsInspectorOpen)
            {
                RefreshInspectorModal();
            }
        }

        private void WireListeners()
        {
            if (_listenersWired)
            {
                return;
            }

            if (subTabButtons != null)
            {
                _subTabActions = new UnityAction[subTabButtons.Length];
                for (int i = 0; i < subTabButtons.Length; i++)
                {
                    if (subTabButtons[i] != null)
                    {
                        int captured = i;
                        UnityAction action = () => SelectSubTab(captured);
                        _subTabActions[i] = action;
                        subTabButtons[i].onClick.AddListener(action);
                    }
                }
            }

            if (roadmapBackToGearButton != null)
            {
                roadmapBackToGearButton.onClick.AddListener(ReturnToGearSubTab);
            }

            if (sortCycleButton != null)
            {
                sortCycleButton.onClick.AddListener(CycleSortMode);
            }

            if (equipBestButton != null)
            {
                equipBestButton.onClick.AddListener(TriggerEquipBest);
            }

            if (mergeAllButton != null)
            {
                mergeAllButton.onClick.AddListener(TriggerMergeAll);
            }

            if (mergeModeToggleButton != null)
            {
                mergeModeToggleButton.onClick.AddListener(ToggleMergeMode);
            }

            if (mergeModeConfirmButton != null)
            {
                mergeModeConfirmButton.onClick.AddListener(ConfirmMergeMode);
            }

            if (mergeModeCancelButton != null)
            {
                mergeModeCancelButton.onClick.AddListener(ExitMergeMode);
            }

            if (inspectorEquipButton != null)
            {
                inspectorEquipButton.onClick.AddListener(OnInspectorEquipToggle);
            }

            if (inspectorUpgradeButton != null)
            {
                inspectorUpgradeButton.onClick.AddListener(OnInspectorUpgrade);
            }

            if (inspectorLevelDownButton != null)
            {
                inspectorLevelDownButton.onClick.AddListener(OnInspectorLevelDown);
            }

            if (inspectorMergeButton != null)
            {
                inspectorMergeButton.onClick.AddListener(OnInspectorMerge);
            }

            if (inspectorCloseButton != null)
            {
                inspectorCloseButton.onClick.AddListener(CloseInspector);
            }

            _listenersWired = true;
        }

        private void UnwireListeners()
        {
            if (!_listenersWired)
            {
                return;
            }

            if (subTabButtons != null && _subTabActions != null)
            {
                int len = Mathf.Min(subTabButtons.Length, _subTabActions.Length);
                for (int i = 0; i < len; i++)
                {
                    if (subTabButtons[i] != null && _subTabActions[i] != null)
                    {
                        subTabButtons[i].onClick.RemoveListener(_subTabActions[i]);
                    }
                }
            }

            if (roadmapBackToGearButton != null)
            {
                roadmapBackToGearButton.onClick.RemoveListener(ReturnToGearSubTab);
            }

            if (sortCycleButton != null)
            {
                sortCycleButton.onClick.RemoveListener(CycleSortMode);
            }

            if (equipBestButton != null)
            {
                equipBestButton.onClick.RemoveListener(TriggerEquipBest);
            }

            if (mergeAllButton != null)
            {
                mergeAllButton.onClick.RemoveListener(TriggerMergeAll);
            }

            if (mergeModeToggleButton != null)
            {
                mergeModeToggleButton.onClick.RemoveListener(ToggleMergeMode);
            }

            if (mergeModeConfirmButton != null)
            {
                mergeModeConfirmButton.onClick.RemoveListener(ConfirmMergeMode);
            }

            if (mergeModeCancelButton != null)
            {
                mergeModeCancelButton.onClick.RemoveListener(ExitMergeMode);
            }

            if (inspectorEquipButton != null)
            {
                inspectorEquipButton.onClick.RemoveListener(OnInspectorEquipToggle);
            }

            if (inspectorUpgradeButton != null)
            {
                inspectorUpgradeButton.onClick.RemoveListener(OnInspectorUpgrade);
            }

            if (inspectorLevelDownButton != null)
            {
                inspectorLevelDownButton.onClick.RemoveListener(OnInspectorLevelDown);
            }

            if (inspectorMergeButton != null)
            {
                inspectorMergeButton.onClick.RemoveListener(OnInspectorMerge);
            }

            if (inspectorCloseButton != null)
            {
                inspectorCloseButton.onClick.RemoveListener(CloseInspector);
            }

            _listenersWired = false;
        }

        private void ReturnToGearSubTab() => SelectSubTab(SubTabGear);
        private void ExitMergeMode() => SetMergeMode(false);
    }
}
