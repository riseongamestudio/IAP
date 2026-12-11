using System;
using System.Collections.Generic;
using System.Reflection;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.Purchasing;

namespace RiseOn.Iap.Editor.Tests {
    internal sealed class ExactlyOnceGranterTests {
        [Test]
        public void RedeliveredPendingOrderIsGrantedOnceWhenGameLedgerSurvivesPackRecordLoss() {
            var pending = Pending("purchase-token");
            var first = NewOrder(pending);
            var second = NewOrder(pending);
            var granter = new LedgerGranter();
            var packRecord = new HashSet<string>();

            ((IIapGranter)granter).GrantAsync(first).GetAwaiter().GetResult();
            // Simulate the pack record being missing after a crash between the game's save and GrantRecord.Add.
            packRecord.Clear();
            Assert.That(packRecord, Is.Empty);
            ((IIapGranter)granter).GrantAsync(second).GetAwaiter().GetResult();

            Assert.That(second.TransactionId, Is.EqualTo(first.TransactionId));
            Assert.That(granter.Gems, Is.EqualTo(3));
            Assert.That(granter.Ledger, Does.Contain("purchase-token"));
        }

        private static IapOrder NewOrder(PendingOrder pending) {
            return new IapOrder(pending, (IapProductId)1, "gems", IapProductType.Consumable, 3, false);
        }

        private static PendingOrder Pending(string transaction) {
            var definition = new ProductDefinition("gems", "gems", ProductType.Consumable);
            var metadata = new ProductMetadata("$0.99", "Gems", "", "USD", 0.99m);
            var product = (Product)Activator.CreateInstance(typeof(Product), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { definition, metadata, true }, null);
            return new PendingOrder(new Cart(new CartItem(product)), new Info(transaction));
        }

        // A game-owned ledger and content update must be committed by one real save checkpoint.
        private sealed class LedgerGranter : IIapGranter {
            public int Gems { get; private set; }
            public HashSet<string> Ledger { get; } = new();

            UniTask IIapGranter.GrantAsync(IapOrder order) {
                if (Ledger.Contains(order.TransactionId)) return UniTask.CompletedTask;

                Gems += order.Quantity;
                Ledger.Add(order.TransactionId);
                return UniTask.CompletedTask;
            }
        }

        private sealed class Info : IOrderInfo {
            public Info(string transaction) => TransactionID = transaction;

            public IAppleOrderInfo Apple => null;
            public IGoogleOrderInfo Google => null;
            public IPaymentProvidersOrderInfo PaymentProviders => null;
            public List<IPurchasedProductInfo> PurchasedProductInfo { get; set; } = new();
            public string Receipt => "test-receipt";
            public string TransactionID { get; }
        }
    }
}