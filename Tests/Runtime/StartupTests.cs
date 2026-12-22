#pragma warning disable ROIAP001
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using Cysharp.Threading.Tasks;
using RiseOn.Bootstrap;
using RiseOn.Core;
using UnityEngine;
using UnityEngine.Purchasing;
using UnityEngine.Purchasing.Extension;
using UnityEngine.TestTools;

namespace RiseOn.Iap.Tests {
    internal sealed class StartupTests {
        private const BindingFlags Flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        private IapSettings fixture;
        private object previousSettings;
        private string previousOwned;

        [SetUp] public void SetUp() {
            previousOwned = PlayerPrefs.GetString("RiseOn.Iap.Owned", null);
            PlayerPrefs.DeleteKey("RiseOn.Iap.Owned");
            IapSdk.ResetStatics();
            ResetStoreServices();
            fixture = ScriptableObject.CreateInstance<IapSettings>();
            fixture.EditableProducts.Add(new IapSettings.Entry(1206, "startup_probe", IapProductType.NonConsumable, 1.99f));
            previousSettings = typeof(IapSettings).GetField("current", Flags).GetValue(null);
            typeof(IapSettings).GetField("current", Flags).SetValue(null, fixture);
        }

        [TearDown] public void TearDown() {
            IapSdk.ResetStatics();
            UnityEngine.Object.DestroyImmediate(fixture);
            typeof(IapSettings).GetField("current", Flags).SetValue(null, previousSettings);
            if (string.IsNullOrEmpty(previousOwned)) PlayerPrefs.DeleteKey("RiseOn.Iap.Owned"); else PlayerPrefs.SetString("RiseOn.Iap.Owned", previousOwned);
        }

        [UnityTest] public IEnumerator OwnershipSurvivesAStoreThatCannotAnswer() {
            PlayerPrefs.SetString("RiseOn.Iap.Owned", "startup_probe");
            var store = new TestStore { holdPurchases = true };
            UnityIAPServices.AddNewCustomStore(store); UnityIAPServices.StoreController(IapFakeStore.Name);
            var changes = new List<bool>(); IapSdk.OwnershipChanged += (_, value) => changes.Add(value);
            var run = IapSdk.Boot.ExecuteAsync(null, default).AsTask();
            while (!run.IsCompleted) yield return null;
            Assert.That(IapSdk.Owns((IapProductId)1206), Is.True, "The last answer holds while the store is silent.");
            store.FailPurchases(); yield return null;
            Assert.That(IapSdk.IsReady, Is.True); Assert.That(IapSdk.Owns((IapProductId)1206), Is.True, "A failed fetch is not a refund.");
            Assert.That(changes, Is.Empty);
            store.AnswerPurchases(); yield return null;
            Assert.That(IapSdk.Owns((IapProductId)1206), Is.False, "The store's answer replaces the record.");
            Assert.That(changes, Is.EqualTo(new[] { false }));
            Assert.That(PlayerPrefs.GetString("RiseOn.Iap.Owned", ""), Is.Empty);
        }

        [UnityTest] public IEnumerator ARestoreEndsOnlyAfterTheStoreAnsweredWithThePurchases() {
            PlayerPrefs.SetString("RiseOn.Iap.Owned", "startup_probe");
            var store = new TestStore();
            UnityIAPServices.AddNewCustomStore(store); UnityIAPServices.StoreController(IapFakeStore.Name);
            var run = IapSdk.Boot.ExecuteAsync(null, default).AsTask();
            while (!run.IsCompleted) yield return null;

            store.holdPurchases = true;
            var failed = IapSdk.FetchOwnershipAsync().AsTask(); yield return null;
            Assert.That(failed.IsCompleted, Is.False, "The store has not answered yet.");
            store.FailPurchases(); yield return null;
            Assert.That(failed.Result, Is.False);

            var answered = IapSdk.FetchOwnershipAsync().AsTask(); yield return null;
            Assert.That(answered.IsCompleted, Is.False);
            store.AnswerPurchases(); yield return null;
            Assert.That(answered.Result, Is.True);
            Assert.That(IapSdk.Owns((IapProductId)1206), Is.False);

            var ended = IapSdk.FetchOwnershipAsync().AsTask(); yield return null;
            IapSdk.ResetStatics(); yield return null;
            Assert.That(ended.IsCanceled || ended.IsFaulted, Is.True, "A session that ended leaves nobody waiting.");
        }

