using System;
using System.Collections.Generic;
using System.Reflection;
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
        private static readonly FieldInfo SimulatedIapEventField =
            typeof(MetaEvents).GetField("OnSimulatedIapRequested", BindingFlags.Static | BindingFlags.NonPublic);

        private bool isPurchasing;

        private void Awake()
        {
            if (MetaServices.IAP == null)
            {
                MetaServices.IAP = this;
            }
        }

        /// <summary>
        /// Deterministic entry point called by AppBootstrap.
        /// </summary>
        public void Initialize()
        {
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
            if (save == null || !save.IsLoaded)
            {
                return true;
            }

            List<string> purchased = save.Data.shop.purchasedFirstTimeIapIds;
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

                string receiptToken = Guid.NewGuid().ToString("N").Substring(0, 12).ToUpperInvariant();
                Debug.Log($"[MockIAP] Receipt verified: product={productId}, item=\"{safeName}\", price={safePrice}, receipt=MOCK-{receiptToken}");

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

            if (HasSimulatedIapListener())
            {
                MetaEvents.RaiseSimulatedIapRequested(
                    productId,
                    safeName,
                    safePrice,
                    wrappedOnConfirm,
                    wrappedOnCancel);
            }
            else
            {
                Debug.Log($"[MockIAP] No UI confirmation listener attached for '{productId}'; confirming mock purchase immediately.");
                wrappedOnConfirm();
            }
        }

        private static bool HasSimulatedIapListener()
        {
            if (SimulatedIapEventField == null)
            {
                return false;
            }

            Delegate handler = SimulatedIapEventField.GetValue(null) as Delegate;
            return handler != null && handler.GetInvocationList().Length > 0;
        }

        private static void RecordFirstTimePurchase(string productId)
        {
            ISaveService save = MetaServices.Save;
            if (save == null || !save.IsLoaded || string.IsNullOrEmpty(productId))
            {
                return;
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
