using System;
using System.Collections.Generic;
using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Services
{
    /// <summary>
    /// SDK-ready mock implementation of IIAPService (swappable for Unity IAP).
    /// Tracks First-Time 2x Gem Bonus flags in SaveData.shop.purchasedFirstTimeIapIds,
    /// triggers the UI Store Confirmation popup via MetaEvents.RaiseSimulatedIapRequested,
    /// and auto-confirms cleanly when no UI listener is attached (e.g. headless tests).
    /// </summary>
    public class MockIAPService : MonoBehaviour, IIAPService
    {
        private bool isPurchasing;

        private void Awake()
        {
            if (MetaServices.IAP is MonoBehaviour existing && existing != null && !ReferenceEquals(existing, this))
            {
                return;
            }

            MetaServices.IAP = this;
        }

        /// <summary>
        /// Deterministic entry point called by AppBootstrap.
        /// </summary>
        public void Initialize()
        {
            if (MetaServices.IAP is MonoBehaviour existing && existing != null && !ReferenceEquals(existing, this))
            {
                return;
            }

            MetaServices.IAP = this;
            isPurchasing = false;
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(MetaServices.IAP, this))
            {
                MetaServices.IAP = null;
            }
        }

        public bool HasFirstTimeBonus(string productId)
        {
            if (string.IsNullOrEmpty(productId))
            {
                return false;
            }

            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded || save.Data == null || save.Data.shop == null)
            {
                return true;
            }

            List<string> purchased = save.Data.shop.purchasedFirstTimeIapIds;
            if (purchased == null)
            {
                return true;
            }

            for (int i = 0; i < purchased.Count; i++)
            {
                if (string.Equals(purchased[i], productId, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Initiates a simulated IAP flow. Callers checking HasFirstTimeBonus(productId) should read it
        /// prior to invoking PurchaseProduct: upon confirmation, the mock receipt is logged, the productId
        /// is recorded in purchasedFirstTimeIapIds, save is flushed, and then onSuccess is invoked so UI
        /// listeners refreshing inside onSuccess immediately see the updated first-time bonus state.
        /// </summary>
        public void PurchaseProduct(
            string productId,
            string displayName,
            string priceLabel,
            Action onSuccess,
            Action<string> onCancelOrFail = null)
        {
            if (string.IsNullOrEmpty(productId))
            {
                onCancelOrFail?.Invoke("Invalid product ID.");
                return;
            }

            if (isPurchasing && (!MetaEvents.HasSimulatedIapListeners || (SurvivorIO.Meta.UI.MetaNavigationController.ActiveInstance != null && !SurvivorIO.Meta.UI.MetaNavigationController.ActiveInstance.IsIapPopupOpen)))
            {
                isPurchasing = false;
            }

            if (isPurchasing)
            {
                onCancelOrFail?.Invoke("Another purchase is currently in progress.");
                return;
            }

            string safeName = string.IsNullOrEmpty(displayName) ? productId : displayName;
            string safePrice = string.IsNullOrEmpty(priceLabel) ? "$0.00" : priceLabel;

            isPurchasing = true;
            bool resolved = false;

            Action wrappedOnConfirm = () =>
            {
                if (resolved)
                {
                    return;
                }

                resolved = true;
                isPurchasing = false;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
                string receiptToken = Guid.NewGuid().ToString("N").Substring(0, 12).ToUpperInvariant();
                Debug.Log($"[MockIAP] Receipt verified: product={productId}, item=\"{safeName}\", price={safePrice}, receipt=MOCK-{receiptToken}");
#endif

                RecordFirstTimePurchase(productId);
                MetaServices.Save?.MarkDirty(true);

                onSuccess?.Invoke();
            };

            Action<string> wrappedOnCancel = reason =>
            {
                if (resolved)
                {
                    return;
                }

                resolved = true;
                isPurchasing = false;
                onCancelOrFail?.Invoke(string.IsNullOrEmpty(reason) ? "Purchase cancelled." : reason);
            };

            if (MetaEvents.HasSimulatedIapListeners)
            {
                try
                {
                    MetaEvents.RaiseSimulatedIapRequested(
                        productId,
                        safeName,
                        safePrice,
                        wrappedOnConfirm,
                        wrappedOnCancel);
                }
                catch (Exception ex)
                {
                    isPurchasing = false;
                    resolved = true;
                    Debug.LogException(ex);
                    onCancelOrFail?.Invoke("Failed to open purchase confirmation.");
                }
            }
            else
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.Log($"[MockIAP] No UI confirmation listener attached for '{productId}'; confirming mock purchase immediately.");
#endif
                wrappedOnConfirm();
            }
        }

        private static void RecordFirstTimePurchase(string productId)
        {
            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded || save.Data == null || string.IsNullOrEmpty(productId))
            {
                return;
            }

            if (save.Data.shop == null)
            {
                save.Data.shop = new ShopPitySave();
            }

            if (save.Data.shop.purchasedFirstTimeIapIds == null)
            {
                save.Data.shop.purchasedFirstTimeIapIds = new List<string>();
            }

            List<string> purchased = save.Data.shop.purchasedFirstTimeIapIds;
            for (int i = 0; i < purchased.Count; i++)
            {
                if (string.Equals(purchased[i], productId, StringComparison.Ordinal))
                {
                    return;
                }
            }

            purchased.Add(productId);
        }
    }
}