        [UnityTest] public IEnumerator TerminalFailureThenRetryConnectsThroughTheSdk() {
            var run = CheckFailure();
            while (!run.IsCompleted) yield return null;
            run.GetAwaiter().GetResult();
            // The failed attempt's ready source is unreferenced after the retry; a finalizer log of its unobserved exception would fail this test.
            for (var i = 0; i < 2; i++) {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                yield return null;
            }

            static async Task CheckFailure() {
                var native = new TestStore { fail = true };
                UnityIAPServices.AddNewCustomStore(native);
                var controller = UnityIAPServices.StoreController(IapFakeStore.Name);
                // Cache this service before the production fake-store registration, as a native store is cached.
                Assert.That(controller, Is.Not.Null);
                var result = await IapSdk.Boot.ExecuteAsync(null, default);
                Assert.That(result.Outcome, Is.EqualTo(BootOutcome.Failed));
                Assert.That(result.Failure.Message, Does.Contain("startup terminal failure"));
                Assert.That(native.attempts, Is.EqualTo(1));
                Assert.That(IapSdk.IsReady, Is.False);
                native.fail = false;
                result = await IapSdk.Boot.RecoverAsync(BootAction.Retry, null, default);
                Assert.That(result.Outcome, Is.EqualTo(BootOutcome.Succeeded));
                Assert.That(native.attempts, Is.EqualTo(2), "Retry must call the store again.");
                Assert.That(IapSdk.IsReady, Is.True);
            }
        }

        [UnityTest] public IEnumerator RetryableFailureKeepsTheSdkBackoffAttempt() {
            var native = new TestStore { retryableOnce = true };
            UnityIAPServices.AddNewCustomStore(native);
            UnityIAPServices.StoreController(IapFakeStore.Name);
            var run = IapSdk.Boot.ExecuteAsync(null, default).AsTask();
            while (!run.IsCompleted) yield return null;
            Assert.That(run.GetAwaiter().GetResult().Outcome, Is.EqualTo(BootOutcome.Succeeded));
            Assert.That(native.attempts, Is.EqualTo(2));
            Assert.That(IapSdk.IsReady, Is.True);
        }

        [UnityTest] public IEnumerator SynchronousCallbacksAndReadyContinuationCanReadTheCatalog() {
            var run = CheckReadiness();
            while (!run.IsCompleted) yield return null;
            run.GetAwaiter().GetResult();

            static async Task CheckReadiness() {
                var native = new TestStore { holdPurchases = true };
                UnityIAPServices.AddNewCustomStore(native);
                UnityIAPServices.StoreController(IapFakeStore.Name);
                var errors = new List<Exception>();
                var callbacks = 0;
                IapSdk.Changed += () => {
                    try {
                        callbacks++;
                        IapSdk.Product((IapProductId)1206);
                        if (IapSdk.IsReady) IapSdk.Owns((IapProductId)1206);
                    } catch (Exception error) { errors.Add(error); }
                };
                var result = await IapSdk.Boot.ExecuteAsync(null, default);
                Assert.That(result.Outcome, Is.EqualTo(BootOutcome.Succeeded), "Boot only waits for Connect.");
                Assert.That(IapSdk.IsReady, Is.False);
                var waiter = ReadWhenReady();
                Assert.That(waiter.IsCompleted, Is.False);
                native.AnswerPurchases();
                await waiter;
                Assert.That(callbacks, Is.GreaterThanOrEqualTo(2));
                Assert.That(errors, Is.Empty);

                static async Task ReadWhenReady() {
                    await UniTask.WaitUntil(() => IapSdk.IsReady);
                    IapSdk.Product((IapProductId)1206);
                    IapSdk.Owns((IapProductId)1206);
                }
            }
        }

        [UnityTest] public IEnumerator DelayedConnectCannotChangeTheNextSession() {
            foreach (var oldSucceeds in new[] { false, true }) {
                foreach (var newCompletesFirst in new[] { false, true }) {
                    var run = CheckReset(oldSucceeds, newCompletesFirst);
                    while (!run.IsCompleted) yield return null;
                    run.GetAwaiter().GetResult();
                }
            }

            static async Task CheckReset(bool oldSucceeds, bool newCompletesFirst) {
                IapSdk.ResetStatics();
                ResetStoreServices();
                var oldStore = new TestStore { holdConnection = true };
                UnityIAPServices.AddNewCustomStore(oldStore);
                UnityIAPServices.StoreController(IapFakeStore.Name);
                var oldBoot = IapSdk.Boot.ExecuteAsync(null, default).AsTask();
                Assert.That(oldBoot.IsCompleted, Is.False);

                // Simulate SubsystemRegistration with domain reload disabled.
                IapSdk.ResetStatics();
                ResetStoreServices();
                var newStore = new TestStore { holdConnection = true, holdPurchases = true };
                UnityIAPServices.AddNewCustomStore(newStore);
                UnityIAPServices.StoreController(IapFakeStore.Name);
                var newBoot = IapSdk.Boot.ExecuteAsync(null, default).AsTask();
                Assert.That(newBoot.IsCompleted, Is.False);
                if (newCompletesFirst) {
                    newStore.AnswerConnection(true);
                    Assert.That((await newBoot).Outcome, Is.EqualTo(BootOutcome.Succeeded));
                }

                oldStore.AnswerConnection(oldSucceeds);
                Assert.That((await oldBoot).Outcome, Is.EqualTo(BootOutcome.Canceled), "The old attempt belongs to the ended session.");
                Assert.That(oldStore.productFetches, Is.Zero);
                Assert.That(IapSdk.IsReady, Is.False, "The new session still waits for purchases.");
                if (!newCompletesFirst) {
                    Assert.That(newBoot.IsCompleted, Is.False);
                    newStore.AnswerConnection(true);
                    Assert.That((await newBoot).Outcome, Is.EqualTo(BootOutcome.Succeeded));
                }
                Assert.That(newStore.productFetches, Is.EqualTo(1), "The new store must retain its connection listener.");
                Assert.That(IapSdk.IsReady, Is.False);
                newStore.AnswerPurchases();
                Assert.That(IapSdk.IsReady, Is.True);
                IapSdk.Product((IapProductId)1206);
                IapSdk.Owns((IapProductId)1206);
            }
        }

