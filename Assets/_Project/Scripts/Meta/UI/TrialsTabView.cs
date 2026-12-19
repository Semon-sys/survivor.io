using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using TMPro;
using UnityEngine;

namespace SurvivorIO.Meta.UI
{
    /// <summary>
    /// Trials & Events tab view (Bottom Nav index 4).
    /// Showcases Main Challenges, Daily Mega Challenge, and Seasonal Events preview cards.
    /// Zero dead clicks — tapping any card displays an informative roadmap/unlock toast.
    /// </summary>
    public sealed class TrialsTabView : MonoBehaviour
    {
        private readonly struct TrialPreviewSpec
        {
            public readonly string title;
            public readonly string subtitle;
            public readonly string detail;
            public readonly string badge;
            public readonly string toastMessage;
            public readonly Color bgColor;

            public TrialPreviewSpec(string title, string subtitle, string detail, string badge, string toastMessage, Color bgColor)
            {
                this.title = title;
                this.subtitle = subtitle;
                this.detail = detail;
                this.badge = badge;
                this.toastMessage = toastMessage;
                this.bgColor = bgColor;
            }
        }

        private static readonly TrialPreviewSpec[] PreviewSpecs = new TrialPreviewSpec[]
        {
            new TrialPreviewSpec(
                "Unlimited DPS Sandbox",
                "0 Energy! Endless escalating Orcs, Elves, Flies, Goblins & Poison Flowers + live DPS meter & +LV/+BOSS/+SURGE build tester.",
                "Free Unlimited Build Tester",
                "LIVE",
                "Launching Unlimited DPS Sandbox...",
                new Color(0.20f, 0.34f, 0.44f, 0.96f)),
            new TrialPreviewSpec(
                "Daily Mega Challenge",
                "Rotating arena modifiers, elite boss rush, and bonus Design crates.",
                "Daily rotating survival trial",
                "EVENT",
                "Daily Mega Challenge rotates every 24h — coming soon to Trials!",
                new Color(0.32f, 0.22f, 0.16f, 0.96f)),
            new TrialPreviewSpec(
                "Seasonal Events",
                "Limited-time supply drops, milestone bingo, and S-Grade rate-up banners.",
                "Next Season: Neon Outbreak",
                "SOON",
                "Seasonal Event 'Neon Outbreak' is scheduled for launch soon!",
                new Color(0.16f, 0.28f, 0.32f, 0.96f))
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
            bool isUnlimitedCard = spec.badge == "LIVE";
            string message = spec.toastMessage;
            card.Bind(
                spec.title,
                spec.subtitle,
                spec.detail,
                isUnlimitedCard ? "PLAY FREE" : "PREVIEW",
                true,
                isUnlimitedCard
                    ? (System.Action)(() => MetaServices.Chapters?.TryStartUnlimitedMode())
                    : (System.Action)(() => MetaEvents.RaiseToastRequested(message)),
                -1f,
                spec.badge,
                spec.bgColor);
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
