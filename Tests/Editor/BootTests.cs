using System.Reflection;
using System;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using RiseOn.Bootstrap;

namespace RiseOn.Iap.Tests {
    internal sealed class BootTests {
        [Test] public void GeneratedCatalogReturnsTheSdkStepInstance() {
            var catalog = typeof(BootCatalog).GetField("editor", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null) as System.Collections.IDictionary;
            var found = false;
            foreach (var entry in catalog.Values) {
                var factory = entry.GetType().GetField("factory", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(entry) as System.Func<BootStep>;
                var step = factory();
                if (step.GetType() != IapSdk.Boot.GetType()) continue;
                Assert.That(step, Is.SameAs(IapSdk.Boot), "Requires edges must reference the registered instance.");
                found = true;
            }
            Assert.That(found, Is.True, "The production catalog must include this pack step.");
        }

        [SetUp] public void SetUp() { IapSdk.ResetStatics(); }
        [TearDown] public void TearDown() { IapSdk.ResetStatics(); }
        [Test] public void CatalogReadsBeforeBootThrow() {
            Assert.Throws<InvalidOperationException>(() => IapSdk.Product(default));
            Assert.Throws<InvalidOperationException>(() => IapSdk.Owns(default));
        }
        [Test] public async Task CallsBeforeReadyWaitAndCancelingEndsOnlyTheWait() {
            using var source = new CancellationTokenSource();
            var purchase = IapSdk.PurchaseAsync(default, source.Token).AsTask();
            var restore = IapSdk.RestoreAsync(source.Token).AsTask();
            Assert.That(purchase.IsCompleted || restore.IsCompleted, Is.False);
            source.Cancel();
            foreach (var waiting in new Task[] { purchase, restore }) {
                Exception error = null;
                try { await waiting; } catch (Exception caught) { error = caught; }
                Assert.That(error, Is.InstanceOf<OperationCanceledException>());
            }
        }
        [Test] public async Task CanceledConnectKeepsTheApiUninitialized() {
            var result = await IapSdk.Boot.ExecuteAsync(null, new CancellationToken(true));
            Assert.That(result.Outcome, Is.EqualTo(BootOutcome.Canceled));
            Assert.That(IapSdk.IsReady, Is.False);
        }
        [Test] public void DefaultsToBackground() { Assert.That(IapSdk.Boot.CreateDefaults().Background, Is.True); }
    }
}