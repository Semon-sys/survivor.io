using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Misc
{
    /// <summary>
    /// Manages Inbox Mail rewards and the 7-Day escalating Login Calendar.
    /// Registers both RedDotCategory.Mail (directly) and RedDotCategory.Login (via helper provider).
    /// </summary>
    public sealed class MailAndLoginSystem : MonoBehaviour, IMailAndLoginService
    {
        public const int TotalLoginDays = 7;
        private const string DefaultLightchaserItemId = "eq_wpn_lightchaser_s";

        private static readonly IReadOnlyList<MailMessageData> EmptyInbox = Array.Empty<MailMessageData>();

        private sealed class LoginRedDotProvider : IRedDotProvider
        {
            private readonly MailAndLoginSystem _owner;

            public LoginRedDotProvider(MailAndLoginSystem owner)
            {
                _owner = owner;
            }

            public RedDotCategory Category => RedDotCategory.Login;
            public bool HasRedDot() => _owner != null && _owner.HasLoginRedDot();
        }

        private LoginRedDotProvider _loginRedDotProvider;
        private bool _isRegistered;

        public RedDotCategory Category => RedDotCategory.Mail;

        public IReadOnlyList<MailMessageData> Inbox
        {
            get
            {
                SaveData data = GetSaveData();
                if (data == null || data.mailAndLogin == null || data.mailAndLogin.inbox == null)
                {
                    return EmptyInbox;
                }

                return data.mailAndLogin.inbox;
            }
        }

        public int UnclaimedMailCount
        {
            get
            {
                IReadOnlyList<MailMessageData> list = Inbox;
                int count = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    MailMessageData mail = list[i];
                    if (mail != null && !mail.isClaimed)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public int TotalLoginDaysClaimed
        {
            get
            {
                SaveData data = GetSaveData();
                return data != null && data.mailAndLogin != null ? Mathf.Max(0, data.mailAndLogin.loginDaysClaimed) : 0;
            }
        }

        public int CurrentLoginCycle
        {
            get
            {
                int total = TotalLoginDaysClaimed;
                if (total <= 0)
                {
                    return 1;
                }

                // When a 7-day cycle finished on an earlier UTC day, advance to the next cycle today.
                if (total % TotalLoginDays == 0 && CanClaimTodayLogin)
                {
                    return (total / TotalLoginDays) + 1;
                }

                return ((total - 1) / TotalLoginDays) + 1;
            }
        }

        public int LoginDaysClaimed
        {
            get
            {
                int total = TotalLoginDaysClaimed;
                if (total <= 0)
                {
                    return 0;
                }

                int remainder = total % TotalLoginDays;
                if (remainder == 0)
                {
                    // On the day Day 7 is claimed show 7/7; on the next UTC day roll over to 0/7 for the new cycle.
                    return CanClaimTodayLogin ? 0 : TotalLoginDays;
                }

                return remainder;
            }
        }

        public bool CanClaimTodayLogin
        {
            get
            {
                SaveData data = GetSaveData();
                if (data == null || data.mailAndLogin == null)
                {
                    return false;
                }

                long currentDay = GetCurrentUtcDay();
                return data.mailAndLogin.lastLoginClaimUtcDay < currentDay;
            }
        }

        private void Awake()
        {
            if (MetaServices.MailLogin == null || ReferenceEquals(MetaServices.MailLogin, this))
            {
                MetaServices.MailLogin = this;
            }
        }

        private void Start()
        {
            Initialize();
        }

        private void OnDestroy()
        {
            if (_isRegistered)
            {
                MetaServices.RedDots?.Unregister(this);
                if (_loginRedDotProvider != null)
                {
                    MetaServices.RedDots?.Unregister(_loginRedDotProvider);
                }

                _isRegistered = false;
            }

            if (ReferenceEquals(MetaServices.MailLogin, this))
            {
                MetaServices.MailLogin = null;
            }
        }

        /// <summary>
        /// Idempotent startup registration invoked by AppBootstrap after core services are ready.
        /// </summary>
        public void Initialize()
        {
            if (MetaServices.MailLogin == null || ReferenceEquals(MetaServices.MailLogin, this))
            {
                MetaServices.MailLogin = this;
            }

            if (!ReferenceEquals(MetaServices.MailLogin, this))
            {
                return;
            }

            if (!_isRegistered && MetaServices.RedDots != null)
            {
                _loginRedDotProvider ??= new LoginRedDotProvider(this);
                MetaServices.RedDots.Register(this);
                MetaServices.RedDots.Register(_loginRedDotProvider);
                _isRegistered = true;
            }
        }

        public bool TryClaimMail(string mailId, out RewardBundle rewards)
        {
            rewards = null;
            SaveData data = GetSaveData();
            if (data == null || data.mailAndLogin == null || data.mailAndLogin.inbox == null || string.IsNullOrEmpty(mailId))
            {
                return false;
            }

            MailMessageData target = null;
            List<MailMessageData> inbox = data.mailAndLogin.inbox;
            for (int i = 0; i < inbox.Count; i++)
            {
                if (inbox[i] != null && inbox[i].mailId == mailId)
                {
                    target = inbox[i];
                    break;
                }
            }

            if (target == null || target.isClaimed)
            {
                return false;
            }

            rewards = new RewardBundle
            {
                sourceTitle = string.IsNullOrEmpty(target.title) ? "Mail Reward" : target.title
            };

            if (target.attachments != null)
            {
                for (int i = 0; i < target.attachments.Count; i++)
                {
                    CurrencyAmount entry = target.attachments[i];
                    rewards.AddCurrency(entry.currency, entry.amount);
                }
            }

            target.isRead = true;
            target.isClaimed = true;

            if (!rewards.IsEmpty)
            {
                MetaServices.Save.GrantRewardBundle(rewards, true);
            }
            else
            {
                // P2-6: Attachment-less mails still mark read/claimed cleanly so the Mail red dot never gets stuck.
                MetaServices.Save.MarkDirty(true);
                MetaServices.RedDots?.RefreshAll();
                MetaEvents.RaiseToastRequested("Mail marked as read.");
            }

            return true;
        }

        public RewardBundle ClaimAllMail()
        {
            RewardBundle combined = new RewardBundle { sourceTitle = "Inbox Rewards" };
            SaveData data = GetSaveData();
            if (data == null || data.mailAndLogin == null || data.mailAndLogin.inbox == null)
            {
                return combined;
            }

            List<MailMessageData> inbox = data.mailAndLogin.inbox;
            bool claimedAny = false;
            for (int i = 0; i < inbox.Count; i++)
            {
                MailMessageData mail = inbox[i];
                if (mail == null || mail.isClaimed)
                {
                    continue;
                }

                mail.isRead = true;
                mail.isClaimed = true;
                claimedAny = true;

                if (mail.attachments != null)
                {
                    for (int j = 0; j < mail.attachments.Count; j++)
                    {
                        CurrencyAmount entry = mail.attachments[j];
                        combined.AddCurrency(entry.currency, entry.amount);
                    }
                }
            }

            if (claimedAny)
            {
                if (!combined.IsEmpty)
                {
                    MetaServices.Save.GrantRewardBundle(combined, true);
                }
                else
                {
                    MetaServices.Save.MarkDirty(true);
                    MetaServices.RedDots?.RefreshAll();
                }
            }

            return combined;
        }

        public bool TryClaimDailyLogin(out RewardBundle rewards)
        {
            rewards = null;
            SaveData data = GetSaveData();
            if (data == null || data.mailAndLogin == null)
            {
                return false;
            }

            if (!CanClaimTodayLogin)
            {
                MetaEvents.RaiseToastRequested("Today's login gift already claimed!");
                return false;
            }

            int nextCycleDay = LoginDaysClaimed + 1;
            rewards = PreviewLoginDayReward(nextCycleDay);

            data.mailAndLogin.loginDaysClaimed = Mathf.Max(0, data.mailAndLogin.loginDaysClaimed) + 1;
            data.mailAndLogin.lastLoginClaimUtcDay = GetCurrentUtcDay();

            MetaServices.Save.GrantRewardBundle(rewards, true);
            MetaEvents.RaiseProfileChanged();
            return true;
        }

        public RewardBundle PreviewLoginDayReward(int dayIndex1Based)
        {
            int day = Mathf.Clamp(dayIndex1Based, 1, TotalLoginDays);
            int cycle = CurrentLoginCycle;
            bool isRecurringCycle = cycle > 1;
            float cycleScale = isRecurringCycle ? (1f + Mathf.Min(cycle - 1, 3) * 0.15f) : 1f;

            RewardBundle bundle = new RewardBundle
            {
                sourceTitle = isRecurringCycle
                    ? $"Week {cycle} · Day {day} Check-In"
                    : $"Day {day} Login Gift"
            };

            if (!isRecurringCycle)
            {
                switch (day)
                {
                    case 1:
                        bundle.AddCurrency(CurrencyType.Gems, 300);
                        bundle.AddCurrency(CurrencyType.Gold, 1000);
                        break;
                    case 2:
                        bundle.AddCurrency(CurrencyType.ArmyKey, 2);
                        bundle.AddCurrency(CurrencyType.Gold, 1500);
                        break;
                    case 3:
                        bundle.AddCurrency(CurrencyType.Gems, 500);
                        bundle.AddCurrency(CurrencyType.DesignWeapon, 5);
                        break;
                    case 4:
                        bundle.AddCurrency(CurrencyType.EDFKey, 2);
                        bundle.AddCurrency(CurrencyType.Gold, 2500);
                        break;
                    case 5:
                        bundle.AddCurrency(CurrencyType.Gems, 600);
                        bundle.AddCurrency(CurrencyType.DesignWeapon, 5);
                        bundle.AddCurrency(CurrencyType.DesignSuit, 5);
                        break;
                    case 6:
                        bundle.AddCurrency(CurrencyType.SGradeKey, 2);
                        bundle.AddCurrency(CurrencyType.Gold, 4000);
                        break;
                    case 7:
                        bundle.AddCurrency(CurrencyType.Gems, 1000);
                        bundle.AddEquipment(ResolveLightchaserItemId(), ItemRarity.Excellent);
                        break;
                }
            }
            else
            {
                // Recurring weekly/monthly check-in rotation after completing the initial 7-Day welcome track.
                switch (day)
                {
                    case 1:
                        bundle.AddCurrency(CurrencyType.Gems, Mathf.RoundToInt(250 * cycleScale));
                        bundle.AddCurrency(CurrencyType.Gold, Mathf.RoundToInt(1500 * cycleScale));
                        break;
                    case 2:
                        bundle.AddCurrency(CurrencyType.PetCookie, Mathf.RoundToInt(15 * cycleScale));
                        bundle.AddCurrency(CurrencyType.PetKey, 1);
                        break;
                    case 3:
                        bundle.AddCurrency(CurrencyType.Gems, Mathf.RoundToInt(350 * cycleScale));
                        bundle.AddCurrency(CurrencyType.EnergyEssence, Mathf.RoundToInt(18 * cycleScale));
                        break;
                    case 4:
                        bundle.AddCurrency(CurrencyType.TechKey, 1);
                        bundle.AddCurrency(CurrencyType.Gold, Mathf.RoundToInt(3000 * cycleScale));
                        break;
                    case 5:
                        bundle.AddCurrency(CurrencyType.Gems, Mathf.RoundToInt(450 * cycleScale));
                        bundle.AddCurrency(CurrencyType.DesignWeapon, 8);
                        bundle.AddCurrency(CurrencyType.DesignSuit, 8);
                        break;
                    case 6:
                        bundle.AddCurrency(CurrencyType.SurvivorTicket, 2);
                        bundle.AddCurrency(CurrencyType.EnergyEssence, Mathf.RoundToInt(25 * cycleScale));
                        break;
                    case 7:
                        bundle.AddCurrency(CurrencyType.Gems, Mathf.RoundToInt(800 * cycleScale));
                        bundle.AddCurrency(CurrencyType.SGradeKey, 2);
                        bundle.AddCurrency(CurrencyType.PetCookie, Mathf.RoundToInt(25 * cycleScale));
                        break;
                }
            }

            return bundle;
        }

        public bool HasRedDot()
        {
            return UnclaimedMailCount > 0;
        }

        public bool HasLoginRedDot()
        {
            return CanClaimTodayLogin;
        }

        private static string ResolveLightchaserItemId()
        {
            MetaGameDatabaseSO db = MetaServices.Database;
            if (db == null || db.equipmentItems == null)
            {
                return DefaultLightchaserItemId;
            }

            if (db.FindEquipment(DefaultLightchaserItemId) != null)
            {
                return DefaultLightchaserItemId;
            }

            for (int i = 0; i < db.equipmentItems.Length; i++)
            {
                EquipmentItemSO item = db.equipmentItems[i];
                if (item == null || string.IsNullOrEmpty(item.itemId))
                {
                    continue;
                }

                if (item.slot == EquipmentSlot.Weapon && item.grade == ItemGrade.SGrade)
                {
                    return item.itemId;
                }
            }

            return DefaultLightchaserItemId;
        }

        private static long GetCurrentUtcDay()
        {
            if (MetaServices.TimeEnergy != null)
            {
                return MetaServices.TimeEnergy.CurrentUtcDay;
            }

            return DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 86400L;
        }

        private static SaveData GetSaveData()
        {
            return MetaServices.Save != null && MetaServices.Save.IsLoaded ? MetaServices.Save.Data : null;
        }
    }
}
