using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using TMPro;
using UnityEngine;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Trials & Events tab view (Bottom Nav index 4).
    /// Features 3 live playable trial modes:
    /// 0) Unlimited DPS Sandbox (0 Energy build tester),
    /// 1) Daily Mega Challenge (rotating daily arena mutators),
    /// 2) Ender's Echo Boss Rush (3-minute Boss DPS Rush).
    /// </summary>
    public sealed class TrialsTabView : MonoBehaviour
    {
        private enum TrialModeKind
        {
            UnlimitedSandbox = 0,
            DailyMegaChallenge = 1,
            EndersEcho = 2
        }

        private static readonly string[] DailyMutatorNames =
        {
            "Hyper Swarm (1.5x Enemy Speed)",
            "Glass Cannon (High ATK, Fragile Foes)",
            "Double Boss Onslaught"
        };

        private readonly struct TrialPreviewSpec
        {
            public readonly TrialModeKind kind;
            public readonly string title;
            public readonly string subtitle;
            public readonly string detail;
            public readonly string badge;
            public readonly string buttonLabel;
            public readonly Color bgColor;
            public readonly Color buttonColor;

            public TrialPreviewSpec(
                TrialModeKind kind,
                string title,
                string subtitle,
                string detail,
                string badge,
                string buttonLabel,
                Color bgColor,
                Color buttonColor)
            {
                this.kind = kind;
                this.title = title;
                this.subtitle = subtitle;
                this.detail = detail;
                this.badge = badge;
                this.buttonLabel = buttonLabel;
                this.bgColor = bgColor;
                this.buttonColor = buttonColor;
            }
        }

        private static readonly TrialPreviewSpec[] PreviewSpecs = new TrialPreviewSpec[]
        {
            new TrialPreviewSpec(
                TrialModeKind.UnlimitedSandbox,
                "Unlimited DPS Sandbox",
                "0 Energy! Endless escalating waves + live DPS meter & +LV/+BOSS/+SURGE build tester.",
                "Free Unlimited Build Tester",
                "LIVE",
                "PLAY FREE",
                new Color(0.20f, 0.34f, 0.44f, 0.96f),
                MetaUIHelper.ColorBtnGreen),
            new TrialPreviewSpec(
                TrialModeKind.DailyMegaChallenge,
                "Daily Mega Challenge",
                "Rotating daily arena mutators, aggressive elites, and bonus Design + Gold payouts.",
                "Daily Rotating Trial (0 Energy)",
                "DAILY",
                "PLAY DAILY",
                new Color(0.32f, 0.22f, 0.16f, 0.96f),
                MetaUIHelper.ColorBtnGold),
            new TrialPreviewSpec(
                TrialModeKind.EndersEcho,
                "Ender's Echo Boss Rush",
                "3-minute high-intensity Boss DPS Rush! Push your build to maximize boss damage.",
                "Boss DPS Trial (0 Energy)",
                "BOSS RUSH",
                "CHALLENGE",
                new Color(0.26f, 0.18f, 0.34f, 0.96f),
                MetaUIHelper.ColorBtnBlue)
        };

        [SerializeField] private TMP_Text headerText;
        [SerializeField] private MetaCardRowUI[] prewiredTrialCards;
        [SerializeField] private Transform trialListContainer;
        [SerializeField] private MetaCardRowUI trialCardTemplate;

        private readonly List<MetaCardRowUI> _pooledCards = new List<MetaCardRowUI>(4);

        private void Awake()
        {
            if (trialCardTemplate != null)
            {
                trialCardTemplate.gameObject.SetActive(false);
            }
        }

        private void OnEnable()
        {
            Refresh();
        }

        public void SetupReferences(
            TMP_Text headerLabel,
            MetaCardRowUI[] prewiredCards = null,
            Transform listContainer = null,
            MetaCardRowUI cardTemplate = null)
        {
            headerText = headerLabel;
            prewiredTrialCards = prewiredCards;
            trialListContainer = listContainer;
            trialCardTemplate = cardTemplate;

            if (trialCardTemplate != null)
            {
                trialCardTemplate.gameObject.SetActive(false);
            }

            if (Application.isPlaying)
            {
                Refresh();
            }
        }

        public void Refresh()
        {
            if (headerText != null)
            {
                int highest = MetaServices.Chapters != null ? MetaServices.Chapters.HighestUnlockedChapter : 1;
                headerText.text = "TRIALS & EVENTS  |  Highest Chapter: " + highest;
            }

            if (prewiredTrialCards != null && prewiredTrialCards.Length > 0)
            {
                int count = Mathf.Min(prewiredTrialCards.Length, PreviewSpecs.Length);
                for (int i = 0; i < count; i++)
                {
                    if (prewiredTrialCards[i] != null)
                    {
                        BindSpec(prewiredTrialCards[i], PreviewSpecs[i]);
                    }
                }
                return;
            }

            if (trialListContainer == null || trialCardTemplate == null)
            {
                return;
            }

            for (int i = 0; i < PreviewSpecs.Length; i++)
            {
                MetaCardRowUI card = GetOrCreateCard(i);
                BindSpec(card, PreviewSpecs[i]);
            }

            for (int i = PreviewSpecs.Length; i < _pooledCards.Count; i++)
            {
                if (_pooledCards[i] != null)
                {
                    _pooledCards[i].gameObject.SetActive(false);
                }
            }
        }

        private void BindSpec(MetaCardRowUI card, TrialPreviewSpec spec)
        {
            MetaGameDatabaseSO db = MetaServices.Database;
            string detail = spec.detail;
            Sprite icon = null;
            System.Action onClick;

            if (spec.kind == TrialModeKind.UnlimitedSandbox)
            {
                icon = db != null ? db.iconUnlimited : null;
                onClick = () => MetaServices.Chapters?.TryStartUnlimitedMode();
            }
            else if (spec.kind == TrialModeKind.DailyMegaChallenge)
            {
                int mutatorId = GetTodayMutatorId();
                string mutatorName = DailyMutatorNames[Mathf.Clamp(mutatorId - 1, 0, DailyMutatorNames.Length - 1)];
                detail = "Today's Mutator: " + mutatorName;
                icon = db != null && db.iconMission != null ? db.iconMission : (db != null ? db.iconCalendar : null);
                onClick = () => MetaServices.Chapters?.TryStartDailyChallenge(mutatorId);
            }
            else
            {
                icon = db != null && db.iconPatrol != null ? db.iconPatrol : (db != null ? db.iconUnlimited : null);
                onClick = () => MetaServices.Chapters?.TryStartEndersEcho();
            }

            card.Bind(
                spec.title,
                spec.subtitle,
                detail,
                spec.buttonLabel,
                true,
                onClick,
                -1f,
                spec.badge,
                spec.bgColor,
                icon,
                spec.buttonColor);
        }

        private static int GetTodayMutatorId()
        {
            long day = MetaServices.TimeEnergy != null ? MetaServices.TimeEnergy.CurrentUtcDay : 0L;
            if (day < 0L)
            {
                day = 0L;
            }
            // Matches ChapterManager.TryStartDailyChallenge: 1 = Turbo, 2 = Glass Cannon, 3 = Double Boss
            return 1 + (int)(day % DailyMutatorNames.Length);
        }

        private MetaCardRowUI GetOrCreateCard(int index)
        {
            while (_pooledCards.Count <= index)
            {
                MetaCardRowUI instance = Instantiate(trialCardTemplate, trialListContainer);
                _pooledCards.Add(instance);
            }

            MetaCardRowUI card = _pooledCards[index];
            card.gameObject.SetActive(true);
            return card;
        }
    }
}
