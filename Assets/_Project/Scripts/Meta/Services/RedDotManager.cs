using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Services
{
    /// <summary>
    /// Centralized Red-Dot notification registry across all meta systems.
    /// Aggregates Battle = Battle || Patrol || Missions || Mail || Login.
    /// </summary>
    public class RedDotManager : MonoBehaviour, IRedDotRegistry
    {
        private readonly List<IRedDotProvider> providers = new List<IRedDotProvider>(12);

        public IReadOnlyList<IRedDotProvider> RegisteredProviders => providers;

        private void Awake()
        {
            if (MetaServices.RedDots == null)
            {
                MetaServices.RedDots = this;
            }
        }

        /// <summary>
        /// Deterministic entry point called by AppBootstrap before red-dot providers register.
        /// </summary>
        public void Initialize()
        {
            MetaServices.RedDots = this;
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(MetaServices.RedDots, this))
            {
                MetaServices.RedDots = null;
            }
        }

        public void Register(IRedDotProvider provider)
        {
            if (provider == null)
            {
                return;
            }

            if (!providers.Contains(provider))
            {
                providers.Add(provider);
            }
        }

        public void Unregister(IRedDotProvider provider)
        {
            if (provider == null)
            {
                return;
            }

            providers.Remove(provider);
        }

        public bool HasRedDot(RedDotCategory category)
        {
            PruneDestroyedProviders();

            if (category == RedDotCategory.Battle)
            {
                return HasDirectRedDot(RedDotCategory.Battle)
                    || HasDirectRedDot(RedDotCategory.Patrol)
                    || HasDirectRedDot(RedDotCategory.Missions)
                    || HasDirectRedDot(RedDotCategory.Mail)
                    || HasDirectRedDot(RedDotCategory.Login);
            }

            return HasDirectRedDot(category);
        }

        public void RefreshAll()
        {
            MetaEvents.RaiseRedDotsUpdated();
        }

        private bool HasDirectRedDot(RedDotCategory category)
        {
            bool hasExplicitProvider = false;
            for (int i = 0; i < providers.Count; i++)
            {
                IRedDotProvider provider = providers[i];
                if (provider.Category != category)
                {
                    continue;
                }

                hasExplicitProvider = true;
                if (provider.HasRedDot())
                {
                    return true;
                }
            }

            // Defensive fallback: if MailAndLoginSystem registers only Mail as its IRedDotProvider,
            // Login red dot still evaluates accurately via MetaServices.MailLogin.CanClaimTodayLogin.
            if (category == RedDotCategory.Login && !hasExplicitProvider)
            {
                IMailAndLoginService mailLogin = MetaServices.MailLogin;
                if (mailLogin != null && mailLogin.CanClaimTodayLogin)
                {
                    return true;
                }
            }

            // Defensive fallback: if ChapterManager has not yet registered as a Battle provider,
            // still evaluate unclaimed chapter milestone chests cleanly.
            if (category == RedDotCategory.Battle && !hasExplicitProvider)
            {
                IChapterService chapters = MetaServices.Chapters;
                if (chapters != null && chapters.HasRedDot())
                {
                    return true;
                }
            }

            return false;
        }

        private void PruneDestroyedProviders()
        {
            for (int i = providers.Count - 1; i >= 0; i--)
            {
                IRedDotProvider provider = providers[i];
                if (provider == null || (provider is UnityEngine.Object unityObj && unityObj == null))
                {
                    providers.RemoveAt(i);
                }
            }
        }
    }
}
