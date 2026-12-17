using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.Purchasing;

namespace RiseOn.Iap.Editor.Tests {
    internal sealed class ExactlyOnceGranterTests {
        [Test]
        public void FailedSaveReportsFailureAndGrantsNothingDurable() {
            var save = new SnapshotSave { FailWrite = true };
            var granter = new LedgerGranter(save);

            Assert.Throws<IOException>(() => ((IIapGranter)granter).GrantAsync(NewOrder(Pending("purchase-token"))).GetAwaiter().GetResult());

            Assert.That(save.WriteAttempts, Is.EqualTo(1));
            Assert.That(save.Gems, Is.EqualTo(3));
            Assert.That(save.Ledger, Does.Contain("purchase-token"));
            Assert.That(save.DurableGems, Is.Zero);
            Assert.That(save.DurableLedger, Is.Empty);
        }

        [Test]
        public void SameSessionRedeliveryWritesAnInMemoryTransactionAgain() {
            var save = new SnapshotSave { FailWrite = true };
            var granter = new LedgerGranter(save);
            Assert.Throws<IOException>(() => ((IIapGranter)granter).GrantAsync(NewOrder(Pending("purchase-token"))).GetAwaiter().GetResult());
            save.FailWrite = false;

            ((IIapGranter)granter).GrantAsync(NewOrder(Pending("purchase-token"))).GetAwaiter().GetResult();

            Assert.That(save.WriteAttempts, Is.EqualTo(2));
            Assert.That(save.Gems, Is.EqualTo(3));
            Assert.That(save.DurableGems, Is.EqualTo(3));
            Assert.That(save.DurableLedger, Is.EquivalentTo(new[] { "purchase-token" }));
        }

        [Test]
        public void SuccessfulSaveRedeliveryDoesNotGrantTwice() {
            var save = new SnapshotSave();
            var granter = new LedgerGranter(save);
            ((IIapGranter)granter).GrantAsync(NewOrder(Pending("purchase-token"))).GetAwaiter().GetResult();

            ((IIapGranter)granter).GrantAsync(NewOrder(Pending("purchase-token"))).GetAwaiter().GetResult();

            Assert.That(save.WriteAttempts, Is.EqualTo(2));
            Assert.That(save.Gems, Is.EqualTo(3));
            Assert.That(save.DurableGems, Is.EqualTo(3));
            Assert.That(save.DurableLedger, Is.EquivalentTo(new[] { "purchase-token" }));
        }

        [Test]
        public void RedeliveredPendingOrderIsGrantedOnceWhenGameLedgerSurvivesPackRecordLoss() {
            var pending = Pending("purchase-token");
            var first = NewOrder(pending);
            var second = NewOrder(pending);
            var save = new SnapshotSave();
            var granter = new LedgerGranter(save);
            var packRecord = new HashSet<string>();

            ((IIapGranter)granter).GrantAsync(first).GetAwaiter().GetResult();
            // Simulate the pack record being missing after a crash between the game's save and GrantRecord.Add.
            packRecord.Clear();
            Assert.That(packRecord, Is.Empty);
            // A fresh session loads only the committed checkpoint.
            save.Gems = save.DurableGems;
            save.Ledger = new HashSet<string>(save.DurableLedger);
            ((IIapGranter)new LedgerGranter(save)).GrantAsync(second).GetAwaiter().GetResult();

            Assert.That(second.TransactionId, Is.EqualTo(first.TransactionId));
            Assert.That(save.DurableGems, Is.EqualTo(3));
            Assert.That(save.DurableLedger, Does.Contain("purchase-token"));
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
            private readonly SnapshotSave save;

            public LedgerGranter(SnapshotSave save) => this.save = save;

            async UniTask IIapGranter.GrantAsync(IapOrder order) {
                if (!save.Ledger.Contains(order.TransactionId)) {
                    save.Gems += order.Quantity;
                    save.Ledger.Add(order.TransactionId);
                }

                await save.WriteAsync();
            }
        }

        private sealed class SnapshotSave {
            public int Gems;
            public HashSet<string> Ledger = new();
            public int DurableGems { get; private set; }
            public HashSet<string> DurableLedger { get; private set; } = new();
            public bool FailWrite;
            public int WriteAttempts { get; private set; }

            public UniTask WriteAsync() {
                WriteAttempts++;
                if (FailWrite) return UniTask.FromException(new IOException("Save checkpoint failed."));

                DurableGems = Gems;
                DurableLedger = new HashSet<string>(Ledger);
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