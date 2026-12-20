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
        [SerializeField] private Sprite tabActiveSprite;
        [SerializeField] private Sprite tabInactiveSprite;
        [SerializeField] private GameObject mailSectionRoot;
        [SerializeField] private GameObject loginSectionRoot;
        [SerializeField] private Color activeTabColor = new Color(0.32f, 0.35f, 0.41f, 0.98f);
        [SerializeField] private Color inactiveTabColor = new Color(0.11f, 0.12f, 0.15f, 0.92f);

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
            CaptureInitialTabSprites();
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
            CaptureInitialTabSprites();

            if (mailRowTemplate != null)
            {
                mailRowTemplate.gameObject.SetActive(false);
            }

            if (Application.isPlaying)
            {
                WireListeners();
            }
        }

        public void SetupTabSprites(Sprite activeSprite, Sprite inactiveSprite)
        {
            tabActiveSprite = activeSprite;
            tabInactiveSprite = inactiveSprite;
            if (Application.isPlaying)
            {
                ApplyTabHighlight();
            }
        }

        public void OpenModal()
        {
            GameObject target = modalRoot != null ? modalRoot : gameObject;
            target.SetActive(true);
            transform.SetAsLastSibling();
            if (target != gameObject)
            {
                target.transform.SetAsLastSibling();
            }
            if (target.TryGetComponent(out CanvasGroup cg))
            {
                cg.interactable = true;
                cg.blocksRaycasts = true;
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
            MetaUIHelper.PlayUiClick();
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

            ApplyTabHighlight();

            RefreshMailInbox();
            RefreshLoginCalendar();
        }

        private void ApplyTabHighlight()
        {
            bool hasBothSprites = tabActiveSprite != null && tabInactiveSprite != null;
            if (mailTabBg != null)
            {
                if (hasBothSprites)
                {
                    mailTabBg.sprite = !_showingLogin ? tabActiveSprite : tabInactiveSprite;
                    mailTabBg.color = !_showingLogin ? MetaUIHelper.ColorTabSpriteActive : MetaUIHelper.ColorTabSpriteInactive;
                }
                else
                {
                    mailTabBg.color = !_showingLogin ? activeTabColor : inactiveTabColor;
                }
            }

            if (loginTabBg != null)
            {
                if (hasBothSprites)
                {
                    loginTabBg.sprite = _showingLogin ? tabActiveSprite : tabInactiveSprite;
                    loginTabBg.color = _showingLogin ? MetaUIHelper.ColorTabSpriteActive : MetaUIHelper.ColorTabSpriteInactive;
                }
                else
                {
                    loginTabBg.color = _showingLogin ? activeTabColor : inactiveTabColor;
                }
            }
        }

        private void CaptureInitialTabSprites()
        {
            if (tabActiveSprite == null && mailTabBg != null)
            {
                tabActiveSprite = mailTabBg.sprite;
            }

            if (tabInactiveSprite == null && loginTabBg != null && loginTabBg.sprite != tabActiveSprite)
            {
                tabInactiveSprite = loginTabBg.sprite;
            }
        }

        public void ClaimMail(string mailId)
        {
            IMailAndLoginService service = MetaServices.MailLogin;
            if (service == null || string.IsNullOrEmpty(mailId))
            {
                return;
            }

            // P1-18: MailAndLoginSystem.TryClaimMail emits RewardPopup via GrantRewardBundle(rewards, true)
            if (service.TryClaimMail(mailId, out _))
            {
                MetaUIHelper.PlayClaimSfx();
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

            // P1-18: MailAndLoginSystem.ClaimAllMail emits RewardPopup via GrantRewardBundle(combined, true)
            RewardBundle rewards = service.ClaimAllMail();
            if (rewards == null || rewards.IsEmpty)
            {
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("No unclaimed mail gifts remaining.");
                return;
            }

            MetaUIHelper.PlayClaimSfx();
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
                MetaUIHelper.PlayUiClick();
                MetaEvents.RaiseToastRequested("Today's check-in reward has already been claimed!");
                return;
            }

            // P1-18: MailAndLoginSystem.TryClaimDailyLogin emits RewardPopup via GrantRewardBundle(rewards, true)
            if (service.TryClaimDailyLogin(out _))
            {
                MetaUIHelper.PlayClaimSfx();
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

            bool hasUnclaimedMail = service != null && service.UnclaimedMailCount > 0;
            if (claimAllMailButton != null)
            {
                claimAllMailButton.interactable = hasUnclaimedMail;
                MetaUIHelper.ApplyButtonColor(claimAllMailButton, hasUnclaimedMail ? MetaUIHelper.ColorBtnGreen : MetaUIHelper.ColorBtnDisabled);
            }

            if (mailListContainer == null || mailRowTemplate == null)
            {
                return;
            }

            MetaGameDatabaseSO db = MetaServices.Database;
            for (int i = 0; i < count; i++)
            {
                MailMessageData mail = inbox[i];
                MetaCardRowUI row = GetOrCreateMailRow(i);
                string attachmentSummary = FormatMailAttachments(mail);
                string capturedId = mail.mailId;
                bool hasAttachments = mail.attachments != null && mail.attachments.Count > 0;
                // P2-6: Allow attachment-less mails to be marked read/claimed so Mail red dot never gets stuck
                bool canAct = !mail.isClaimed;

                string btnLabel = mail.isClaimed
                    ? (hasAttachments ? "CLAIMED" : "READ")
                    : (hasAttachments ? "CLAIM" : "MARK READ");
                Color btnColor = !canAct
                    ? MetaUIHelper.ColorBtnDisabled
                    : (hasAttachments ? MetaUIHelper.ColorBtnGreen : MetaUIHelper.ColorBtnBlue);

                Sprite mailIcon = hasAttachments
                    ? MetaUIHelper.GetCurrencyIcon(mail.attachments[0].currency)
                    : (db != null ? db.iconMail : null);
                if (mailIcon == null && db != null)
                {
                    mailIcon = db.iconMail;
                }

                row.Bind(
                    mail.title,
                    mail.body,
                    attachmentSummary,
                    btnLabel,
                    canAct,
                    () => ClaimMail(capturedId),
                    -1f,
                    mail.isClaimed ? "READ" : "NEW",
                    mail.isClaimed
                        ? MetaUIHelper.ColorCardGlassDim
                        : MetaUIHelper.ColorCardGlassActive,
                    mailIcon,
                    btnColor);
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
                MetaUIHelper.ApplyButtonColor(claimTodayLoginButton, canClaimToday ? MetaUIHelper.ColorBtnGreen : MetaUIHelper.ColorBtnDisabled);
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

            MetaGameDatabaseSO db = MetaServices.Database;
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
                    ? MetaUIHelper.ColorCardGlassDim
                    : (isCurrentClaimable
                        ? MetaUIHelper.ColorCardGlassHighlight
                        : MetaUIHelper.ColorCardGlass);
                Color btnColor = isCurrentClaimable ? MetaUIHelper.ColorBtnGreen : MetaUIHelper.ColorBtnDisabled;

                Sprite dayIcon = null;
                if (preview != null && preview.equipmentDrops != null && preview.equipmentDrops.Count > 0 && db != null)
                {
                    EquipmentItemSO eqDef = db.FindEquipment(preview.equipmentDrops[0].itemId);
                    dayIcon = eqDef != null ? eqDef.icon : null;
                }
                if (dayIcon == null && preview != null && preview.currencies != null && preview.currencies.Count > 0)
                {
                    dayIcon = MetaUIHelper.GetCurrencyIcon(preview.currencies[0].currency);
                }
                if (dayIcon == null && db != null)
                {
                    dayIcon = db.iconCalendar;
                }

                card.Bind(
                    "Day " + dayNumber,
                    rewardText,
                    isClaimed ? "Collected" : (isCurrentClaimable ? "Ready to Claim!" : "Upcoming"),
                    status,
                    isCurrentClaimable,
                    ClaimTodayLogin,
                    -1f,
                    isCurrentClaimable ? "TODAY" : (isClaimed ? "OK" : null),
                    bg,
                    dayIcon,
                    btnColor);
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
            if (_showingLogin)
            {
                MetaUIHelper.PlayTabSwitchSfx();
            }
            _showingLogin = false;
            Refresh();
        }

        private void SelectLoginTab()
        {
            if (!_showingLogin)
            {
                MetaUIHelper.PlayTabSwitchSfx();
            }
            _showingLogin = true;
            Refresh();
        }
    }
}