        [Test] public void UnavailableDescriptionIsEmpty() {
            Assert.That(new IapProduct("missing", IapProductType.Consumable, null).Description, Is.Empty);
        }

        [Test] public void OrderAndPurchaseFormattingNeverDisclosePrivateTransactionIdentity() {
            const string token = "private-store-token";
            var order = new IapOrder(new DeferredOrder(new Cart(new List<CartItem>()), new StoreInfo { TransactionID = token }), (IapProductId)1206, "startup_probe", IapProductType.NonConsumable, 1, true);
            Assert.That(order.TransactionId, Is.EqualTo(token), "The public correlation contract must retain the actual id.");
            Assert.That(order.ToString(), Does.Not.Contain(token));
            var purchase = new IapPurchase("startup_probe", 1, 1.99m, "USD", token, token);
            Assert.That(purchase.OrderId, Is.EqualTo(token), "Apple's reporting id can also be the transaction id.");
            Assert.That(purchase.TransactionId, Is.EqualTo(token));
            Assert.That(purchase.ToString(), Does.Not.Contain(token));
        }

        [UnityTest] public IEnumerator DeferredRequestReportsStoreMetadataAndTransactionBeforeReturning() {
            var run = CheckDeferred();
            while (!run.IsCompleted) yield return null;
            run.GetAwaiter().GetResult();

            static async Task CheckDeferred() {
                var native = new TestStore();
                UnityIAPServices.AddNewCustomStore(native);
                UnityIAPServices.StoreController(IapFakeStore.Name);
                Assert.That((await IapSdk.Boot.ExecuteAsync(null, default)).Outcome, Is.EqualTo(BootOutcome.Succeeded));
                await UniTask.WaitUntil(() => IapSdk.IsReady);
                const IapProductId id = (IapProductId)1206;
                var product = IapSdk.Product(id);
                Assert.That(product.Description, Is.EqualTo("Localized probe"));
                Assert.That(product.Title, Is.EqualTo("Probe"));
                Assert.That(product.Price, Is.EqualTo("$1.99"));
                var events = new List<string>();
                IapOrder observed = default;
                IapSdk.Deferred += order => { observed = order; events.Add("deferred"); };
                IapSdk.Purchased += _ => events.Add("purchased");
                IapSdk.Granted += _ => events.Add("granted");
                IapSdk.OwnershipChanged += (_, _) => events.Add("owned");
                var purchase = IapSdk.PurchaseAsync(id);
                Assert.That(IapSdk.IsPurchasing, Is.True);
                native.Defer("probe-transaction");
                Assert.That((await purchase).Code, Is.EqualTo(IapCode.Deferred));
                events.Add("returned");
                native.Defer("probe-transaction");
                Assert.That(events, Is.EqualTo(new[] { "deferred", "returned" }));
                Assert.That(observed.Requested, Is.True);
                Assert.That(observed.Product, Is.EqualTo(id));
                Assert.That(observed.ProductId, Is.EqualTo("startup_probe"));
                Assert.That(observed.TransactionId, Is.EqualTo("probe-transaction"));
                Assert.That(observed.Quantity, Is.EqualTo(1));
                Assert.That(IapSdk.IsPurchasing || IapSdk.Owns(id), Is.False);
                var second = IapSdk.PurchaseAsync(id);
                native.Defer("");
                Assert.That((await second).Code, Is.EqualTo(IapCode.Deferred));
                Assert.That(observed.TransactionId, Is.Empty);
                Assert.That(events, Is.EqualTo(new[] { "deferred", "returned", "deferred" }));
                IapSdk.ResetStatics();
                Assert.That(typeof(IapSdk).GetField("Deferred", Flags).GetValue(null), Is.Null);
            }
        }

