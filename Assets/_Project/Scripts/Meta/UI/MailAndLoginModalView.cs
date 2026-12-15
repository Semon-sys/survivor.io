using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Combined Inbox Mail & 7-Day Login Calendar modal view.
    /// Supports switching cleanly between Inbox Mail (Claim / Claim All, clearly displaying Welcome Survivor! gift)
    /// and 7-Day Login Calendar (7 day reward cards + Claim Today button).
    /// </summary>
    public sealed class MailAndLoginModalView : MonoBehaviour
    {
        [Header("Root & Mode Switch")]
        [SerializeField] private GameObject modalRoot;
        [SerializeField] private Button closeButton;
        [SerializeField] private Button mailTabButton;
        [SerializeField] private Button loginTabButton;
        [SerializeField] private Image mailTabBg;
        [SerializeField] private Image loginTabBg;
        [SerializeField] private GameObject mailSectionRoot;
        [SerializeField] private GameObject loginSectionRoot;
        [SerializeField] private Color activeTabColor = new Color(0.98f, 0.72f, 0.18f, 1f);
        [SerializeField] private Color inactiveTabColor = new Color(0.20f, 0.24f, 0.32f, 1f);

        [Header("Inbox Mail Section")]
        [SerializeField] private Transform mailListContainer;
        [SerializeField] private MetaCardRowUI mailRowTemplate;
        [SerializeField] private TMP_Text mailEmptyText;
        [SerializeField] private Button claimAllMailButton;

        [Header("7-Day Login Section")]
        [SerializeField] private MetaCardRowUI[] loginDayCards = new MetaCardRowUI[7];
        [SerializeField] private TMP_Text loginStatusText;
        [SerializeField] private Button claimTodayLoginButton;
        [SerializeField] private TMP_Text claimTodayButtonText;

        private readonly List<MetaCardRowUI> _pooledMailRows = new List<MetaCardRowUI>(8);
        private bool _showingLogin;
        private bool _subscribed;
        private bool _listenersWired;

        public bool IsOpen => modalRoot != null ? modalRoot.activeSelf : gameObject.activeSelf;
        public bool IsShowingLogin => _showingLogin;

        private void Awake()
        {
            WireListeners();
            if (mailRowTemplate != null)
            {
                mailRowTemplate.gameObject.SetActive(false);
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
            Button mailTabBtn,
            Button loginTabBtn,
            Image mailTabBackground,
            Image loginTabBackground,
            GameObject mailRoot,
            GameObject loginRoot,
            Transform mailContainer,
            MetaCardRowUI mailTemplate,
            TMP_Text emptyMailLabel,
            Button claimAllBtn,
            MetaCardRowUI[] sevenDayCards,
            TMP_Text loginStatusLabel,
            Button claimTodayBtn,
            TMP_Text claimTodayBtnLabel)
        {
            UnwireListeners();

            modalRoot = root;
            closeButton = closeBtn;
            mailTabButton = mailTabBtn;
            loginTabButton = loginTabBtn;
            mailTabBg = mailTabBackground;
            loginTabBg = loginTabBackground;
            mailSectionRoot = mailRoot;
            loginSectionRoot = loginRoot;
            mailListContainer = mailContainer;
            mailRowTemplate = mailTemplate;
            mailEmptyText = emptyMailLabel;
            claimAllMailButton = claimAllBtn;
            loginDayCards = sevenDayCards;
            loginStatusText = loginStatusLabel;
            claimTodayLoginButton = claimTodayBtn;
            claimTodayButtonText = claimTodayBtnLabel;

            if (mailRowTemplate != null)
            {
                mailRowTemplate.gameObject.SetActive(false);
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

        public void OpenMail()
        {
            _showingLogin = false;
            OpenModal();
        }

        public void OpenLogin()
        {
            _showingLogin = true;
            OpenModal();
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

        public void Refresh()
        {
            if (mailSectionRoot != null)
            {
                mailSectionRoot.SetActive(!_showingLogin);
            }

            if (loginSectionRoot != null)
            {
                loginSectionRoot.SetActive(_showingLogin);
            }

            if (mailTabBg != null)
            {
                mailTabBg.color = !_showingLogin ? activeTabColor : inactiveTabColor;
            }

            if (loginTabBg != null)
            {
                loginTabBg.color = _showingLogin ? activeTabColor : inactiveTabColor;
            }

            RefreshMailInbox();
            RefreshLoginCalendar();
        }

        public void ClaimMail(string mailId)
        {
            IMailAndLoginService service = MetaServices.MailLogin;
            if (service == null || string.IsNullOrEmpty(mailId))
            {
                return;
            }

            if (service.TryClaimMail(mailId, out RewardBundle rewards))
            {
                if (rewards != null && !rewards.IsEmpty)
                {
                    MetaEvents.RaiseRewardPopupRequested(rewards);
                }
                Refresh();
            }
        }

        public void ClaimAllMail()
        {
            IMailAndLoginService service = MetaServices.MailLogin;
            if (service == null)
            {
                return;
            }

            RewardBundle rewards = service.ClaimAllMail();
            if (rewards == null || rewards.IsEmpty)
            {
                MetaEvents.RaiseToastRequested("No unclaimed mail gifts remaining.");
                return;
            }

            MetaEvents.RaiseRewardPopupRequested(rewards);
            Refresh();
        }

        public void ClaimTodayLogin()
        {
            IMailAndLoginService service = MetaServices.MailLogin;
            if (service == null)
            {
                return;
            }

            if (!service.CanClaimTodayLogin)
            {
                MetaEvents.RaiseToastRequested("Today's check-in reward has already been claimed!");
                return;
            }

            if (service.TryClaimDailyLogin(out RewardBundle rewards))
            {
                if (rewards != null && !rewards.IsEmpty)
                {
                    MetaEvents.RaiseRewardPopupRequested(rewards);
                }
                Refresh();
            }
        }

        private void RefreshMailInbox()
        {
            IMailAndLoginService service = MetaServices.MailLogin;
            IReadOnlyList<MailMessageData> inbox = service != null ? service.Inbox : null;
            int count = inbox != null ? inbox.Count : 0;

            if (mailEmptyText != null)
            {
                mailEmptyText.gameObject.SetActive(count == 0);
                mailEmptyText.text = "Your inbox is empty.";
            }

            if (claimAllMailButton != null)
            {
                claimAllMailButton.interactable = service != null && service.UnclaimedMailCount > 0;
            }

            if (mailListContainer == null || mailRowTemplate == null)
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                MailMessageData mail = inbox[i];
                MetaCardRowUI row = GetOrCreateMailRow(i);
                string attachmentSummary = FormatMailAttachments(mail);
                string capturedId = mail.mailId;
                bool canClaim = !mail.isClaimed && mail.attachments != null && mail.attachments.Count > 0;

                row.Bind(
                    mail.title,
                    mail.body,
                    attachmentSummary,
                    mail.isClaimed ? "CLAIMED" : "CLAIM",
                    canClaim,
                    () => ClaimMail(capturedId),
                    -1f,
                    mail.isClaimed ? "READ" : "NEW",
                    mail.isClaimed
                        ? new Color(0.15f, 0.19f, 0.25f, 0.85f)
                        : new Color(0.20f, 0.25f, 0.35f, 0.96f));
            }

            for (int i = count; i < _pooledMailRows.Count; i++)
            {
                if (_pooledMailRows[i] != null)
                {
                    _pooledMailRows[i].gameObject.SetActive(false);
                }
            }
        }

        private void RefreshLoginCalendar()
        {
            IMailAndLoginService service = MetaServices.MailLogin;
            int daysClaimed = service != null ? service.LoginDaysClaimed : 0;
            bool canClaimToday = service != null && service.CanClaimTodayLogin;

            if (loginStatusText != null)
            {
                loginStatusText.text = string.Format("Check-In Progress: {0}/7 Days", Mathf.Clamp(daysClaimed, 0, 7));
            }

            if (claimTodayLoginButton != null)
            {
                claimTodayLoginButton.interactable = canClaimToday;
            }

            if (claimTodayButtonText != null)
            {
                claimTodayButtonText.text = canClaimToday
                    ? "CLAIM DAY " + Mathf.Clamp(daysClaimed + 1, 1, 7)
                    : (daysClaimed >= 7 ? "ALL 7 DAYS CLAIMED" : "CLAIMED TODAY");
            }

            if (loginDayCards == null)
            {
                return;
            }

            for (int i = 0; i < loginDayCards.Length; i++)
            {
                MetaCardRowUI card = loginDayCards[i];
                if (card == null)
                {
                    continue;
                }

                int dayNumber = i + 1;
                RewardBundle preview = service != null ? service.PreviewLoginDayReward(dayNumber) : null;
                string rewardText = MetaUIHelper.FormatRewardSummary(preview, ", ");
                bool isClaimed = dayNumber <= daysClaimed;
                bool isCurrentClaimable = canClaimToday && dayNumber == (daysClaimed + 1);

                string status = isClaimed ? "CLAIMED" : (isCurrentClaimable ? "CLAIM" : "DAY " + dayNumber);
                Color bg = isClaimed
                    ? new Color(0.18f, 0.32f, 0.24f, 0.95f)
                    : (isCurrentClaimable
                        ? new Color(0.45f, 0.34f, 0.12f, 0.98f)
                        : new Color(0.17f, 0.21f, 0.29f, 0.92f));

                card.Bind(
                    "Day " + dayNumber,
                    rewardText,
                    isClaimed ? "Collected" : (isCurrentClaimable ? "Ready to Claim!" : "Upcoming"),
                    status,
                    isCurrentClaimable,
                    ClaimTodayLogin,
                    -1f,
                    isCurrentClaimable ? "TODAY" : (isClaimed ? "OK" : null),
                    bg);
            }
        }

        private string FormatMailAttachments(MailMessageData mail)
        {
            if (mail == null || mail.attachments == null || mail.attachments.Count == 0)
            {
                return "No attachments";
            }

            RewardBundle temp = new RewardBundle();
            for (int i = 0; i < mail.attachments.Count; i++)
            {
                temp.AddCurrency(mail.attachments[i].currency, mail.attachments[i].amount);
            }
            return "Gift: " + MetaUIHelper.FormatRewardSummary(temp, ", ");
        }

        private MetaCardRowUI GetOrCreateMailRow(int index)
        {
            while (_pooledMailRows.Count <= index)
            {
                MetaCardRowUI instance = Instantiate(mailRowTemplate, mailListContainer);
                _pooledMailRows.Add(instance);
            }

            MetaCardRowUI row = _pooledMailRows[index];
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
            _subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_subscribed)
            {
                return;
            }

            MetaEvents.OnRedDotsUpdated -= HandleRefreshEvent;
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

            if (mailTabButton != null)
            {
                mailTabButton.onClick.AddListener(SelectMailTab);
            }

            if (loginTabButton != null)
            {
                loginTabButton.onClick.AddListener(SelectLoginTab);
            }

            if (claimAllMailButton != null)
            {
                claimAllMailButton.onClick.AddListener(ClaimAllMail);
            }

            if (claimTodayLoginButton != null)
            {
                claimTodayLoginButton.onClick.AddListener(ClaimTodayLogin);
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

            if (mailTabButton != null)
            {
                mailTabButton.onClick.RemoveListener(SelectMailTab);
            }

            if (loginTabButton != null)
            {
                loginTabButton.onClick.RemoveListener(SelectLoginTab);
            }

            if (claimAllMailButton != null)
            {
                claimAllMailButton.onClick.RemoveListener(ClaimAllMail);
            }

            if (claimTodayLoginButton != null)
            {
                claimTodayLoginButton.onClick.RemoveListener(ClaimTodayLogin);
            }

            _listenersWired = false;
        }

        private void SelectMailTab()
        {
            _showingLogin = false;
            Refresh();
        }

        private void SelectLoginTab()
        {
            _showingLogin = true;
            Refresh();
        }
    }
}
