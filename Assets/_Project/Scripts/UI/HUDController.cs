using System.Collections.Generic;
using SurvivorIO.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.UI
{
    /// <summary>
    /// Drives the main gameplay HUD: XP bar, level badge, wave timer, kill counter,
    /// player HP bar, boss HP bar, wave surge announcement banner, 6+6 loadout trays, and pause button.
    /// Zero GC allocations during gameplay updates.
    /// </summary>
    public sealed class HUDController : MonoBehaviour
    {
        [Header("Top XP & Level")]
        [SerializeField] private Image xpBarFill;
        [SerializeField] private TMP_Text levelText;

        [Header("Timer & Kills")]
        [SerializeField] private TMP_Text timerText;
        [SerializeField] private TMP_Text killCountText;

        [Header("Gameplay Polish (Combo, Gold, Active Buffs)")]
        [SerializeField] private TMP_Text comboText;
        [SerializeField] private TMP_Text runGoldText;
        [SerializeField] private TMP_Text buffStatusText;

        [Header("Player HP")]
        [SerializeField] private Image playerHpFill;
        [SerializeField] private Color hpHighColor = new Color(0.18f, 0.88f, 0.42f, 1f);
        [SerializeField] private Color hpMidColor = new Color(0.96f, 0.72f, 0.18f, 1f);
        [SerializeField] private Color hpLowColor = new Color(0.94f, 0.24f, 0.24f, 1f);

        [Header("Boss HP")]
        [SerializeField] private GameObject bossBarRoot;
        [SerializeField] private TMP_Text bossNameText;
        [SerializeField] private Image bossHpFill;

        [Header("Wave Surge Announcement")]
        [SerializeField] private GameObject announcementRoot;
        [SerializeField] private CanvasGroup announcementCanvasGroup;
        [SerializeField] private TMP_Text announcementText;
        [SerializeField] private float announcementFadeInSeconds = 0.25f;
        [SerializeField] private float announcementHoldSeconds = 2.1f;
        [SerializeField] private float announcementFadeOutSeconds = 0.45f;

        [Header("Loadout Trays (6 Active + 6 Passive)")]
        [SerializeField] private LoadoutSlotUI[] activeWeaponSlots;
        [SerializeField] private LoadoutSlotUI[] passiveSupplySlots;

        [Header("Controls")]
        [SerializeField] private Button pauseButton;
        [SerializeField] private GameSessionController sessionController;

        private readonly char[] _levelBuffer = new char[12];
        private readonly char[] _timerBuffer = new char[5];
        private readonly char[] _killBuffer = new char[12];
        private readonly char[] _comboBuffer = new char[20];
        private readonly char[] _runGoldBuffer = new char[16];
        private readonly char[] _buffBuffer = new char[40];

        private readonly List<OwnedSlotView> _cachedActive = new List<OwnedSlotView>(6);
        private readonly List<OwnedSlotView> _cachedPassive = new List<OwnedSlotView>(6);

        private int _lastLevel = -1;
        private int _lastTimerSecond = -1;
        private int _lastKills = -1;
        private int _lastCombo = -1;
        private int _lastRunGold = -1;
        private bool _lastOverdriveActive;
        private int _lastOverdriveSeconds = -1;
        private int _lastShieldCharges = -1;

        private bool _announcementActive;
        private float _announcementElapsed;
        private int _activeBossCount;

        private void OnEnable()
        {
            GameEvents.OnPlayerXPChanged += HandlePlayerXPChanged;
            GameEvents.OnPlayerHPChanged += HandlePlayerHPChanged;
            GameEvents.OnWaveTimeUpdated += HandleWaveTimeUpdated;
            GameEvents.OnKillCountChanged += HandleKillCountChanged;
            GameEvents.OnBossSpawned += HandleBossSpawned;
            GameEvents.OnBossHPChanged += HandleBossHPChanged;
            GameEvents.OnBossDefeated += HandleBossDefeated;
            GameEvents.OnLoadoutChanged += HandleLoadoutChanged;
            GameEvents.OnWaveAnnouncement += HandleWaveAnnouncement;
            GameEvents.OnComboUpdated += HandleComboUpdated;
            GameEvents.OnRunGoldChanged += HandleRunGoldChanged;
            GameEvents.OnBuffStateChanged += HandleBuffStateChanged;

            if (pauseButton != null)
            {
                pauseButton.onClick.AddListener(HandlePauseClicked);
            }
        }

        private void OnDisable()
        {
            GameEvents.OnPlayerXPChanged -= HandlePlayerXPChanged;
            GameEvents.OnPlayerHPChanged -= HandlePlayerHPChanged;
            GameEvents.OnWaveTimeUpdated -= HandleWaveTimeUpdated;
            GameEvents.OnKillCountChanged -= HandleKillCountChanged;
            GameEvents.OnBossSpawned -= HandleBossSpawned;
            GameEvents.OnBossHPChanged -= HandleBossHPChanged;
            GameEvents.OnBossDefeated -= HandleBossDefeated;
            GameEvents.OnLoadoutChanged -= HandleLoadoutChanged;
            GameEvents.OnWaveAnnouncement -= HandleWaveAnnouncement;
            GameEvents.OnComboUpdated -= HandleComboUpdated;
            GameEvents.OnRunGoldChanged -= HandleRunGoldChanged;
            GameEvents.OnBuffStateChanged -= HandleBuffStateChanged;

            if (pauseButton != null)
            {
                pauseButton.onClick.RemoveListener(HandlePauseClicked);
            }
        }

        private void Start()
        {
            if (bossBarRoot != null && _activeBossCount <= 0)
            {
                bossBarRoot.SetActive(false);
            }

            if (announcementRoot != null)
            {
                announcementRoot.SetActive(false);
            }

            if (announcementCanvasGroup != null)
            {
                announcementCanvasGroup.alpha = 0f;
            }

            if (_lastTimerSecond < 0)
            {
                HandleWaveTimeUpdated(0f, 900f);
            }

            if (_lastKills < 0)
            {
                HandleKillCountChanged(0);
            }

            if (_lastCombo < 0)
            {
                HandleComboUpdated(0);
            }

            if (_lastRunGold < 0)
            {
                int initialGold = GameServices.CombatWorld != null ? GameServices.CombatWorld.RunBonusGold : 0;
                HandleRunGoldChanged(initialGold);
            }

            if (_lastOverdriveSeconds < 0 && _lastShieldCharges < 0)
            {
                HandleBuffStateChanged(false, 0f, 0);
            }

            IPlayerContext player = GameServices.Player;
            if (player != null)
            {
                HandlePlayerHPChanged(player.CurrentHp, player.MaxHp);
                if (_lastLevel < 0)
                {
                    HandlePlayerXPChanged(0, 10, Mathf.Max(1, player.CurrentLevel));
                }
            }
            else
            {
                HandlePlayerHPChanged(1f, 1f);
                if (_lastLevel < 0)
                {
                    HandlePlayerXPChanged(0, 10, 1);
                }
            }

            RefreshLoadout();
        }

        private void Update()
        {
            if (!_announcementActive)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            _announcementElapsed += dt;

            float fadeIn = Mathf.Max(0.01f, announcementFadeInSeconds);
            float hold = Mathf.Max(0f, announcementHoldSeconds);
            float fadeOut = Mathf.Max(0.01f, announcementFadeOutSeconds);
            float totalDuration = fadeIn + hold + fadeOut;

            if (_announcementElapsed >= totalDuration)
            {
                _announcementActive = false;
                if (announcementCanvasGroup != null)
                {
                    announcementCanvasGroup.alpha = 0f;
                }

                if (announcementRoot != null)
                {
                    announcementRoot.SetActive(false);
                }

                return;
            }

            float alpha;
            if (_announcementElapsed < fadeIn)
            {
                alpha = _announcementElapsed / fadeIn;
            }
            else if (_announcementElapsed < fadeIn + hold)
            {
                alpha = 1f;
            }
            else
            {
                float fadeOutElapsed = _announcementElapsed - (fadeIn + hold);
                alpha = 1f - Mathf.Clamp01(fadeOutElapsed / fadeOut);
            }

            if (announcementCanvasGroup != null)
            {
                announcementCanvasGroup.alpha = alpha;
            }
        }

        public void SetupReferences(
            Image xpFill,
            TMP_Text levelLabel,
            TMP_Text timerLabel,
            TMP_Text killsLabel,
            Image hpFill,
            GameObject bossRoot,
            TMP_Text bossNameLabel,
            Image bossFill,
            GameObject announceRoot,
            CanvasGroup announceGroup,
            TMP_Text announceLabel,
            LoadoutSlotUI[] activeSlots,
            LoadoutSlotUI[] passiveSlots,
            Button pauseBtn,
            GameSessionController session)
        {
            if (Application.isPlaying && isActiveAndEnabled && pauseButton != null)
            {
                pauseButton.onClick.RemoveListener(HandlePauseClicked);
            }

            xpBarFill = xpFill;
            levelText = levelLabel;
            timerText = timerLabel;
            killCountText = killsLabel;
            playerHpFill = hpFill;
            bossBarRoot = bossRoot;
            bossNameText = bossNameLabel;
            bossHpFill = bossFill;
            announcementRoot = announceRoot;
            announcementCanvasGroup = announceGroup;
            announcementText = announceLabel;
            activeWeaponSlots = activeSlots;
            passiveSupplySlots = passiveSlots;
            pauseButton = pauseBtn;
            sessionController = session;

            if (Application.isPlaying && isActiveAndEnabled && pauseButton != null)
            {
                pauseButton.onClick.AddListener(HandlePauseClicked);
            }
        }

        public void SetupPolishReferences(TMP_Text comboLabel, TMP_Text goldLabel, TMP_Text buffLabel)
        {
            comboText = comboLabel;
            runGoldText = goldLabel;
            buffStatusText = buffLabel;

            _lastCombo = -1;
            _lastRunGold = -1;
            _lastOverdriveActive = false;
            _lastOverdriveSeconds = -1;
            _lastShieldCharges = -1;

            if (Application.isPlaying)
            {
                HandleComboUpdated(0);
                int initialGold = GameServices.CombatWorld != null ? GameServices.CombatWorld.RunBonusGold : 0;
                HandleRunGoldChanged(initialGold);
                HandleBuffStateChanged(false, 0f, 0);
            }
        }

        public void RefreshLoadout()
        {
            IUpgradeProvider provider = GameServices.UpgradeProvider;
            _cachedActive.Clear();
            _cachedPassive.Clear();

            if (provider != null)
            {
                provider.GetOwnedLoadout(_cachedActive, _cachedPassive);
            }

            ApplySlotTray(activeWeaponSlots, _cachedActive);
            ApplySlotTray(passiveSupplySlots, _cachedPassive);
        }

        private void HandlePlayerXPChanged(int currentXp, int xpToNext, int level)
        {
            if (xpBarFill != null)
            {
                float fill = xpToNext > 0 ? Mathf.Clamp01((float)currentXp / xpToNext) : 0f;
                xpBarFill.fillAmount = fill;
            }

            if (levelText != null && level != _lastLevel)
            {
                _lastLevel = level;
                int len = FastCharFormatter.WritePrefixInt(_levelBuffer, "Lv.", level);
                levelText.SetCharArray(_levelBuffer, 0, len);
            }
        }

        private void HandlePlayerHPChanged(float currentHp, float maxHp)
        {
            if (playerHpFill == null)
            {
                return;
            }

            float ratio = maxHp > 0.0001f ? Mathf.Clamp01(currentHp / maxHp) : 0f;
            playerHpFill.fillAmount = ratio;

            if (ratio > 0.5f)
            {
                playerHpFill.color = Color.Lerp(hpMidColor, hpHighColor, (ratio - 0.5f) * 2f);
            }
            else
            {
                playerHpFill.color = Color.Lerp(hpLowColor, hpMidColor, ratio * 2f);
            }
        }

        private void HandleWaveTimeUpdated(float elapsedSeconds, float totalSeconds)
        {
            if (timerText == null)
            {
                return;
            }

            int wholeSeconds = Mathf.Max(0, Mathf.FloorToInt(elapsedSeconds));
            if (wholeSeconds == _lastTimerSecond)
            {
                return;
            }

            _lastTimerSecond = wholeSeconds;
            int len = FastCharFormatter.WriteTimeMMSS(_timerBuffer, wholeSeconds);
            timerText.SetCharArray(_timerBuffer, 0, len);
        }

        private void HandleKillCountChanged(int totalKills)
        {
            if (killCountText == null || totalKills == _lastKills)
            {
                return;
            }

            _lastKills = totalKills;
            int len = FastCharFormatter.WriteInt(_killBuffer, 0, totalKills);
            killCountText.SetCharArray(_killBuffer, 0, len);
        }

        private void HandleComboUpdated(int comboCount)
        {
            if (comboText == null)
            {
                return;
            }

            if (comboCount < 3)
            {
                _lastCombo = comboCount;
                if (comboText.gameObject.activeSelf)
                {
                    comboText.gameObject.SetActive(false);
                }
                return;
            }

            if (!comboText.gameObject.activeSelf)
            {
                comboText.gameObject.SetActive(true);
            }

            if (comboCount == _lastCombo)
            {
                return;
            }

            _lastCombo = comboCount;
            int len = FastCharFormatter.WritePrefixInt(_comboBuffer, "COMBO x", comboCount);
            comboText.SetCharArray(_comboBuffer, 0, len);
        }

        private void HandleRunGoldChanged(int totalRunGold)
        {
            if (runGoldText == null)
            {
                return;
            }

            int clamped = Mathf.Max(0, totalRunGold);
            if (clamped <= 0)
            {
                _lastRunGold = 0;
                if (runGoldText.gameObject.activeSelf)
                {
                    runGoldText.gameObject.SetActive(false);
                }
                return;
            }

            if (!runGoldText.gameObject.activeSelf)
            {
                runGoldText.gameObject.SetActive(true);
            }

            if (clamped == _lastRunGold)
            {
                return;
            }

            _lastRunGold = clamped;
            int pos = FastCharFormatter.WritePrefixInt(_runGoldBuffer, "+", clamped);
            if (pos < _runGoldBuffer.Length)
            {
                _runGoldBuffer[pos++] = 'g';
            }

            runGoldText.SetCharArray(_runGoldBuffer, 0, pos);
        }

        private void HandleBuffStateChanged(bool overdriveActive, float overdriveRemaining, int shieldCharges)
        {
            if (buffStatusText == null)
            {
                return;
            }

            int clampedShield = Mathf.Max(0, shieldCharges);
            int overdriveSecs = overdriveActive ? Mathf.Max(1, Mathf.CeilToInt(overdriveRemaining)) : 0;
            bool showAny = overdriveActive || clampedShield > 0;

            if (!showAny)
            {
                _lastOverdriveActive = false;
                _lastOverdriveSeconds = 0;
                _lastShieldCharges = 0;
                if (buffStatusText.gameObject.activeSelf)
                {
                    buffStatusText.gameObject.SetActive(false);
                }
                return;
            }

            if (!buffStatusText.gameObject.activeSelf)
            {
                buffStatusText.gameObject.SetActive(true);
            }

            if (_lastOverdriveActive == overdriveActive
                && _lastOverdriveSeconds == overdriveSecs
                && _lastShieldCharges == clampedShield)
            {
                return;
            }

            _lastOverdriveActive = overdriveActive;
            _lastOverdriveSeconds = overdriveSecs;
            _lastShieldCharges = clampedShield;

            int pos = 0;
            if (overdriveActive)
            {
                pos = WriteLiteral(_buffBuffer, pos, "OVERDRIVE ");
                pos = FastCharFormatter.WriteInt(_buffBuffer, pos, overdriveSecs);
                if (pos < _buffBuffer.Length)
                {
                    _buffBuffer[pos++] = 's';
                }
            }

            if (clampedShield > 0)
            {
                if (pos > 0)
                {
                    pos = WriteLiteral(_buffBuffer, pos, "  |  ");
                }

                pos = WriteLiteral(_buffBuffer, pos, "SHIELD x");
                pos = FastCharFormatter.WriteInt(_buffBuffer, pos, clampedShield);
            }

            buffStatusText.SetCharArray(_buffBuffer, 0, pos);
        }

        private static int WriteLiteral(char[] buffer, int startIndex, string literal)
        {
            if (buffer == null || string.IsNullOrEmpty(literal))
            {
                return startIndex;
            }

            int pos = startIndex;
            int count = literal.Length;
            for (int i = 0; i < count && pos < buffer.Length; i++)
            {
                buffer[pos++] = literal[i];
            }

            return pos;
        }

        private void HandleBossSpawned(string bossName, float currentHp, float maxHp)
        {
            _activeBossCount++;

            if (bossBarRoot != null)
            {
                bossBarRoot.SetActive(true);
            }

            if (bossNameText != null)
            {
                bossNameText.text = string.IsNullOrEmpty(bossName) ? "BOSS" : bossName;
            }

            HandleBossHPChanged(currentHp, maxHp);
        }

        private void HandleBossHPChanged(float currentHp, float maxHp)
        {
            if (bossHpFill == null)
            {
                return;
            }

            float ratio = maxHp > 0.0001f ? Mathf.Clamp01(currentHp / maxHp) : 0f;
            bossHpFill.fillAmount = ratio;
        }

        private void HandleBossDefeated(string bossName)
        {
            if (_activeBossCount > 0)
            {
                _activeBossCount--;
            }

            if (_activeBossCount <= 0 && bossBarRoot != null)
            {
                bossBarRoot.SetActive(false);
            }
        }

        private void HandleLoadoutChanged()
        {
            RefreshLoadout();
        }

        private void HandleWaveAnnouncement(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            if (announcementText != null)
            {
                announcementText.text = message;
            }

            if (announcementRoot != null)
            {
                announcementRoot.SetActive(true);
            }

            if (announcementCanvasGroup != null)
            {
                announcementCanvasGroup.alpha = 0f;
            }

            _announcementElapsed = 0f;
            _announcementActive = true;
        }

        private void HandlePauseClicked()
        {
            if (sessionController == null)
            {
                sessionController = FindFirstObjectByType<GameSessionController>();
            }

            if (sessionController != null)
            {
                sessionController.TogglePause();
            }
        }

        private static void ApplySlotTray(LoadoutSlotUI[] slots, List<OwnedSlotView> views)
        {
            if (slots == null)
            {
                return;
            }

            int viewCount = views.Count;
            for (int i = 0; i < slots.Length; i++)
            {
                LoadoutSlotUI slot = slots[i];
                if (slot == null)
                {
                    continue;
                }

                if (i < viewCount)
                {
                    OwnedSlotView view = views[i];
                    slot.SetSlot(in view);
                }
                else
                {
                    slot.SetEmpty();
                }
            }
        }
    }
}