        [UnityTest] public IEnumerator DeferredAttributionSurvivesStoreRestartWithDistinctReportingId() {
            var run = CheckRestart();
            while (!run.IsCompleted) yield return null;
            run.GetAwaiter().GetResult();

            static async Task CheckRestart() {
                var first = new TestStore();
                UnityIAPServices.AddNewCustomStore(first);
                UnityIAPServices.StoreController(IapFakeStore.Name);
                await IapSdk.Boot.ExecuteAsync(null, default);
                await UniTask.WaitUntil(() => IapSdk.IsReady);
                string saved = null;
                IapSdk.Deferred += order => saved = order.TransactionId;
                var purchase = IapSdk.PurchaseAsync((IapProductId)1206);
                first.Defer("test-store-token");
                Assert.That((await purchase).Code, Is.EqualTo(IapCode.Deferred));
                Assert.That(saved, Is.EqualTo("test-store-token"));
                IapSdk.ResetStatics();
                ResetStoreServices();
                var next = new TestStore { holdConfirmation = true };
                UnityIAPServices.AddNewCustomStore(next);
                UnityIAPServices.StoreController(IapFakeStore.Name);
                var confirmations = new List<IapPurchase>();
                IapSdk.Purchased += confirmations.Add;
                await IapSdk.Boot.ExecuteAsync(null, default);
                await UniTask.WaitUntil(() => IapSdk.IsReady);
                next.Approve(first);
                Assert.That(confirmations, Is.Empty, "Approval and sending confirmation are not a confirmed purchase.");
                next.Confirm();
                next.Confirm();
                next.Approve(first);
                Assert.That(next.confirmationRequests, Is.EqualTo(1), "A repeated live delivery must not be confirmed again after success.");
                Assert.That(confirmations.Count, Is.EqualTo(1));
                Assert.That(confirmations[0].TransactionId, Is.EqualTo(saved));
                Assert.That(confirmations[0].OrderId, Is.EqualTo("GPA.test-report"));
                Assert.That(confirmations[0].ToString(), Does.Not.Contain(saved));
                Assert.That(IapSdk.Owns((IapProductId)1206), Is.True);
            }
        }

        [Test] public void StoreTextStaysOutOfLogsAndAGameExceptionIsLoggedInFull() {
            const string secret = "private-purchase-token-and-receipt";
            var logs = new List<string>();
            void Capture(string text, string trace, LogType type) { logs.Add(text + trace); }
            Application.logMessageReceived += Capture;
            try {
                LogAssert.Expect(LogType.Warning, "IapSdk: store disconnected; the SDK reconnection policy handles retryable failures.");
                typeof(IapSdk).GetMethod("OnStoreDisconnected", Flags).Invoke(null, new object[] { new StoreConnectionFailureDescription(secret, true) });
                Assert.That(string.Join("\n", logs), Does.Not.Contain(secret));
                IapSdk.Changed += () => throw new InvalidOperationException("game handler broke");
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: game handler broke");
                typeof(IapSdk).GetMethod("RaiseChanged", Flags).Invoke(null, null);
            } finally { Application.logMessageReceived -= Capture; }
        }

        [UnityTest] public IEnumerator DelayedConsumableGrantCannotMutateOrConfirmTheNextSession() {
            const string key = "RiseOn.Iap.GrantedTransactions";
            var existed = PlayerPrefs.HasKey(key);
            var previous = PlayerPrefs.GetString(key, "");
            try {
                foreach (var oldFails in new[] { false, true }) {
                    var task = Check(oldFails);
                    while (!task.IsCompleted) yield return null;
                    task.GetAwaiter().GetResult();
                }
            } finally {
                if (existed) PlayerPrefs.SetString(key, previous); else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }

            async Task Check(bool oldFails) {
                IapSdk.ResetStatics();
                ResetStoreServices();
                PlayerPrefs.DeleteKey(key);
                var oldGrant = new HeldGranter();
                SetGranter(oldGrant);
                var oldStore = new TestStore();
                UnityIAPServices.AddNewCustomStore(oldStore);
                UnityIAPServices.StoreController(IapFakeStore.Name);
                await IapSdk.Boot.ExecuteAsync(null, default);
                await UniTask.WaitUntil(() => IapSdk.IsReady);
                oldGrant = (HeldGranter)((IapSettings)typeof(IapSdk).GetField("settings", Flags).GetValue(null)).Products[0].Granter;
                var oldPurchase = IapSdk.PurchaseAsync((IapProductId)1206);
                oldStore.Approve(oldStore);
                Assert.That(oldGrant.calls, Is.EqualTo(1));

                IapSdk.ResetStatics();
                ResetStoreServices();
                var nextGrant = new HeldGranter();
                SetGranter(nextGrant);
                var nextStore = new TestStore();
                UnityIAPServices.AddNewCustomStore(nextStore);
                UnityIAPServices.StoreController(IapFakeStore.Name);
                var events = 0;
                IapSdk.Purchased += _ => events++;
                await IapSdk.Boot.ExecuteAsync(null, default);
                await UniTask.WaitUntil(() => IapSdk.IsReady);
                nextGrant = (HeldGranter)((IapSettings)typeof(IapSdk).GetField("settings", Flags).GetValue(null)).Products[0].Granter;
                var nextPurchase = IapSdk.PurchaseAsync((IapProductId)1206);
                nextStore.Approve(nextStore); // Same token: old completion must not touch the new handling entry.
                Assert.That(nextGrant.calls, Is.EqualTo(1));
                if (oldFails) oldGrant.source.TrySetException(new InvalidOperationException("ended-session-private-token"));
                else oldGrant.source.TrySetResult();
                await Task.Yield();
                Assert.That(oldStore.confirmationRequests, Is.Zero);
                Assert.That(nextStore.confirmationRequests, Is.Zero);
                Assert.That(IapSdk.IsPurchasing, Is.True);
                Assert.That(PlayerPrefs.GetString(key, ""), Is.Empty);
                nextStore.Approve(nextStore);
                Assert.That(nextGrant.calls, Is.EqualTo(1), "The old failed grant must not remove the next session's handling entry.");
                nextGrant.source.TrySetResult();
                Assert.That((await nextPurchase).Code, Is.EqualTo(IapCode.Purchased));
                Assert.That(events, Is.EqualTo(1));
                Assert.That(nextStore.confirmationRequests, Is.EqualTo(1));
            }

            void SetGranter(IIapGranter granter) {
                fixture.EditableProducts.Clear();
                var entry = new IapSettings.Entry(1206, "startup_probe", IapProductType.Consumable, 1.99f);
                entry.granter = granter;
                fixture.EditableProducts.Add(entry);
            }
        }


