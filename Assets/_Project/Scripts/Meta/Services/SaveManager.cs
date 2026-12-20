using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Services
{
    /// <summary>
    /// Persistent Versioned Save Manager (Schema v1) with atomic write (.tmp -> .bak -> primary),
    /// backup recovery, optional XOR + Base64 obfuscation, debounced auto-save, wallet operations,
    /// account XP progression, and reward bundle granting.
    /// </summary>
    public class SaveManager : MonoBehaviour, ISaveService
    {
        public const int CurrentSchemaVersion = 1;
        public const string SaveFileName = "save_v1.json";
        private const string ObfuscatedPrefix = "SV1:";
        private const string StarterWeaponItemId = "eq_wpn_kunai";
        private const string StarterSuitItemId = "eq_suit_tactical";
        private const string StarterPetItemId = "pet_croaky";
        private const string StarterTechPartItemId = "tech_kunai";
        private const string StarterSurvivorId = "surv_common";
        private const string WelcomeMailId = "mail_welcome_v1";

        private static readonly byte[] ObfuscationKey = Encoding.UTF8.GetBytes("SurvivorIO_MetaSave_v1_Key_2026");

        [Header("Persistence Settings")]
#if UNITY_EDITOR
        [SerializeField] private bool obfuscateSave = false;
#else
        [SerializeField] private bool obfuscateSave = true;
#endif
        [SerializeField] private float dirtyAutoSaveDelay = 1.5f;

        private SaveData data;
        private bool isLoaded;
        private bool isDirty;
        private float dirtyTimer;
        private string cachedSavePath;

        public SaveData Data
        {
            get
            {
                if (!isLoaded || data == null)
                {
                    LoadOrCreate();
                }

                return data;
            }
        }

        public bool IsLoaded => isLoaded && data != null;

        public string SaveFilePath
        {
            get
            {
                if (string.IsNullOrEmpty(cachedSavePath))
                {
                    cachedSavePath = Path.Combine(Application.persistentDataPath, SaveFileName);
                }

                return cachedSavePath;
            }
        }

        private string BackupFilePath => SaveFilePath + ".bak";
        private string TempFilePath => SaveFilePath + ".tmp";

        public bool ObfuscateSave
        {
            get => obfuscateSave;
            set => obfuscateSave = value;
        }

        private void Awake()
        {
            if (MetaServices.Save == null)
            {
                MetaServices.Save = this;
            }
        }

        /// <summary>
        /// Deterministic entry point called first by AppBootstrap.
        /// Registers MetaServices.Save and loads or creates the persistent save file.
        /// </summary>
        public void Initialize()
        {
            if (MetaServices.Save is MonoBehaviour existing && existing != null && !ReferenceEquals(existing, this))
            {
                return;
            }

            MetaServices.Save = this;
            if (!isLoaded)
            {
                LoadOrCreate();
            }
        }

        private void Update()
        {
            if (!isLoaded || !isDirty)
            {
                return;
            }

            dirtyTimer += Time.unscaledDeltaTime;
            if (dirtyTimer >= Mathf.Max(0.1f, dirtyAutoSaveDelay))
            {
                SaveNow();
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus && isLoaded)
            {
                SaveNow();
            }
        }

        private void OnApplicationQuit()
        {
            if (isLoaded)
            {
                SaveNow();
            }
        }

        private void OnDestroy()
        {
            if (isLoaded && isDirty)
            {
                SaveNow();
            }

            if (ReferenceEquals(MetaServices.Save, this))
            {
                MetaServices.Save = null;
            }
        }

        public void LoadOrCreate()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            const string webPrefKey = "survivor_save_v1";
            if (PlayerPrefs.HasKey(webPrefKey))
            {
                string rawWeb = PlayerPrefs.GetString(webPrefKey, string.Empty);
                if (!string.IsNullOrEmpty(rawWeb) && TryParsePayloadString(rawWeb, out SaveData webData))
                {
                    data = webData;
                    SanitizeLoadedData(data);
                    isLoaded = true;
                    isDirty = false;
                    dirtyTimer = 0f;
                    return;
                }
            }

            data = CreateFreshSaveData();
            SanitizeLoadedData(data);
            isLoaded = true;
            SaveNow();
            return;
#else
            string primaryPath = SaveFilePath;
            string backupPath = BackupFilePath;

            if (TryReadAndParseSaveFile(primaryPath, out SaveData loadedData))
            {
                data = loadedData;
                SanitizeLoadedData(data);
                isLoaded = true;
                isDirty = false;
                dirtyTimer = 0f;
                return;
            }

            if (File.Exists(primaryPath))
            {
                Debug.LogWarning($"[SaveManager] Primary save file at '{primaryPath}' is unreadable or corrupt. Attempting backup restore.");
            }

            if (TryReadAndParseSaveFile(backupPath, out SaveData backupData))
            {
                Debug.LogWarning($"[SaveManager] Restored save data from backup '{backupPath}'.");
                data = backupData;
                SanitizeLoadedData(data);
                isLoaded = true;
                SaveNow();
                return;
            }

            data = CreateFreshSaveData();
            SanitizeLoadedData(data);
            isLoaded = true;
            SaveNow();
#endif
        }

        public void SaveNow()
        {
            if (!isLoaded || data == null)
            {
                return;
            }

            try
            {
                string json = JsonUtility.ToJson(data, !obfuscateSave);
                string payload = obfuscateSave ? EncodeObfuscatedPayload(json) : json;

#if UNITY_WEBGL && !UNITY_EDITOR
                PlayerPrefs.SetString("survivor_save_v1", payload);
                PlayerPrefs.Save();
                isDirty = false;
                dirtyTimer = 0f;
                return;
#else
                string savePath = SaveFilePath;
                string backupPath = BackupFilePath;
                string tempPath = TempFilePath;

                string directory = Path.GetDirectoryName(savePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(tempPath, payload, Encoding.UTF8);

                if (File.Exists(savePath))
                {
                    try
                    {
                        FileInfo primaryInfo = new FileInfo(savePath);
                        if (primaryInfo.Length > 0)
                        {
                            File.Copy(savePath, backupPath, true);
                        }
                    }
                    catch (Exception backupEx)
                    {
                        Debug.LogWarning($"[SaveManager] Failed to update backup file '{backupPath}': {backupEx.Message}");
                    }

                    ReplaceFileAtomically(tempPath, savePath);
                }
                else
                {
                    File.Move(tempPath, savePath);
                }

                isDirty = false;
                dirtyTimer = 0f;
#endif
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SaveManager] Failed to save persistent data to '{SaveFilePath}': {ex.Message}");
            }
        }

        public void MarkDirty(bool immediate = false)
        {
            if (!isLoaded)
            {
                LoadOrCreate();
            }

            if (immediate)
            {
                SaveNow();
                return;
            }

            isDirty = true;
        }

        public void ResetSave()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            PlayerPrefs.DeleteKey("survivor_save_v1");
            PlayerPrefs.Save();
#endif
            TryDeleteFileQuietly(SaveFilePath);
            TryDeleteFileQuietly(BackupFilePath);
            TryDeleteFileQuietly(TempFilePath);

            data = CreateFreshSaveData();
            SanitizeLoadedData(data);
            isLoaded = true;
            isDirty = false;
            dirtyTimer = 0f;
            SaveNow();

            MetaServices.DailyShop?.EnsureOffersGenerated();
            MetaServices.Settings?.ApplyAudioSettings();
            MetaServices.Stats?.Recalculate();

            Array currencyValues = Enum.GetValues(typeof(CurrencyType));
            for (int i = 0; i < currencyValues.Length; i++)
            {
                CurrencyType currency = (CurrencyType)currencyValues.GetValue(i);
                MetaEvents.RaiseCurrencyChanged(currency, GetCurrency(currency));
            }

            MetaEvents.RaiseInventoryChanged();
            MetaEvents.RaiseProfileChanged();
            MetaEvents.RaiseSettingsChanged();
            MetaEvents.RaiseRedDotsUpdated();
        }

        public int GetCurrency(CurrencyType type)
        {
            SaveData current = Data;
            List<CurrencyAmount> balances = current.wallet.balances;
            for (int i = 0; i < balances.Count; i++)
            {
                if (balances[i].currency == type)
                {
                    return balances[i].amount;
                }
            }

            return 0;
        }

        public bool TrySpendCurrency(CurrencyType type, int amount)
        {
            if (amount < 0)
            {
                return false;
            }

            if (amount == 0)
            {
                return true;
            }

            SaveData current = Data;
            List<CurrencyAmount> balances = current.wallet.balances;
            for (int i = 0; i < balances.Count; i++)
            {
                if (balances[i].currency == type)
                {
                    if (balances[i].amount < amount)
                    {
                        return false;
                    }

                    CurrencyAmount updated = balances[i];
                    updated.amount -= amount;
                    balances[i] = updated;

                    MarkDirty();
                    MetaEvents.RaiseCurrencyChanged(type, updated.amount);
                    MetaEvents.RaiseRedDotsUpdated();
                    return true;
                }
            }

            return false;
        }

        public void AddCurrency(CurrencyType type, int amount)
        {
            if (amount <= 0)
            {
                return;
            }

            SaveData current = Data;
            List<CurrencyAmount> balances = current.wallet.balances;
            int newTotal = amount;
            bool found = false;

            for (int i = 0; i < balances.Count; i++)
            {
                if (balances[i].currency == type)
                {
                    CurrencyAmount updated = balances[i];
                    long sum = (long)updated.amount + amount;
                    updated.amount = sum > int.MaxValue ? int.MaxValue : (int)sum;
                    balances[i] = updated;
                    newTotal = updated.amount;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                balances.Add(new CurrencyAmount(type, amount));
            }

            MarkDirty();
            MetaEvents.RaiseCurrencyChanged(type, newTotal);
            MetaEvents.RaiseRedDotsUpdated();
        }

        public int GetXpRequiredForNextLevel(int accountLevel)
        {
            int clampedLevel = Mathf.Max(1, accountLevel);
            return 100 + (clampedLevel - 1) * 60;
        }

        public void AddAccountXp(int xp)
        {
            if (xp <= 0)
            {
                return;
            }

            PlayerProfileSave profile = Data.profile;
            if (profile.accountLevel < 1)
            {
                profile.accountLevel = 1;
            }

            long combinedXp = (long)profile.accountXp + xp;
            profile.accountXp = combinedXp > int.MaxValue ? int.MaxValue : (int)combinedXp;

            bool leveledUp = false;
            int required = GetXpRequiredForNextLevel(profile.accountLevel);
            while (profile.accountXp >= required)
            {
                profile.accountXp -= required;
                profile.accountLevel++;
                leveledUp = true;
                required = GetXpRequiredForNextLevel(profile.accountLevel);
            }

            MarkDirty();
            MetaEvents.RaiseProfileChanged();
            if (leveledUp)
            {
                MetaEvents.RaiseRedDotsUpdated();
            }
        }

        public void GrantRewardBundle(RewardBundle bundle, bool emitPopup = false)
        {
            if (bundle == null || bundle.IsEmpty)
            {
                return;
            }

            if (bundle.currencies != null)
            {
                for (int i = 0; i < bundle.currencies.Count; i++)
                {
                    CurrencyAmount entry = bundle.currencies[i];
                    if (entry.amount > 0)
                    {
                        AddCurrency(entry.currency, entry.amount);
                    }
                }
            }

            if (bundle.accountXp > 0)
            {
                AddAccountXp(bundle.accountXp);
            }

            if (bundle.equipmentDrops != null && bundle.equipmentDrops.Count > 0)
            {
                bool grantedFallbackDirectly = false;
                for (int i = 0; i < bundle.equipmentDrops.Count; i++)
                {
                    EquipmentRewardGrant drop = bundle.equipmentDrops[i];
                    if (string.IsNullOrEmpty(drop.itemId) || !string.IsNullOrEmpty(drop.grantedInstanceId))
                    {
                        continue;
                    }

                    if (MetaServices.Equipment != null)
                    {
                        EquipmentInstanceData added = MetaServices.Equipment.AddEquipment(drop.itemId, drop.rarity, false);
                        if (added != null)
                        {
                            drop.grantedInstanceId = added.instanceId;
                            bundle.equipmentDrops[i] = drop;
                        }
                    }
                    else
                    {
                        EquipmentInstanceData fallbackItem = CreateFallbackEquipmentInstance(drop.itemId, drop.rarity);
                        Data.inventory.ownedItems.Add(fallbackItem);
                        drop.grantedInstanceId = fallbackItem.instanceId;
                        bundle.equipmentDrops[i] = drop;
                        grantedFallbackDirectly = true;
                    }
                }

                if (grantedFallbackDirectly)
                {
                    MetaEvents.RaiseInventoryChanged();
                }
            }

            if (bundle.moduleDrops != null && bundle.moduleDrops.Count > 0)
            {
                bool grantedModuleFallbackDirectly = false;
                for (int i = 0; i < bundle.moduleDrops.Count; i++)
                {
                    ModuleItemRewardGrant drop = bundle.moduleDrops[i];
                    if (string.IsNullOrEmpty(drop.itemId) || !string.IsNullOrEmpty(drop.grantedInstanceId))
                    {
                        continue;
                    }

                    if (drop.category == ItemCategory.Pet)
                    {
                        if (MetaServices.Pets != null)
                        {
                            FutureModuleItemSave addedPet = MetaServices.Pets.AddPet(drop.itemId, drop.rarity, true);
                            if (addedPet != null)
                            {
                                drop.grantedInstanceId = addedPet.instanceId;
                                bundle.moduleDrops[i] = drop;
                            }
                        }
                        else
                        {
                            FutureModuleItemSave fallbackPet = CreateModuleItemInstance(drop.itemId, drop.rarity);
                            Data.petModule.unlocked = true;
                            Data.petModule.ownedPets.Add(fallbackPet);
                            if (string.IsNullOrEmpty(Data.petModule.equippedPetInstanceId))
                            {
                                Data.petModule.equippedPetInstanceId = fallbackPet.instanceId;
                            }

                            drop.grantedInstanceId = fallbackPet.instanceId;
                            bundle.moduleDrops[i] = drop;
                            grantedModuleFallbackDirectly = true;
                        }
                    }
                    else if (drop.category == ItemCategory.TechPart)
                    {
                        if (MetaServices.TechParts != null)
                        {
                            FutureModuleItemSave addedPart = MetaServices.TechParts.AddTechPart(drop.itemId, drop.rarity, true);
                            if (addedPart != null)
                            {
                                drop.grantedInstanceId = addedPart.instanceId;
                                bundle.moduleDrops[i] = drop;
                            }
                        }
                        else
                        {
                            FutureModuleItemSave fallbackPart = CreateModuleItemInstance(drop.itemId, drop.rarity);
                            Data.techPartModule.unlocked = true;
                            Data.techPartModule.ownedParts.Add(fallbackPart);
                            drop.grantedInstanceId = fallbackPart.instanceId;
                            bundle.moduleDrops[i] = drop;
                            grantedModuleFallbackDirectly = true;
                        }
                    }
                    else if (MetaServices.Database != null && MetaServices.Database.FindSurvivor(drop.itemId) != null)
                    {
                        int shardCount = Mathf.Max(1, drop.quantityOrShards);
                        if (MetaServices.Survivors != null)
                        {
                            MetaServices.Survivors.AddSurvivorShards(drop.itemId, shardCount);
                        }
                        else
                        {
                            AddSurvivorShardsFallback(Data, drop.itemId, shardCount);
                            grantedModuleFallbackDirectly = true;
                        }

                        drop.grantedInstanceId = "shards_granted";
                        bundle.moduleDrops[i] = drop;
                    }
                }

                if (grantedModuleFallbackDirectly)
                {
                    MetaEvents.RaiseInventoryChanged();
                }
            }

            SaveNow();

            if (MetaServices.RedDots != null)
            {
                MetaServices.RedDots.RefreshAll();
            }
            else
            {
                MetaEvents.RaiseRedDotsUpdated();
            }

            if (emitPopup)
            {
                MetaEvents.RaiseRewardPopupRequested(bundle);
            }
        }

        private SaveData CreateFreshSaveData()
        {
            long nowUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long utcDay = nowUtc / 86400L;
            long utcWeek = (nowUtc + 3L * 86400L) / (7L * 86400L);

            SaveData fresh = new SaveData
            {
                schemaVersion = CurrentSchemaVersion
            };

            // Profile
            fresh.profile.playerId = GeneratePlayerId();
            fresh.profile.accountLevel = 1;
            fresh.profile.accountXp = 0;
            fresh.profile.highestChapterUnlocked = 1;
            fresh.profile.selectedChapterIndex = 1;
            fresh.profile.totalKillsAllTime = 0;

            // Starter Wallet
            fresh.wallet.balances.Add(new CurrencyAmount(CurrencyType.Energy, 30));
            fresh.wallet.balances.Add(new CurrencyAmount(CurrencyType.Gold, 1200));
            fresh.wallet.balances.Add(new CurrencyAmount(CurrencyType.Gems, 200));
            fresh.wallet.balances.Add(new CurrencyAmount(CurrencyType.ArmyKey, 1));
            fresh.wallet.balances.Add(new CurrencyAmount(CurrencyType.DesignWeapon, 5));
            fresh.wallet.balances.Add(new CurrencyAmount(CurrencyType.DesignSuit, 5));
            fresh.wallet.balances.Add(new CurrencyAmount(CurrencyType.PetKey, 2));
            fresh.wallet.balances.Add(new CurrencyAmount(CurrencyType.TechKey, 2));
            fresh.wallet.balances.Add(new CurrencyAmount(CurrencyType.SurvivorTicket, 3));
            fresh.wallet.balances.Add(new CurrencyAmount(CurrencyType.PetCookie, 25));
            fresh.wallet.balances.Add(new CurrencyAmount(CurrencyType.EnergyEssence, 25));

            // Energy & Patrol (backdate Patrol by 45 minutes so player immediately sees live loot)
            fresh.energyPatrol.lastEnergyRegenUtc = nowUtc;
            fresh.energyPatrol.patrolStartUtc = nowUtc - (45L * 60L);
            fresh.energyPatrol.lastDailyResetUtcDay = utcDay;
            fresh.energyPatrol.quickPatrolEnergyUsedToday = 0;
            fresh.energyPatrol.quickPatrolAdUsedToday = 0;

            // Missions weekly baseline
            fresh.missions.lastWeeklyResetUtcWeek = utcWeek;

            // Starter Gear (Kunai + Tactical Suit, Common Lv1, equipped)
            EquipmentInstanceData starterWeapon = new EquipmentInstanceData
            {
                instanceId = Guid.NewGuid().ToString("N"),
                itemId = StarterWeaponItemId,
                slot = EquipmentSlot.Weapon,
                rarity = ItemRarity.Common,
                grade = ItemGrade.Normal,
                level = 1,
                investedGold = 0,
                investedDesigns = 0
            };

            EquipmentInstanceData starterSuit = new EquipmentInstanceData
            {
                instanceId = Guid.NewGuid().ToString("N"),
                itemId = StarterSuitItemId,
                slot = EquipmentSlot.Suit,
                rarity = ItemRarity.Common,
                grade = ItemGrade.Normal,
                level = 1,
                investedGold = 0,
                investedDesigns = 0
            };

            fresh.inventory.ownedItems.Add(starterWeapon);
            fresh.inventory.ownedItems.Add(starterSuit);
            fresh.inventory.equippedInstanceIds = new string[MetaSlotUtility.EquipmentSlotCount];
            fresh.inventory.equippedInstanceIds[(int)EquipmentSlot.Weapon] = starterWeapon.instanceId;
            fresh.inventory.equippedInstanceIds[(int)EquipmentSlot.Suit] = starterSuit.instanceId;

            // Starter Pet (Croaky Common Lv1, equipped), Tech Part (Kunai Common Lv1, Attack Slot 0), & Survivor (Common Lv1 1★)
            FutureModuleItemSave starterPet = CreateModuleItemInstance(StarterPetItemId, ItemRarity.Common);
            fresh.petModule.unlocked = true;
            fresh.petModule.ownedPets.Add(starterPet);
            fresh.petModule.equippedPetInstanceId = starterPet.instanceId;

            FutureModuleItemSave starterTech = CreateModuleItemInstance(StarterTechPartItemId, ItemRarity.Common);
            fresh.techPartModule.unlocked = true;
            fresh.techPartModule.attackSlotIds = new string[3];
            fresh.techPartModule.defenseSlotIds = new string[3];
            fresh.techPartModule.ownedParts.Add(starterTech);
            fresh.techPartModule.attackSlotIds[0] = starterTech.instanceId;

            fresh.survivorModule.selectedSurvivorId = StarterSurvivorId;
            fresh.survivorModule.ownedSurvivors.Add(new SurvivorSaveEntry
            {
                survivorId = StarterSurvivorId,
                unlocked = true,
                level = 1,
                stars = 1,
                shards = 0
            });

            // Pre-seeded Welcome Mail & Login state
            fresh.mailAndLogin.loginDaysClaimed = 0;
            fresh.mailAndLogin.lastLoginClaimUtcDay = -1;

            MailMessageData welcomeMail = new MailMessageData
            {
                mailId = WelcomeMailId,
                title = "Welcome Survivor!",
                body = "Welcome to the city defense force! Claim this starter care package of Gems, S-Grade Keys, Pet & Tech Keys, Survivor Tickets, and Gold to power up your squad.",
                sentUtc = nowUtc,
                isRead = false,
                isClaimed = false,
                attachments = new List<CurrencyAmount>
                {
                    new CurrencyAmount(CurrencyType.Gems, 1500),
                    new CurrencyAmount(CurrencyType.SGradeKey, 5),
                    new CurrencyAmount(CurrencyType.Gold, 5000),
                    new CurrencyAmount(CurrencyType.PetKey, 2),
                    new CurrencyAmount(CurrencyType.TechKey, 2),
                    new CurrencyAmount(CurrencyType.SurvivorTicket, 3)
                }
            };
            fresh.mailAndLogin.inbox.Add(welcomeMail);

            return fresh;
        }

        private static string GeneratePlayerId()
        {
            int digits = new System.Random(Guid.NewGuid().GetHashCode()).Next(100000, 1000000);
            return "SV-" + digits;
        }

        private static EquipmentInstanceData CreateFallbackEquipmentInstance(string itemId, ItemRarity rarity)
        {
            EquipmentItemSO def = MetaServices.Database != null ? MetaServices.Database.FindEquipment(itemId) : null;
            return new EquipmentInstanceData
            {
                instanceId = Guid.NewGuid().ToString("N"),
                itemId = itemId,
                slot = def != null ? def.slot : EquipmentSlot.Weapon,
                rarity = rarity,
                grade = def != null ? def.grade : ItemGrade.Normal,
                level = 1,
                investedGold = 0,
                investedDesigns = 0
            };
        }

        private static void SanitizeLoadedData(SaveData target)
        {
            if (target == null)
            {
                return;
            }

            MigrateSaveSchemaIfNeeded(target);

            if (target.profile == null) target.profile = new PlayerProfileSave();
            if (string.IsNullOrEmpty(target.profile.playerId)) target.profile.playerId = GeneratePlayerId();
            if (target.profile.accountLevel < 1) target.profile.accountLevel = 1;
            if (target.profile.accountXp < 0) target.profile.accountXp = 0;
            if (target.profile.highestChapterUnlocked < 1) target.profile.highestChapterUnlocked = 1;
            if (target.profile.selectedChapterIndex < 1) target.profile.selectedChapterIndex = 1;
            if (target.profile.claimedChapterMilestones == null) target.profile.claimedChapterMilestones = new List<string>();
            if (target.profile.chapterRecords == null) target.profile.chapterRecords = new List<ChapterBestRecord>();

            if (target.wallet == null) target.wallet = new WalletSave();
            if (target.wallet.balances == null) target.wallet.balances = new List<CurrencyAmount>();

            if (target.energyPatrol == null) target.energyPatrol = new EnergyPatrolSave();
            long nowUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (target.energyPatrol.lastEnergyRegenUtc <= 0) target.energyPatrol.lastEnergyRegenUtc = nowUtc;
            if (target.energyPatrol.patrolStartUtc <= 0) target.energyPatrol.patrolStartUtc = nowUtc;
            if (target.energyPatrol.lastDailyResetUtcDay <= 0) target.energyPatrol.lastDailyResetUtcDay = nowUtc / 86400L;

            if (target.inventory == null) target.inventory = new EquipmentInventorySave();
            if (target.inventory.ownedItems == null) target.inventory.ownedItems = new List<EquipmentInstanceData>();
            if (target.inventory.equippedInstanceIds == null || target.inventory.equippedInstanceIds.Length != MetaSlotUtility.EquipmentSlotCount)
            {
                string[] resized = new string[MetaSlotUtility.EquipmentSlotCount];
                if (target.inventory.equippedInstanceIds != null)
                {
                    int copyLen = Mathf.Min(resized.Length, target.inventory.equippedInstanceIds.Length);
                    Array.Copy(target.inventory.equippedInstanceIds, resized, copyLen);
                }
                target.inventory.equippedInstanceIds = resized;
            }

            for (int i = 0; i < target.inventory.ownedItems.Count; i++)
            {
                EquipmentInstanceData item = target.inventory.ownedItems[i];
                if (item == null)
                {
                    continue;
                }

                if (string.IsNullOrEmpty(item.instanceId))
                {
                    item.instanceId = Guid.NewGuid().ToString("N");
                }

                if (item.level < 1)
                {
                    item.level = 1;
                }
            }

            if (target.shop == null) target.shop = new ShopPitySave();
            if (target.shop.dailyOffers == null) target.shop.dailyOffers = new List<DailyShopSlotState>();
            if (target.shop.purchasedFirstTimeIapIds == null) target.shop.purchasedFirstTimeIapIds = new List<string>();
            if (target.shop.adWatchCountsToday == null) target.shop.adWatchCountsToday = new List<DailyAdCounter>();

            if (target.missions == null) target.missions = new MissionProgressSave();
            if (target.missions.missions == null) target.missions.missions = new List<MissionStateEntry>();
            if (target.missions.claimedDailyChests == null) target.missions.claimedDailyChests = new List<int>();
            if (target.missions.claimedWeeklyChests == null) target.missions.claimedWeeklyChests = new List<int>();
            if (target.missions.lastWeeklyResetUtcWeek <= 0) target.missions.lastWeeklyResetUtcWeek = (nowUtc + 3L * 86400L) / (7L * 86400L);

            if (target.mailAndLogin == null) target.mailAndLogin = new MailAndLoginSave();
            if (target.mailAndLogin.inbox == null) target.mailAndLogin.inbox = new List<MailMessageData>();
            if (target.mailAndLogin.redeemedGiftCodes == null) target.mailAndLogin.redeemedGiftCodes = new List<string>();
            for (int i = 0; i < target.mailAndLogin.inbox.Count; i++)
            {
                if (target.mailAndLogin.inbox[i] != null && target.mailAndLogin.inbox[i].attachments == null)
                {
                    target.mailAndLogin.inbox[i].attachments = new List<CurrencyAmount>();
                }
            }

            if (target.talents == null) target.talents = new TalentSave();
            if (target.talents.levels == null) target.talents.levels = new List<TalentLevelEntry>();

            if (target.settings == null) target.settings = new SettingsSave();

            if (target.petModule == null) target.petModule = new PetModuleSave();
            if (target.petModule.ownedPets == null) target.petModule.ownedPets = new List<FutureModuleItemSave>();

            if (target.techPartModule == null) target.techPartModule = new TechPartModuleSave();
            if (target.techPartModule.attackSlotIds == null || target.techPartModule.attackSlotIds.Length != 3)
            {
                target.techPartModule.attackSlotIds = new string[3];
            }
            if (target.techPartModule.defenseSlotIds == null || target.techPartModule.defenseSlotIds.Length != 3)
            {
                target.techPartModule.defenseSlotIds = new string[3];
            }
            if (target.techPartModule.ownedParts == null) target.techPartModule.ownedParts = new List<FutureModuleItemSave>();

            if (target.collectibleModule == null) target.collectibleModule = new CollectibleModuleSave();
            if (target.collectibleModule.ownedCollectibles == null) target.collectibleModule.ownedCollectibles = new List<FutureModuleItemSave>();

            EnsureExpansionSaveDefaults(target);
        }

        private static void MigrateSaveSchemaIfNeeded(SaveData target)
        {
            if (target == null)
            {
                return;
            }

            if (target.schemaVersion <= 0)
            {
                target.schemaVersion = CurrentSchemaVersion;
                return;
            }

            if (target.schemaVersion < CurrentSchemaVersion)
            {
                // Future sequential migrations (v1 -> v2 -> ...) route here cleanly.
                target.schemaVersion = CurrentSchemaVersion;
            }
            else if (target.schemaVersion > CurrentSchemaVersion)
            {
                Debug.LogWarning($"[SaveManager] Loaded save schema v{target.schemaVersion} is newer than supported v{CurrentSchemaVersion}; preserving compatible fields.");
            }
        }

        /// <summary>
        /// Auto-heals v1 saves created before Pets, Tech Parts, and Survivors went live
        /// without wiping any existing player progress.
        /// </summary>
        public static void EnsureExpansionSaveDefaults(SaveData data)
        {
            if (data == null)
            {
                return;
            }

            // Pets module
            if (data.petModule == null) data.petModule = new PetModuleSave();
            if (data.petModule.ownedPets == null) data.petModule.ownedPets = new List<FutureModuleItemSave>();
            data.petModule.unlocked = true;

            for (int i = 0; i < data.petModule.ownedPets.Count; i++)
            {
                FutureModuleItemSave pet = data.petModule.ownedPets[i];
                if (pet == null)
                {
                    continue;
                }

                if (string.IsNullOrEmpty(pet.instanceId)) pet.instanceId = Guid.NewGuid().ToString("N");
                if (pet.level < 1) pet.level = 1;
            }

            if (data.petModule.ownedPets.Count == 0)
            {
                FutureModuleItemSave starterPet = CreateModuleItemInstance(StarterPetItemId, ItemRarity.Common);
                data.petModule.ownedPets.Add(starterPet);
                data.petModule.equippedPetInstanceId = starterPet.instanceId;
            }
            else if (string.IsNullOrEmpty(data.petModule.equippedPetInstanceId)
                || !ContainsModuleInstance(data.petModule.ownedPets, data.petModule.equippedPetInstanceId))
            {
                for (int i = 0; i < data.petModule.ownedPets.Count; i++)
                {
                    if (data.petModule.ownedPets[i] != null && !string.IsNullOrEmpty(data.petModule.ownedPets[i].instanceId))
                    {
                        data.petModule.equippedPetInstanceId = data.petModule.ownedPets[i].instanceId;
                        break;
                    }
                }
            }

            // Tech Parts module
            if (data.techPartModule == null) data.techPartModule = new TechPartModuleSave();
            if (data.techPartModule.ownedParts == null) data.techPartModule.ownedParts = new List<FutureModuleItemSave>();
            if (data.techPartModule.attackSlotIds == null || data.techPartModule.attackSlotIds.Length != 3)
            {
                string[] resizedAtk = new string[3];
                if (data.techPartModule.attackSlotIds != null)
                {
                    int len = Mathf.Min(3, data.techPartModule.attackSlotIds.Length);
                    Array.Copy(data.techPartModule.attackSlotIds, resizedAtk, len);
                }
                data.techPartModule.attackSlotIds = resizedAtk;
            }
            if (data.techPartModule.defenseSlotIds == null || data.techPartModule.defenseSlotIds.Length != 3)
            {
                string[] resizedDef = new string[3];
                if (data.techPartModule.defenseSlotIds != null)
                {
                    int len = Mathf.Min(3, data.techPartModule.defenseSlotIds.Length);
                    Array.Copy(data.techPartModule.defenseSlotIds, resizedDef, len);
                }
                data.techPartModule.defenseSlotIds = resizedDef;
            }
            data.techPartModule.unlocked = true;

            for (int i = 0; i < data.techPartModule.ownedParts.Count; i++)
            {
                FutureModuleItemSave part = data.techPartModule.ownedParts[i];
                if (part == null)
                {
                    continue;
                }

                if (string.IsNullOrEmpty(part.instanceId)) part.instanceId = Guid.NewGuid().ToString("N");
                if (part.level < 1) part.level = 1;
            }

            if (data.techPartModule.ownedParts.Count == 0)
            {
                FutureModuleItemSave starterTech = CreateModuleItemInstance(StarterTechPartItemId, ItemRarity.Common);
                data.techPartModule.ownedParts.Add(starterTech);
                if (string.IsNullOrEmpty(data.techPartModule.attackSlotIds[0]))
                {
                    data.techPartModule.attackSlotIds[0] = starterTech.instanceId;
                }
            }

            // Survivors module
            if (data.survivorModule == null) data.survivorModule = new SurvivorModuleSave();
            if (data.survivorModule.ownedSurvivors == null) data.survivorModule.ownedSurvivors = new List<SurvivorSaveEntry>();

            SurvivorSaveEntry commonEntry = null;
            for (int i = 0; i < data.survivorModule.ownedSurvivors.Count; i++)
            {
                SurvivorSaveEntry entry = data.survivorModule.ownedSurvivors[i];
                if (entry == null)
                {
                    continue;
                }

                if (entry.level < 1) entry.level = 1;
                if (entry.stars < 1) entry.stars = 1;
                if (entry.shards < 0) entry.shards = 0;

                if (string.Equals(entry.survivorId, StarterSurvivorId, StringComparison.Ordinal))
                {
                    commonEntry = entry;
                }
            }

            if (commonEntry == null)
            {
                commonEntry = new SurvivorSaveEntry
                {
                    survivorId = StarterSurvivorId,
                    unlocked = true,
                    level = 1,
                    stars = 1,
                    shards = 0
                };
                data.survivorModule.ownedSurvivors.Add(commonEntry);
            }
            else
            {
                commonEntry.unlocked = true;
            }

            bool selectedValid = false;
            if (!string.IsNullOrEmpty(data.survivorModule.selectedSurvivorId))
            {
                for (int i = 0; i < data.survivorModule.ownedSurvivors.Count; i++)
                {
                    SurvivorSaveEntry entry = data.survivorModule.ownedSurvivors[i];
                    if (entry != null
                        && entry.unlocked
                        && string.Equals(entry.survivorId, data.survivorModule.selectedSurvivorId, StringComparison.Ordinal))
                    {
                        selectedValid = true;
                        break;
                    }
                }
            }

            if (!selectedValid)
            {
                data.survivorModule.selectedSurvivorId = StarterSurvivorId;
            }
        }

        private static FutureModuleItemSave CreateModuleItemInstance(string itemId, ItemRarity rarity)
        {
            return new FutureModuleItemSave
            {
                instanceId = Guid.NewGuid().ToString("N"),
                itemId = itemId,
                rarity = rarity,
                level = 1,
                stars = 0,
                investedGold = 0,
                investedMaterials = 0
            };
        }

        private static bool ContainsModuleInstance(List<FutureModuleItemSave> list, string instanceId)
        {
            if (list == null || string.IsNullOrEmpty(instanceId))
            {
                return false;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && string.Equals(list[i].instanceId, instanceId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static void AddSurvivorShardsFallback(SaveData data, string survivorId, int shards)
        {
            if (data == null || string.IsNullOrEmpty(survivorId) || shards <= 0)
            {
                return;
            }

            if (data.survivorModule == null) data.survivorModule = new SurvivorModuleSave();
            if (data.survivorModule.ownedSurvivors == null) data.survivorModule.ownedSurvivors = new List<SurvivorSaveEntry>();

            for (int i = 0; i < data.survivorModule.ownedSurvivors.Count; i++)
            {
                SurvivorSaveEntry entry = data.survivorModule.ownedSurvivors[i];
                if (entry != null && string.Equals(entry.survivorId, survivorId, StringComparison.Ordinal))
                {
                    long sum = (long)Mathf.Max(0, entry.shards) + shards;
                    entry.shards = sum > int.MaxValue ? int.MaxValue : (int)sum;
                    return;
                }
            }

            data.survivorModule.ownedSurvivors.Add(new SurvivorSaveEntry
            {
                survivorId = survivorId,
                unlocked = string.Equals(survivorId, StarterSurvivorId, StringComparison.Ordinal),
                level = 1,
                stars = 1,
                shards = shards
            });
        }

        private static bool TryReadAndParseSaveFile(string path, out SaveData parsed)
        {
            parsed = null;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return false;
            }

            try
            {
                string raw = File.ReadAllText(path, Encoding.UTF8);
                return TryParsePayloadString(raw, out parsed);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveManager] Could not parse save file '{path}': {ex.Message}");
                return false;
            }
        }

        private static bool TryParsePayloadString(string raw, out SaveData parsed)
        {
            parsed = null;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            try
            {
                string trimmed = raw.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
                string json;

                if (trimmed.StartsWith(ObfuscatedPrefix, StringComparison.Ordinal))
                {
                    json = DecodeObfuscatedPayload(trimmed);
                }
                else if (trimmed.StartsWith("{", StringComparison.Ordinal))
                {
                    json = trimmed;
                }
                else
                {
                    return false;
                }

                if (string.IsNullOrWhiteSpace(json)
                    || !json.TrimStart().StartsWith("{", StringComparison.Ordinal)
                    || json.IndexOf("\"schemaVersion\"", StringComparison.Ordinal) < 0)
                {
                    return false;
                }

                SaveData candidate = JsonUtility.FromJson<SaveData>(json);
                if (candidate == null || candidate.profile == null || candidate.wallet == null)
                {
                    return false;
                }

                parsed = candidate;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string EncodeObfuscatedPayload(string plainJson)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(plainJson);
            ApplyXorInPlace(bytes);
            return ObfuscatedPrefix + Convert.ToBase64String(bytes);
        }

        private static string DecodeObfuscatedPayload(string obfuscatedPayload)
        {
            string base64 = obfuscatedPayload.Substring(ObfuscatedPrefix.Length).Trim();
            byte[] bytes = Convert.FromBase64String(base64);
            ApplyXorInPlace(bytes);
            return Encoding.UTF8.GetString(bytes);
        }

        private static void ApplyXorInPlace(byte[] buffer)
        {
            int keyLen = ObfuscationKey.Length;
            for (int i = 0; i < buffer.Length; i++)
            {
                buffer[i] ^= ObfuscationKey[i % keyLen];
            }
        }

        private static void ReplaceFileAtomically(string tempPath, string targetPath)
        {
            try
            {
                File.Replace(tempPath, targetPath, null, true);
            }
            catch (Exception)
            {
                // Fallback for filesystems/platforms where File.Replace across devices or locks is unsupported
                File.Copy(tempPath, targetPath, true);
                TryDeleteFileQuietly(tempPath);
            }
        }

        private static void TryDeleteFileQuietly(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception)
            {
                // Intentionally ignored during cleanup
            }
        }
    }
}
