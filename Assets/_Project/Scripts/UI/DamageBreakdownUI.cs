using SurvivorIO.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.UI
{
    /// <summary>
    /// Compact horizontal bar-chart showing the top 6 damage sources (Weapons, Pet, Hero Innate)
    /// with Name, Total DMG, % share, and proportional fill bars.
    /// Embeddable in both PauseOverlay and EndScreen. Zero GC allocations during updates/refreshes.
    /// </summary>
    public sealed class DamageBreakdownUI : MonoBehaviour
    {
        public const int MaxDisplayRows = 6;
        private const float LiveRefreshInterval = 0.4f;

        [Header("Container & Labels")]
        [SerializeField] private GameObject contentRoot;
        [SerializeField] private TMP_Text headerText;
        [SerializeField] private TMP_Text emptyStateText;

        [Header("Row Bindings (Up to 6)")]
        [SerializeField] private GameObject[] rowRoots;
        [SerializeField] private TMP_Text[] nameLabels;
        [SerializeField] private TMP_Text[] damageLabels;
        [SerializeField] private TMP_Text[] percentLabels;
        [SerializeField] private Image[] barFills;

        [Header("Rank Bar Palette")]
        [SerializeField] private Color[] rankColors = new Color[]
        {
            new Color(1.00f, 0.78f, 0.22f, 1f), // #1 Gold
            new Color(0.28f, 0.84f, 0.98f, 1f), // #2 Cyan
            new Color(0.98f, 0.50f, 0.24f, 1f), // #3 Orange
            new Color(0.68f, 0.44f, 0.98f, 1f), // #4 Violet
            new Color(0.26f, 0.88f, 0.52f, 1f), // #5 Emerald
            new Color(0.96f, 0.36f, 0.56f, 1f)  // #6 Rose
        };

        private readonly DamageSourceEntry[] _snapshot = new DamageSourceEntry[DamageSourceTracker.MaxTrackedSources];
        private readonly char[] _headerBuf = new char[44];
        private readonly char[] _damageBuf = new char[32];
        private readonly char[] _percentBuf = new char[8];

        private bool _dirty = true;
        private float _liveRefreshTimer;

        private void OnEnable()
        {
            GameEvents.OnDamageSourceDealt += HandleDamageSourceDealt;
            _dirty = true;
            _liveRefreshTimer = 0f;
            Refresh();
        }

        private void OnDisable()
        {
            GameEvents.OnDamageSourceDealt -= HandleDamageSourceDealt;
        }

        private void Update()
        {
            if (!_dirty)
            {
                return;
            }

            _liveRefreshTimer += Time.unscaledDeltaTime;
            if (_liveRefreshTimer >= LiveRefreshInterval)
            {
                _liveRefreshTimer = 0f;
                Refresh();
            }
        }

        public void SetupReferences(
            GameObject root,
            TMP_Text headerLabel,
            TMP_Text emptyLabel,
            GameObject[] rows,
            TMP_Text[] names,
            TMP_Text[] damages,
            TMP_Text[] percents,
            Image[] fills)
        {
            contentRoot = root;
            headerText = headerLabel;
            emptyStateText = emptyLabel;
            rowRoots = rows;
            nameLabels = names;
            damageLabels = damages;
            percentLabels = percents;
            barFills = fills;

            if (Application.isPlaying && isActiveAndEnabled)
            {
                Refresh();
            }
        }

        public void Refresh()
        {
            _dirty = false;

            int count = DamageSourceTracker.GetSortedSnapshot(_snapshot);
            float totalDamage = DamageSourceTracker.TotalTrackedDamage;

            if (headerText != null)
            {
                int hPos = 0;
                if (totalDamage > 0f)
                {
                    hPos = WriteLiteral(_headerBuf, hPos, "DAMAGE BREAKDOWN  (");
                    hPos = WriteCompactValue(_headerBuf, hPos, totalDamage);
                    if (hPos < _headerBuf.Length)
                    {
                        _headerBuf[hPos++] = ')';
                    }
                }
                else
                {
                    hPos = WriteLiteral(_headerBuf, hPos, "DAMAGE BREAKDOWN");
                }
                headerText.SetCharArray(_headerBuf, 0, hPos);
            }

            bool hasData = count > 0 && totalDamage > 0.0001f;
            if (emptyStateText != null)
            {
                emptyStateText.gameObject.SetActive(!hasData);
                if (!hasData)
                {
                    emptyStateText.text = "No combat damage recorded yet.";
                }
            }

            int rowCapacity = DetermineRowCapacity();
            if (rowCapacity <= 0)
            {
                return;
            }

            float topDamage = hasData ? Mathf.Max(0.0001f, _snapshot[0].TotalDamage) : 1f;
            bool hasSeparatePercentLabels = percentLabels != null && percentLabels.Length > 0;

            for (int i = 0; i < rowCapacity; i++)
            {
                bool active = hasData && i < count;
                if (rowRoots != null && i < rowRoots.Length && rowRoots[i] != null)
                {
                    rowRoots[i].SetActive(active);
                }

                if (!active)
                {
                    continue;
                }

                DamageSourceEntry entry = _snapshot[i];
                float shareRatio = Mathf.Clamp01(entry.TotalDamage / totalDamage);
                int sharePercent = Mathf.Clamp(Mathf.RoundToInt(shareRatio * 100f), 0, 100);
                float barRatio = Mathf.Clamp01(entry.TotalDamage / topDamage);

                if (nameLabels != null && i < nameLabels.Length && nameLabels[i] != null)
                {
                    nameLabels[i].text = entry.SourceName ?? "Other";
                }

                if (hasSeparatePercentLabels)
                {
                    if (damageLabels != null && i < damageLabels.Length && damageLabels[i] != null)
                    {
                        int dPos = WriteCompactValue(_damageBuf, 0, entry.TotalDamage);
                        damageLabels[i].SetCharArray(_damageBuf, 0, dPos);
                    }

                    if (i < percentLabels.Length && percentLabels[i] != null)
                    {
                        int pPos = FastCharFormatter.WriteInt(_percentBuf, 0, sharePercent);
                        if (pPos < _percentBuf.Length)
                        {
                            _percentBuf[pPos++] = '%';
                        }
                        percentLabels[i].SetCharArray(_percentBuf, 0, pPos);
                    }
                }
                else if (damageLabels != null && i < damageLabels.Length && damageLabels[i] != null)
                {
                    int dPos = WriteCompactValue(_damageBuf, 0, entry.TotalDamage);
                    dPos = WriteLiteral(_damageBuf, dPos, " (");
                    dPos = FastCharFormatter.WriteInt(_damageBuf, dPos, sharePercent);
                    dPos = WriteLiteral(_damageBuf, dPos, "%)");
                    damageLabels[i].SetCharArray(_damageBuf, 0, dPos);
                }

                if (barFills != null && i < barFills.Length && barFills[i] != null)
                {
                    Image bar = barFills[i];
                    if (bar.type == Image.Type.Filled)
                    {
                        bar.fillAmount = barRatio;
                    }
                    else
                    {
                        RectTransform rt = bar.rectTransform;
                        Vector2 aMax = rt.anchorMax;
                        aMax.x = Mathf.Max(0.02f, barRatio);
                        rt.anchorMax = aMax;
                    }

                    if (rankColors != null && rankColors.Length > 0)
                    {
                        bar.color = rankColors[i % rankColors.Length];
                    }
                }
            }
        }

        private void HandleDamageSourceDealt(string sourceName, float damage, bool isCrit)
        {
            _dirty = true;
        }

        private int DetermineRowCapacity()
        {
            int cap = MaxDisplayRows;
            if (rowRoots != null && rowRoots.Length > 0)
            {
                cap = Mathf.Min(cap, rowRoots.Length);
            }
            else if (nameLabels != null && nameLabels.Length > 0)
            {
                cap = Mathf.Min(cap, nameLabels.Length);
            }
            else
            {
                cap = 0;
            }
            return cap;
        }

        private static int WriteCompactValue(char[] buffer, int startIndex, float val)
        {
            if (buffer == null || startIndex >= buffer.Length)
            {
                return startIndex;
            }

            if (val < 0f)
            {
                val = 0f;
            }

            if (val >= 1000000000f)
            {
                int tenths = Mathf.RoundToInt((val / 1000000000f) * 10f);
                return WriteTenths(buffer, startIndex, tenths, 'B');
            }

            if (val >= 1000000f)
            {
                int tenths = Mathf.RoundToInt((val / 1000000f) * 10f);
                return WriteTenths(buffer, startIndex, tenths, 'M');
            }

            if (val >= 1000f)
            {
                int tenths = Mathf.RoundToInt((val / 1000f) * 10f);
                return WriteTenths(buffer, startIndex, tenths, 'K');
            }

            return FastCharFormatter.WriteInt(buffer, startIndex, Mathf.RoundToInt(val));
        }

        private static int WriteTenths(char[] buffer, int pos, int tenths, char suffix)
        {
            int whole = tenths / 10;
            int frac = tenths - whole * 10;
            pos = FastCharFormatter.WriteInt(buffer, pos, whole);
            if (pos < buffer.Length) buffer[pos++] = '.';
            if (pos < buffer.Length) buffer[pos++] = (char)('0' + frac);
            if (pos < buffer.Length) buffer[pos++] = suffix;
            return pos;
        }

        private static int WriteLiteral(char[] buffer, int startIndex, string literal)
        {
            if (buffer == null || string.IsNullOrEmpty(literal))
            {
                return startIndex;
            }

            int pos = startIndex;
            int len = literal.Length;
            for (int i = 0; i < len && pos < buffer.Length; i++)
            {
                buffer[pos++] = literal[i];
            }
            return pos;
        }
    }
}