        [UnityTest] public IEnumerator CallBeforeReadyWaitsThenBusyAndACanceledWaitKeepsThePurchase() {
            var task = Check();
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();

            async Task Check() {
                var native = new TestStore { holdPurchases = true };
                UnityIAPServices.AddNewCustomStore(native);
                UnityIAPServices.StoreController(IapFakeStore.Name);
                await IapSdk.Boot.ExecuteAsync(null, default);
                Assert.That(IapSdk.IsReady, Is.False);
                using var cancellation = new System.Threading.CancellationTokenSource();
                var bought = 0;
                IapSdk.Purchased += _ => bought++;
                var first = IapSdk.PurchaseAsync((IapProductId)1206, cancellation.Token).AsTask();
                Assert.That(first.IsCompleted || IapSdk.IsPurchasing, Is.False, "A call before ready waits.");
                native.AnswerPurchases();
                await UniTask.WaitUntil(() => IapSdk.IsPurchasing);
                Assert.That((await IapSdk.PurchaseAsync((IapProductId)1206)).Code, Is.EqualTo(IapCode.Busy));
                cancellation.Cancel();
                Exception error = null;
                try { await first; } catch (Exception caught) { error = caught; }
                Assert.That(error, Is.InstanceOf<OperationCanceledException>());
                Assert.That(IapSdk.IsPurchasing, Is.True, "The payment sheet is still open.");
                native.Approve(native);
                Assert.That(IapSdk.IsPurchasing, Is.False);
                Assert.That(bought, Is.EqualTo(1));
            }
        }

        [UnityTest] public IEnumerator ResetCancelsAnAwaitingConsumablePurchase() {
            var task = Check();
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();

            async Task Check() {
                var granter = new HeldGranter();
                fixture.EditableProducts.Clear();
                var entry = new IapSettings.Entry(1206, "startup_probe", IapProductType.Consumable, 1.99f);
                entry.granter = granter;
                fixture.EditableProducts.Add(entry);
                var native = new TestStore();
                UnityIAPServices.AddNewCustomStore(native);
                UnityIAPServices.StoreController(IapFakeStore.Name);
                await IapSdk.Boot.ExecuteAsync(null, default);
                await UniTask.WaitUntil(() => IapSdk.IsReady);
                granter = (HeldGranter)((IapSettings)typeof(IapSdk).GetField("settings", Flags).GetValue(null)).Products[0].Granter;
                var purchase = IapSdk.PurchaseAsync((IapProductId)1206);
                native.Approve(native);
                Assert.That(granter.calls, Is.EqualTo(1));
                IapSdk.ResetStatics();
                Assert.That(purchase.Status, Is.EqualTo(UniTaskStatus.Canceled));
                try { await purchase; Assert.Fail("An ended session must cancel its purchase."); }
                catch (OperationCanceledException) { }
                granter.source.TrySetResult();
                Assert.That(native.confirmationRequests, Is.Zero);
            }
        }

