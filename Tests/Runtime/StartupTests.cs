#pragma warning disable ROIAP001
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using RiseOn.Bootstrapper;
using UnityEngine;
using UnityEngine.Purchasing;
using UnityEngine.Purchasing.Extension;
using UnityEngine.TestTools;

namespace RiseOn.Iap.Tests {
    internal sealed class StartupTests {
        private const BindingFlags Flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        private IapSettings fixture;
        private object previousSettings;

        [SetUp] public void SetUp() {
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
                Assert.Throws<InvalidOperationException>(() => IapSdk.WaitUntilReadyAsync());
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
            var run = IapSdk.Boot.ExecuteAsync(null, default);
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
                    await IapSdk.WaitUntilReadyAsync();
                    Assert.That(IapSdk.IsReady, Is.True);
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
                var oldBoot = IapSdk.Boot.ExecuteAsync(null, default);
                Assert.That(oldBoot.IsCompleted, Is.False);

                // Simulate SubsystemRegistration with domain reload disabled.
                IapSdk.ResetStatics();
                ResetStoreServices();
                var newStore = new TestStore { holdConnection = true, holdPurchases = true };
                UnityIAPServices.AddNewCustomStore(newStore);
                UnityIAPServices.StoreController(IapFakeStore.Name);
                var newBoot = IapSdk.Boot.ExecuteAsync(null, default);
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
                var ready = IapSdk.WaitUntilReadyAsync();
                Assert.That(ready.Status, Is.EqualTo(Cysharp.Threading.Tasks.UniTaskStatus.Pending));
                newStore.AnswerPurchases();
                await ready;
                Assert.That(IapSdk.IsReady, Is.True);
                IapSdk.Product((IapProductId)1206);
                IapSdk.Owns((IapProductId)1206);
            }
        }

        private static void ResetStoreServices() {
            foreach (var name in new[] { "StoreManager", "StoreServiceContainer", "ProductServiceContainer", "PurchaseServiceContainer" })
                typeof(UnityIAPServices).Assembly.GetType("UnityEngine.Purchasing." + name).GetMethod("ResetStaticsOnLoad", Flags).Invoke(null, null);
            AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEngine.Purchasing.StoreManagerFactoryInjector")).First(t => t != null).GetMethod("SetStoreManagerFactory", Flags).Invoke(null, null);
        }

        private sealed class TestStore : Store, IStoreWrapper {
            public bool fail, holdPurchases, retryableOnce, holdConnection;
            public int attempts, productFetches;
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
                ProductsCallback.OnProductsFetched(products.Select(p => new ProductDescription(p.storeSpecificId, new ProductMetadata("$1.99", "Probe", "", "USD", 1.99m))).ToList());
            }
            public override void FetchPurchases() { if (!holdPurchases) AnswerPurchases(); }
            public void AnswerPurchases() { PurchaseFetchCallback.OnAllPurchasesRetrieved(new List<Order>()); }
            public override void Purchase(ICart cart) { throw new NotSupportedException(); }
            public override void FinishTransaction(PendingOrder order) { throw new NotSupportedException(); }
            public override void CheckEntitlement(ProductDefinition product) { throw new NotSupportedException(); }
        }
    }
}