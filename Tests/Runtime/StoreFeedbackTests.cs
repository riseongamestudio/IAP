#pragma warning disable ROIAP001
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Purchasing;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace RiseOn.Iap.Tests {
    [UnityPlatform(RuntimePlatform.WindowsEditor, RuntimePlatform.OSXEditor, RuntimePlatform.LinuxEditor)]
    internal sealed class StoreFeedbackTests {
        private readonly ProductMetadata product = new("$1.99", "Feedback test", "", "USD", 1.99m);

        [UnityTearDown]
        public IEnumerator Cleanup() {
            AudioListener.volume = 1;
            AudioListener.pause = false;
            Time.timeScale = 1;
            foreach (var sheet in Object.FindObjectsByType<IapFakeStoreSheet>(FindObjectsSortMode.None)) Object.Destroy(sheet.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FirstResultUsesItsStoreCueWhenResultPageChangesEvenWhenGameIsMutedAndPaused() {
            AudioListener.volume = 0;
            AudioListener.pause = true;
            Time.timeScale = 0;
            foreach (var apple in new[] { false, true }) {
                foreach (var decline in new[] { false, true }) {
                    IapFakeStoreSheet.Show(product, IapProductType.Consumable, new IapFakeStoreSheet.Look(apple, false), 32000, _ => { });
                    yield return null;
                    var host = Object.FindAnyObjectByType<IapFakeStoreSheet>();
                    var audio = host.GetComponent<AudioSource>();
                    var root = host.GetComponent<UIDocument>().rootVisualElement;
                    Assert.That(audio.ignoreListenerVolume && audio.ignoreListenerPause, Is.True);
                    Assert.That(audio.outputAudioMixerGroup, Is.Null);
                    Assert.That(audio.clip, Is.Null, "Opening the sheet must only prepare feedback.");
                    if (decline && !apple) {
                        Submit(root.Q<Button>("Payment Method"));
                        yield return new WaitForSecondsRealtime(.3f);
                        Submit(root.Q<Button>("Card1"));
                        yield return new WaitForSecondsRealtime(.3f);
                    }
                    var button = decline && apple ? root.Query<Button>().Where(value => value.text == "Decline").First() : root.Q<Button>("Buy");
                    Submit(button);
                    var result = root.Q("Result");
                    Assert.That(result.style.display.value, Is.EqualTo(DisplayStyle.None));
                    Assert.That(audio.clip ? audio.clip.name : "", Is.EqualTo(apple ? "" : "IapPlayTap"));
                    var limit = Time.realtimeSinceStartup + 2;
                    while (result.style.display.value is DisplayStyle.None && Time.realtimeSinceStartup < limit) {
                        Assert.That(audio.clip ? audio.clip.name : "", Is.EqualTo(apple ? "" : "IapPlayTap"));
                        yield return null;
                    }
                    Assert.That(result.style.display.value, Is.EqualTo(DisplayStyle.Flex));
                    Assert.That(audio.clip.name, Is.EqualTo($"Iap{(apple ? "Apple" : "Play")}{(decline ? "Error" : "Success")}"));
                    Assert.That(audio.isPlaying, Is.True, "The first result must play despite game listener mute/pause.");
                    var clip = audio.clip;
                    Submit(button);
                    yield return new WaitForSecondsRealtime(.4f);
                    Assert.That(audio.clip, Is.SameAs(clip));
                    Assert.That(audio.isPlaying, Is.False, "Disabled controls and page fading must not replay feedback.");
                    typeof(IapFakeStoreSheet).GetMethod("Build", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(host, null);
                    Assert.That(audio.clip, Is.SameAs(clip));
                    Assert.That(audio.isPlaying, Is.False, "Rebuilding a result for a theme change must not replay feedback.");
                    Object.Destroy(host.gameObject);
                    yield return null;
                    yield return null;
                    Assert.That(clip == null, Is.True, "Sheet disposal must release generated clips.");
                }
            }
        }

        [UnityTest]
        public IEnumerator PendingAndCancelNeverPlaySuccessOrError() {
            foreach (var apple in new[] { false, true }) {
                foreach (var approve in new[] { false, true }) {
                    IapFakeStoreSheet.Answer? answer = null;
                    IapFakeStoreSheet.Show(product, IapProductType.Consumable, new IapFakeStoreSheet.Look(apple, true), 32000, value => answer = value);
                    yield return null;
                    var host = Object.FindAnyObjectByType<IapFakeStoreSheet>();
                    var audio = host.GetComponent<AudioSource>();
                    var root = host.GetComponent<UIDocument>().rootVisualElement;
                    if (apple) Submit(root.Query<Button>().Where(value => value.text == (approve ? "Ask to Buy: yes" : "Ask to Buy: no")).First());
                    else {
                        Submit(root.Q<Button>("Payment Method"));
                        yield return new WaitForSecondsRealtime(.3f);
                        Submit(root.Q<Button>(approve ? "Card2" : "Card3"));
                        yield return new WaitForSecondsRealtime(.3f);
                        Submit(root.Q<Button>("Buy"));
                    }
                    var limit = Time.realtimeSinceStartup + 4;
                    while (host != null && Time.realtimeSinceStartup < limit) {
                        Assert.That(audio.clip ? audio.clip.name : "", Is.EqualTo(apple ? "" : "IapPlayTap"));
                        yield return null;
                    }
                    Assert.That(host == null, Is.True);
                    Assert.That(answer, Is.EqualTo(approve ? IapFakeStoreSheet.Answer.ApproveLater : IapFakeStoreSheet.Answer.DeclineLater));
                }
                IapFakeStoreSheet.Show(product, IapProductType.Consumable, new IapFakeStoreSheet.Look(apple, true), 32000, _ => { });
                yield return null;
                var cancelHost = Object.FindAnyObjectByType<IapFakeStoreSheet>();
                var cancelAudio = cancelHost.GetComponent<AudioSource>();
                var cancelRoot = cancelHost.GetComponent<UIDocument>().rootVisualElement;
                using (var cancel = NavigationCancelEvent.GetPooled()) { cancel.target = cancelRoot; cancelRoot.SendEvent(cancel); }
                Assert.That(cancelAudio.clip, Is.Null);
                yield return new WaitForSecondsRealtime(.3f);
                Assert.That(cancelHost == null, Is.True);
            }
        }

        [UnityTest]
        public IEnumerator DelayedApprovalAndDeclineDoNotReopenSheetOrCreateFeedbackAfterDismissal() {
            Time.timeScale = 0;
            foreach (var approved in new[] { true, false }) {
                var settings = ScriptableObject.CreateInstance<IapSettings>();
                var store = new IapFakeStore(settings);
                var callback = new PurchaseCallback();
                store.SetPurchaseCallback(callback);
                var definition = new ProductDefinition("feedback", "feedback", ProductType.Consumable);
                var item = (Product)System.Activator.CreateInstance(typeof(Product), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { definition, product, true }, null);
                store.Purchase(new Cart(new CartItem(item)));
                yield return null;
                var host = Object.FindAnyObjectByType<IapFakeStoreSheet>();
                var root = host.GetComponent<UIDocument>().rootVisualElement;
                if (IapFakeStoreSheet.Look.Current.Apple) Submit(root.Query<Button>().Where(value => value.text == (approved ? "Ask to Buy: yes" : "Ask to Buy: no")).First());
                else {
                    Submit(root.Q<Button>("Payment Method"));
                    yield return new WaitForSecondsRealtime(.3f);
                    Submit(root.Q<Button>(approved ? "Card2" : "Card3"));
                    yield return new WaitForSecondsRealtime(.3f);
                    Submit(root.Q<Button>("Buy"));
                }
                var limit = Time.realtimeSinceStartup + 4;
                while (host != null && Time.realtimeSinceStartup < limit) yield return null;
                Assert.That(host == null, Is.True);
                Assert.That(callback.deferred, Is.EqualTo(1));
                Assert.That(callback.succeeded + callback.failed, Is.Zero);
                limit = Time.realtimeSinceStartup + 10;
                while (callback.succeeded + callback.failed is 0 && Time.realtimeSinceStartup < limit) {
                    Assert.That(Object.FindObjectsByType<IapFakeStoreSheet>(FindObjectsSortMode.None), Is.Empty);
                    yield return null;
                }
                Assert.That(callback.succeeded, Is.EqualTo(approved ? 1 : 0));
                Assert.That(callback.failed, Is.EqualTo(approved ? 0 : 1));
                Assert.That(Object.FindObjectsByType<IapFakeStoreSheet>(FindObjectsSortMode.None), Is.Empty);
                Object.Destroy(settings);
            }
        }

        private sealed class PurchaseCallback : IStorePurchaseCallback {
            public int deferred, succeeded, failed;
            public void OnPurchaseSucceeded(PendingOrder order) { succeeded++; }
            public void OnPurchaseFailed(FailedOrder order) { failed++; }
            public void OnPurchaseDeferred(DeferredOrder order) { deferred++; }
        }

        private static void Submit(Button button) {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }
    }
}