        [UnityTest] public IEnumerator NonConsumableCallbacksCannotCompleteTheNextSessionPurchase() {
            foreach (var callback in new[] { "Purchased", "OwnershipChanged", "Changed" }) {
                var task = Check(callback);
                while (!task.IsCompleted) yield return null;
                task.GetAwaiter().GetResult();
            }

            async Task Check(string callback) {
                IapSdk.ResetStatics();
                ResetStoreServices();
                var native = new TestStore { holdConfirmation = callback != "Purchased" };
                UnityIAPServices.AddNewCustomStore(native);
                UnityIAPServices.StoreController(IapFakeStore.Name);
                await IapSdk.Boot.ExecuteAsync(null, default);
                await UniTask.WaitUntil(() => IapSdk.IsReady);
                var purchase = IapSdk.PurchaseAsync((IapProductId)1206);
                UniTask<Result<IapCode>> nextPurchase = default;
                TestStore next = null;
                void ResetAndStart() {
                    IapSdk.ResetStatics();
                    ResetStoreServices();
                    next = new TestStore();
                    UnityIAPServices.AddNewCustomStore(next);
                    UnityIAPServices.StoreController(IapFakeStore.Name);
                    var boot = IapSdk.Boot.ExecuteAsync(null, default).AsTask();
                    Assert.That(boot.IsCompleted, Is.True, "Test store callbacks must be synchronous for this regression.");
                    Assert.That(boot.GetAwaiter().GetResult().Outcome, Is.EqualTo(BootOutcome.Succeeded));
                    Assert.That(IapSdk.IsReady, Is.True);
                    nextPurchase = IapSdk.PurchaseAsync((IapProductId)1206);
                }
                if (callback == "Purchased") IapSdk.Purchased += _ => ResetAndStart();
                else if (callback == "OwnershipChanged") IapSdk.OwnershipChanged += (_, _) => ResetAndStart();
                else IapSdk.Changed += ResetAndStart;
                native.Approve(native);
                Assert.That(next, Is.Not.Null);
                Assert.That(nextPurchase.Status, Is.EqualTo(UniTaskStatus.Pending));
                Assert.That(IapSdk.IsPurchasing, Is.True);
                Assert.That(IapSdk.Owns((IapProductId)1206), Is.False);
                Assert.That(purchase.Status, Is.EqualTo(UniTaskStatus.Canceled));
                try { await purchase; Assert.Fail("The original purchase belongs to the ended session."); }
                catch (OperationCanceledException) { }
                next.Defer("next-session");
                Assert.That((await nextPurchase).Code, Is.EqualTo(IapCode.Deferred));
            }
        }

        [UnityTest] public IEnumerator EarlierDeferredTransactionCannotAnswerANewRequestForTheSameProduct() {
            const string key = "RiseOn.Iap.GrantedTransactions";
            var existed = PlayerPrefs.HasKey(key);
            var previous = PlayerPrefs.GetString(key, "");
            try {
                foreach (var callback in new[] { "Deferred", "Pending", "Failed" }) {
                    PlayerPrefs.DeleteKey(key);
                    var task = Check(callback);
                    while (!task.IsCompleted) yield return null;
                    task.GetAwaiter().GetResult();
                }
            } finally {
                if (existed) PlayerPrefs.SetString(key, previous); else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }

            async Task Check(string callback) {
                IapSdk.ResetStatics();
                ResetStoreServices();
                fixture.EditableProducts.Clear();
                var entry = new IapSettings.Entry(1206, "startup_probe", IapProductType.Consumable, 1.99f);
                entry.granter = new HeldGranter();
                fixture.EditableProducts.Add(entry);
                var native = new TestStore { holdConfirmation = true };
                UnityIAPServices.AddNewCustomStore(native);
                UnityIAPServices.StoreController(IapFakeStore.Name);
                await IapSdk.Boot.ExecuteAsync(null, default);
                await UniTask.WaitUntil(() => IapSdk.IsReady);
                var granter = (HeldGranter)((IapSettings)typeof(IapSdk).GetField("settings", Flags).GetValue(null)).Products[0].Granter;
                var first = IapSdk.PurchaseAsync((IapProductId)1206);
                native.Defer("earlier-deferred-token");
                Assert.That((await first).Code, Is.EqualTo(IapCode.Deferred));
                var second = IapSdk.PurchaseAsync((IapProductId)1206);
                var deferredEvents = 0;
                bool? requested = null;
                IapSdk.Deferred += _ => deferredEvents++;
                IapSdk.Granted += order => requested = order.Requested;
                if (callback == "Deferred") native.Defer("earlier-deferred-token");
                else if (callback == "Failed") native.Decline("earlier-deferred-token");
                else {
                    native.Approve(native, "earlier-deferred-token");
                    granter.source.TrySetResult();
                    native.Confirm();
                    Assert.That(requested, Is.False, "Approval of the earlier deferral is not the new request's answer.");
                }
                Assert.That(second.Status, Is.EqualTo(UniTaskStatus.Pending), callback);
                Assert.That(deferredEvents, Is.Zero);
                native.Approve(native, "new-request-token");
                granter.source.TrySetResult();
                Assert.That((await second).Code, Is.EqualTo(IapCode.Purchased));
                native.Confirm();
            }
        }

