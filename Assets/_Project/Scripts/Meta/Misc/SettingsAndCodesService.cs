using System;
using System.Collections.Generic;
using SurvivorIO.Juice;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Misc
{
    /// <summary>
    /// Persists user settings (audio, haptics, virtual joystick, reduced VFX),
    /// copies Player ID to clipboard, and redeems single-use gift codes.
    /// </summary>
    public sealed class SettingsAndCodesService : MonoBehaviour, ISettingsAndCodesService
    {
        private const string CodeSurvivor2026 = "SURVIVOR2026";
        private const string CodeFreeGems = "FREEGEMS";
        private const string CodePatrolBoost = "PATROLBOOST";
        private const string CodeMegaSwarm = "MEGASWARM";

        private readonly SettingsSave _fallbackSettings = new SettingsSave();

        public SettingsSave Settings
        {
            get
            {
                SaveData data = GetSaveData();
                if (data == null)
                {
                    return _fallbackSettings;
                }

                if (data.settings == null)
                {
                    data.settings = new SettingsSave();
                }

                return data.settings;
            }
        }

        private void Awake()
        {
            if (MetaServices.Settings == null || ReferenceEquals(MetaServices.Settings, this))
            {
                MetaServices.Settings = this;
            }
        }

        private void Start()
        {
            Initialize();
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(MetaServices.Settings, this))
            {
                MetaServices.Settings = null;
            }
        }

        /// <summary>
        /// Idempotent startup registration invoked by AppBootstrap after core services are ready.
        /// </summary>
        public void Initialize()
        {
            if (MetaServices.Settings == null || ReferenceEquals(MetaServices.Settings, this))
            {
                MetaServices.Settings = this;
            }

            if (!ReferenceEquals(MetaServices.Settings, this))
            {
                return;
            }

            ApplyAudioSettings();
        }

        public void SetBgmVolume(float volume)
        {
            float clamped = Mathf.Clamp01(volume);
            if (Mathf.Approximately(Settings.bgmVolume, clamped))
            {
                return;
            }

            Settings.bgmVolume = clamped;
            ApplyAudioSettings();
            MetaServices.Save?.MarkDirty(false);
            MetaEvents.RaiseSettingsChanged();
        }

        public void SetSfxVolume(float volume)
        {
            float clamped = Mathf.Clamp01(volume);
            if (Mathf.Approximately(Settings.sfxVolume, clamped))
            {
                return;
            }

            Settings.sfxVolume = clamped;
            ApplyAudioSettings();
            MetaServices.Save?.MarkDirty(false);
            MetaEvents.RaiseSettingsChanged();
        }

        public void SetHapticsEnabled(bool enabled)
        {
            if (Settings.hapticsEnabled == enabled)
            {
                return;
            }

            Settings.hapticsEnabled = enabled;
            MetaServices.Save?.MarkDirty(false);
            MetaEvents.RaiseSettingsChanged();
        }

        public void SetShowVirtualJoystick(bool visible)
        {
            if (Settings.showVirtualJoystick == visible)
            {
                return;
            }

            Settings.showVirtualJoystick = visible;
            MetaServices.Save?.MarkDirty(false);
            MetaEvents.RaiseSettingsChanged();
        }

        public void SetReducedVfx(bool reduced)
        {
            if (Settings.reducedVfx == reduced)
            {
                return;
            }

            Settings.reducedVfx = reduced;
            MetaServices.Save?.MarkDirty(false);
            MetaEvents.RaiseSettingsChanged();
        }

        public void ApplyAudioSettings()
        {
            // P1-10: Keep AudioListener master at 1f so SFX slider never attenuates or mutes BGM;
            // delegate independent BGM & SFX channel volumes solely to ProceduralAudioManager.
            AudioListener.volume = 1f;
            if (ProceduralAudioManager.Instance != null)
            {
                ProceduralAudioManager.Instance.SyncSettings();
            }
        }

        public string CopyPlayerIdToClipboard()
        {
            SaveData data = GetSaveData();
            string playerId = data != null && data.profile != null && !string.IsNullOrEmpty(data.profile.playerId)
                ? data.profile.playerId
                : "SV-100001";

            GUIUtility.systemCopyBuffer = playerId;
            MetaEvents.RaiseToastRequested($"Copied Player ID: {playerId}");
            return playerId;
        }

        public bool TryRedeemGiftCode(string rawCode, out RewardBundle rewards, out string message)
        {
            rewards = null;
            SaveData data = GetSaveData();
            if (data == null || data.mailAndLogin == null)
            {
                message = "Save data not loaded.";
                MetaEvents.RaiseToastRequested(message);
                return false;
            }

            string normalized = string.IsNullOrWhiteSpace(rawCode)
                ? string.Empty
                : rawCode.Trim().ToUpperInvariant();

            if (string.IsNullOrEmpty(normalized))
            {
                message = "Please enter a gift code.";
                MetaEvents.RaiseToastRequested(message);
                return false;
            }

            if (data.mailAndLogin.redeemedGiftCodes == null)
            {
                data.mailAndLogin.redeemedGiftCodes = new List<string>();
            }

            if (HasRedeemedCode(data.mailAndLogin.redeemedGiftCodes, normalized))
            {
                message = "Gift code already redeemed!";
                MetaEvents.RaiseToastRequested(message);
                return false;
            }

            rewards = BuildGiftCodeRewards(normalized);
            if (rewards == null)
            {
                message = "Invalid gift code.";
                MetaEvents.RaiseToastRequested(message);
                return false;
            }

            data.mailAndLogin.redeemedGiftCodes.Add(normalized);
            MetaServices.Save.GrantRewardBundle(rewards, true);

            message = $"Redeemed {normalized}!";
            MetaEvents.RaiseToastRequested(message);
            return true;
        }

        private static bool HasRedeemedCode(List<string> redeemedCodes, string normalizedCode)
        {
            for (int i = 0; i < redeemedCodes.Count; i++)
            {
                if (string.Equals(redeemedCodes[i], normalizedCode, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static RewardBundle BuildGiftCodeRewards(string normalizedCode)
        {
            switch (normalizedCode)
            {
                case CodeSurvivor2026:
                {
                    RewardBundle bundle = new RewardBundle { sourceTitle = $"Gift Code: {CodeSurvivor2026}" };
                    bundle.AddCurrency(CurrencyType.Gems, 1000);
                    bundle.AddCurrency(CurrencyType.SGradeKey, 2);
                    bundle.AddCurrency(CurrencyType.Gold, 5000);
                    return bundle;
                }
                case CodeFreeGems:
                {
                    RewardBundle bundle = new RewardBundle { sourceTitle = $"Gift Code: {CodeFreeGems}" };
                    bundle.AddCurrency(CurrencyType.Gems, 600);
                    bundle.AddCurrency(CurrencyType.Energy, 15);
                    return bundle;
                }
                case CodePatrolBoost:
                {
                    RewardBundle bundle = new RewardBundle { sourceTitle = $"Gift Code: {CodePatrolBoost}" };
                    bundle.AddCurrency(CurrencyType.Gold, 3500);
                    bundle.AddCurrency(CurrencyType.DesignWeapon, 10);
                    bundle.AddCurrency(CurrencyType.DesignSuit, 10);
                    bundle.AddCurrency(CurrencyType.EDFKey, 1);
                    return bundle;
                }
                case CodeMegaSwarm:
                {
                    RewardBundle bundle = new RewardBundle { sourceTitle = $"Gift Code: {CodeMegaSwarm}" };
                    bundle.AddCurrency(CurrencyType.Gems, 5000);
                    bundle.AddCurrency(CurrencyType.PetKey, 5);
                    bundle.AddCurrency(CurrencyType.TechKey, 5);
                    bundle.AddCurrency(CurrencyType.SurvivorTicket, 10);
                    bundle.AddCurrency(CurrencyType.PetCookie, 60);
                    bundle.AddCurrency(CurrencyType.EnergyEssence, 60);
                    bundle.AddCurrency(CurrencyType.Gold, 5000);
                    return bundle;
                }
                default:
                    return null;
            }
        }

        private static SaveData GetSaveData()
        {
            return MetaServices.Save != null && MetaServices.Save.IsLoaded ? MetaServices.Save.Data : null;
        }
    }
}