        [UnityTest] public IEnumerator DuplicateTransactionConfirmationDoesNotRegrantOrReportRevenue() {
            const string key = "RiseOn.Iap.GrantedTransactions";
            var existed = PlayerPrefs.HasKey(key);
            var previous = PlayerPrefs.GetString(key, "");
            try {
                PlayerPrefs.DeleteKey(key);
                var task = Check();
                while (!task.IsCompleted) yield return null;
                task.GetAwaiter().GetResult();
            } finally {
                if (existed) PlayerPrefs.SetString(key, previous); else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }

            async Task Check() {
                fixture.EditableProducts.Clear();
                var entry = new IapSettings.Entry(1206, "startup_probe", IapProductType.Consumable, 1.99f);
                entry.granter = new HeldGranter();
                fixture.EditableProducts.Add(entry);
                var native = new TestStore { holdConfirmation = true };
                UnityIAPServices.AddNewCustomStore(native);
                UnityIAPServices.StoreController(IapFakeStore.Name);
                await IapSdk.Boot.ExecuteAsync(null, default);
                await UniTask.WaitUntil(() => IapSdk.IsReady);
                var granter = (HeldGranter)((IapSettings)typeof(IapSdk).GetField("settings", Flags).GetValue(null)).Products[0].Granter;
                var revenue = 0;
                IapSdk.Purchased += _ => revenue++;
                var purchase = IapSdk.PurchaseAsync((IapProductId)1206);
                native.Approve(native);
                granter.source.TrySetResult();
                Assert.That((await purchase).Code, Is.EqualTo(IapCode.Purchased));
                native.ConfirmDuplicate();
                Assert.That(PlayerPrefs.GetString(key, ""), Is.Empty);
                native.Approve(native);
                native.ConfirmDuplicate();
                Assert.That(granter.calls, Is.EqualTo(1), "An acknowledged duplicate must remain terminal for this session.");
                Assert.That(native.confirmationRequests, Is.EqualTo(1));
                Assert.That(revenue, Is.Zero, "An acknowledgment elsewhere is not a new local purchase.");
            }
        }

        [UnityTest] public IEnumerator ConfirmationListenerResetCannotRemoveTheNextGrantRecord() {
            const string key = "RiseOn.Iap.GrantedTransactions";
            var existed = PlayerPrefs.HasKey(key);
            var previous = PlayerPrefs.GetString(key, "");
            try {
                PlayerPrefs.DeleteKey(key);
                var task = Check();
                while (!task.IsCompleted) yield return null;
                task.GetAwaiter().GetResult();
            } finally {
                if (existed) PlayerPrefs.SetString(key, previous); else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }

            async Task Check() {
                void SetGranter() {
                    fixture.EditableProducts.Clear();
                    var entry = new IapSettings.Entry(1206, "startup_probe", IapProductType.Consumable, 1.99f);
                    entry.granter = new HeldGranter();
                    fixture.EditableProducts.Add(entry);
                }
                HeldGranter CurrentGranter() => (HeldGranter)((IapSettings)typeof(IapSdk).GetField("settings", Flags).GetValue(null)).Products[0].Granter;
                SetGranter();
                var native = new TestStore();
                UnityIAPServices.AddNewCustomStore(native);
                UnityIAPServices.StoreController(IapFakeStore.Name);
                await IapSdk.Boot.ExecuteAsync(null, default);
                await UniTask.WaitUntil(() => IapSdk.IsReady);
                var oldGranter = CurrentGranter();
                var purchase = IapSdk.PurchaseAsync((IapProductId)1206);
                UniTask<Result<IapCode>> nextPurchase = default;
                TestStore next = null;
                IapSdk.Purchased += _ => {
                    IapSdk.ResetStatics();
                    ResetStoreServices();
                    SetGranter();
                    next = new TestStore { holdConfirmation = true };
                    UnityIAPServices.AddNewCustomStore(next);
                    UnityIAPServices.StoreController(IapFakeStore.Name);
                    var boot = IapSdk.Boot.ExecuteAsync(null, default).AsTask();
                    Assert.That(boot.IsCompleted, Is.True);
                    Assert.That(boot.GetAwaiter().GetResult().Outcome, Is.EqualTo(BootOutcome.Succeeded));
                    nextPurchase = IapSdk.PurchaseAsync((IapProductId)1206);
                    next.Approve(next);
                    CurrentGranter().source.TrySetResult();
                };
                native.Approve(native);
                oldGranter.source.TrySetResult();
                Assert.That(next, Is.Not.Null);
                Assert.That(next.confirmationRequests, Is.EqualTo(1));
                Assert.That(PlayerPrefs.GetString(key, "").Split('\n'), Does.Contain("test-store-token"));
                Assert.That((await nextPurchase).Code, Is.EqualTo(IapCode.Purchased));
                Assert.That(purchase.Status, Is.EqualTo(UniTaskStatus.Canceled));
                try { await purchase; Assert.Fail("The original purchase belongs to the ended session."); }
                catch (OperationCanceledException) { }
                next.Confirm();
                Assert.That(PlayerPrefs.GetString(key, ""), Is.Empty);
            }
        }

        [Serializable]
        private sealed class HeldGranter : IIapGranter {
            internal readonly UniTaskCompletionSource source = new();
            internal int calls;
            UniTask IIapGranter.GrantAsync(IapOrder order) { calls++; return source.Task; }
        }

        private sealed class StoreInfo : IOrderInfo, IGoogleOrderInfo {
            public IAppleOrderInfo Apple => null;
            public IGoogleOrderInfo Google => this;
            public IPaymentProvidersOrderInfo PaymentProviders => null;
            public List<IPurchasedProductInfo> PurchasedProductInfo { get; set; } = new();
            public string Receipt => "";
            public string TransactionID { get; set; }
            public string PurchaseToken => TransactionID;
            public string OrderId => "GPA.test-report";
            public string ObfuscatedAccountId { get; set; }
            public string ObfuscatedProfileId { get; set; }
        }

        private static void ResetStoreServices() {
            foreach (var name in new[] { "StoreManager", "StoreServiceContainer", "ProductServiceContainer", "PurchaseServiceContainer" })
                typeof(UnityIAPServices).Assembly.GetType("UnityEngine.Purchasing." + name).GetMethod("ResetStaticsOnLoad", Flags).Invoke(null, null);
            AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEngine.Purchasing.StoreManagerFactoryInjector")).First(t => t != null).GetMethod("SetStoreManagerFactory", Flags).Invoke(null, null);
        }

        private sealed class TestStore : Store, IStoreWrapper {
            public bool fail, holdPurchases, retryableOnce, holdConnection, holdConfirmation;
            public int attempts, productFetches, confirmationRequests;
            private PendingOrder confirmation;
            private ConnectionState state;
            public Store instance => this;
            public string name => IapFakeStore.Name;
            public ConnectionState GetStoreConnectionState() => state;
            public override void Connect() {
                attempts++;
                if (holdConnection) return;
                if (retryableOnce && attempts is 1) {
                    state = ConnectionState.Disconnected;
                    ConnectCallback.OnStoreConnectionFailed(new StoreConnectionFailureDescription("startup retryable failure", true));
                } else AnswerConnection(!fail);
            }
            public void AnswerConnection(bool success) {
                state = success ? ConnectionState.Connected : ConnectionState.Disconnected;
                if (success) ConnectCallback.OnStoreConnectionSucceeded();
                else ConnectCallback.OnStoreConnectionFailed(new StoreConnectionFailureDescription("startup terminal failure", false));
            }
            public override void FetchProducts(IReadOnlyCollection<ProductDefinition> products) {
                productFetches++;
                ProductsCallback.OnProductsFetched(products.Select(p => new ProductDescription(p.storeSpecificId, new ProductMetadata("$1.99", "Probe", "Localized probe", "USD", 1.99m))).ToList());
            }
            public override void FetchPurchases() { if (!holdPurchases) AnswerPurchases(); }
            public void AnswerPurchases() { PurchaseFetchCallback.OnAllPurchasesRetrieved(new List<Order>()); }
            public void FailPurchases() { PurchaseFetchCallback.OnPurchasesRetrievalFailed(new PurchasesFetchFailureDescription(PurchasesFetchFailureReason.Unknown, "Test outage")); }
            private ICart pending;
            public override void Purchase(ICart cart) { pending = cart; }
            public void Defer(string transaction) {
                PurchaseCallback.OnPurchaseDeferred(new DeferredOrder(pending, new StoreInfo { TransactionID = transaction }));
            }
            public void Approve(TestStore previous, string transaction = "test-store-token") {
                PurchaseCallback.OnPurchaseSucceeded(new PendingOrder(previous.pending, new StoreInfo { TransactionID = transaction }));
            }
            public void Decline(string transaction) {
                var order = new PendingOrder(pending, new StoreInfo { TransactionID = transaction });
                PurchaseCallback.OnPurchaseFailed(new FailedOrder(order, PurchaseFailureReason.UserCancelled, "Test cancellation"));
            }
            public override void FinishTransaction(PendingOrder order) {
                confirmationRequests++;
                confirmation = order;
                if (!holdConfirmation) Confirm();
            }
            public void Confirm() { ConfirmCallback.OnConfirmOrderSucceeded(confirmation.Info.TransactionID); }
            public void ConfirmDuplicate() { ConfirmCallback.OnConfirmOrderFailed(new FailedOrder(confirmation, PurchaseFailureReason.DuplicateTransaction, "Already acknowledged elsewhere")); }
            public override void CheckEntitlement(ProductDefinition product) { throw new NotSupportedException(); }
        }
    }
}