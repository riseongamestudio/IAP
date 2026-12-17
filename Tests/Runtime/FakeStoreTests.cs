using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Purchasing;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace RiseOn.Iap.Tests {
    // Exercise a real registered input module without relying on the consumer's input backend.
    public sealed class StoreInputProbe : BaseInputModule {
        public override void Process() { }
    }

    internal sealed class FakeStoreTests {
        private readonly ProductMetadata product = new("$1.99", "Test product", "Test description", "USD", 1.99m);

        private HashSet<ulong> existingEvents;
        private HashSet<ulong> existingSheets;

#if UNITY_6000_7_OR_NEWER
        private static ulong EntityKey(Object value) => UnityEngine.EntityId.ToULong(value.GetEntityId());
#else
        private static ulong EntityKey(Object value) => unchecked((uint)value.GetInstanceID());
#endif

        [UnitySetUp]
        public IEnumerator PreserveGameObjects() {
            yield return null;
            existingEvents = Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Select(EntityKey).ToHashSet();
            existingSheets = Object.FindObjectsByType<IapFakeStoreSheet>(FindObjectsSortMode.None).Select(EntityKey).ToHashSet();
        }

        [UnityTearDown]
        public IEnumerator Cleanup() {
            Time.timeScale = 1;
            IapFakeStoreSheet.ScreenSize = null;
            foreach (var sheet in Object.FindObjectsByType<IapFakeStoreSheet>(FindObjectsSortMode.None).Where(value => !existingSheets.Contains(EntityKey(value)))) Object.Destroy(sheet.gameObject);
            foreach (var events in Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Where(value => !existingEvents.Contains(EntityKey(value)))) Object.Destroy(events.gameObject);
            yield return null;
        }

        [Test]
        public void SettingsDefaultAndSerializedOrder() {
            var settings = ScriptableObject.CreateInstance<IapSettings>();
            try {
                Assert.That(settings.fakeStoreSortingOrder, Is.EqualTo(32000));
                JsonUtility.FromJsonOverwrite("{\"fakeStoreSortingOrder\":27001}", settings);
                Assert.That(settings.fakeStoreSortingOrder, Is.EqualTo(27001));
            } finally {
                Object.DestroyImmediate(settings);
            }
        }

        [UnityTest]
        public IEnumerator BothStoresAndThemesUseIndependentPanels() {
            foreach (var apple in new[] { false, true }) {
                foreach (var dark in new[] { false, true }) {
                    var eventsBefore = Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Select(EntityKey).ToArray();
                    var canvasesBefore = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Select(EntityKey).ToArray();
                    IapFakeStoreSheet.Show(product, IapProductType.Subscription, new IapFakeStoreSheet.Look(apple, dark), 27001, _ => { });
                    yield return null;
                    var document = Object.FindAnyObjectByType<IapFakeStoreSheet>().GetComponent<UIDocument>();
                    Assert.That(document.panelSettings.sortingOrder, Is.EqualTo(27001));
                    Assert.That(document.rootVisualElement.ClassListContains(dark ? "iap-dark" : "iap-light"), Is.True);
                    Assert.That(document.rootVisualElement.Q<Button>("Buy").text, Is.EqualTo("Subscribe"));
                    Assert.That(Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Select(EntityKey), Is.EquivalentTo(eventsBefore));
                    Assert.That(Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Select(EntityKey), Is.EquivalentTo(canvasesBefore));
                    Object.Destroy(document.gameObject);
                    yield return null;
                }
            }
        }

        [UnityTest]
        public IEnumerator PlayCardsPreserveAllOutcomesWhileTimeIsPaused() {
            var expected = new[] { IapFakeStoreSheet.Answer.Buy, IapFakeStoreSheet.Answer.Decline, IapFakeStoreSheet.Answer.ApproveLater, IapFakeStoreSheet.Answer.DeclineLater };
            Time.timeScale = 0;
            for (var i = 0; i < expected.Length; i++) {
                IapFakeStoreSheet.Answer? answer = null;
                var count = 0;
                IapFakeStoreSheet.Show(product, IapProductType.Consumable, new IapFakeStoreSheet.Look(false, false), 32000, value => { answer = value; count++; });
                yield return new WaitForSecondsRealtime(0.1f);
                var document = Object.FindAnyObjectByType<IapFakeStoreSheet>().GetComponent<UIDocument>();
                var root = document.rootVisualElement;
                Submit(root.Q<Button>("Payment Method"));
                yield return new WaitForSecondsRealtime(0.3f);
                Submit(root.Q<Button>("Card" + i));
                yield return new WaitForSecondsRealtime(0.3f);
                Assert.That(root.Q<Label>("Payment Caption").text, Does.Contain(i == 0 ? "always approves" : i == 1 ? "always declines" : i == 2 ? "approves after" : "declines after"));
                Submit(root.Q<Button>("Buy"));
                Assert.That(answer, Is.Null);
                Assert.That(root.Q("Result"), Is.Not.Null);
                using (var click = ClickEvent.GetPooled()) { click.target = root.Q("Dim"); root.Q("Dim").SendEvent(click); }
                Assert.That(answer, Is.Null, "The result must finish before outside cancellation can take effect.");
                yield return new WaitForSecondsRealtime(2.4f);
                Assert.That(answer, Is.EqualTo(expected[i]));
                Assert.That(count, Is.EqualTo(1));
                Assert.That(document == null, Is.True);
            }
        }

        [UnityTest]
        public IEnumerator CancelDuplicateAndDestroyAnswerExactlyOnce() {
            var count = 0;
            IapFakeStoreSheet.Show(product, IapProductType.Consumable, 32000, value => { Assert.That(value, Is.EqualTo(IapFakeStoreSheet.Answer.Cancel)); count++; });
            yield return null;
            LogAssert.Expect(LogType.Warning, "IapFakeStore: a purchase sheet is open already, so this one ends as canceled");
            var duplicate = 0;
            IapFakeStoreSheet.Show(product, IapProductType.Consumable, 32000, value => { Assert.That(value, Is.EqualTo(IapFakeStoreSheet.Answer.Cancel)); duplicate++; });
            Assert.That(duplicate, Is.EqualTo(1));
            var first = Object.FindAnyObjectByType<IapFakeStoreSheet>().GetComponent<UIDocument>();
            using (var cancel = NavigationCancelEvent.GetPooled()) { cancel.target = first.rootVisualElement; first.rootVisualElement.SendEvent(cancel); }
            Assert.That(count, Is.EqualTo(1));
            var secondCount = 0;
            IapFakeStoreSheet.Show(product, IapProductType.Consumable, 32000, _ => secondCount++);
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.That(first == null, Is.True);
            Assert.That(Object.FindObjectsByType<IapFakeStoreSheet>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Object.Destroy(Object.FindAnyObjectByType<IapFakeStoreSheet>().gameObject);
            yield return null;
            Assert.That(count, Is.EqualTo(1));
            Assert.That(secondCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator AppleTestingActionsPreserveOutcomes() {
            var labels = new[] { "Decline", "Ask to Buy: yes", "Ask to Buy: no", "Buy" };
            var expected = new[] { IapFakeStoreSheet.Answer.Decline, IapFakeStoreSheet.Answer.ApproveLater, IapFakeStoreSheet.Answer.DeclineLater, IapFakeStoreSheet.Answer.Buy };
            for (var i = 0; i < labels.Length; i++) {
                IapFakeStoreSheet.Answer? answer = null;
                IapFakeStoreSheet.Show(product, IapProductType.NonConsumable, new IapFakeStoreSheet.Look(true, true), 32000, value => answer = value);
                yield return null;
                var root = Object.FindAnyObjectByType<IapFakeStoreSheet>().GetComponent<UIDocument>().rootVisualElement;
                var button = root.Query<Button>().Where(value => value.text == labels[i]).First();
                Assert.That(button, Is.Not.Null);
                Submit(button);
                yield return new WaitForSecondsRealtime(2.4f);
                Assert.That(answer, Is.EqualTo(expected[i]));
            }
        }

        [UnityTest]
        public IEnumerator ExistingEventSystemIsNeverCreatedOrRepaired() {
            foreach (var valid in new[] { true, false }) {
                var eventsBefore = Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Select(EntityKey).ToArray();
                var events = new GameObject("Game input", typeof(EventSystem));
                var module = valid ? events.AddComponent<StoreInputProbe>() : null;
                IapFakeStoreSheet.Show(product, IapProductType.Consumable, 32000, _ => { });
                yield return null;
                Assert.That(Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Select(EntityKey), Is.EquivalentTo(eventsBefore.Concat(new[] { EntityKey(events.GetComponent<EventSystem>()) })));
                Assert.That(events.GetComponents<BaseInputModule>().Length, Is.EqualTo(valid ? 1 : 0));
                if (valid) Assert.That(events.GetComponent<BaseInputModule>(), Is.SameAs(module));
                Object.Destroy(Object.FindAnyObjectByType<IapFakeStoreSheet>().gameObject);
                Object.Destroy(events);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator SheetSurvivesSceneChangeAndReleasesPanel() {
            IapFakeStoreSheet.Show(product, IapProductType.Consumable, 32000, _ => { });
            yield return null;
            var document = Object.FindAnyObjectByType<IapFakeStoreSheet>().GetComponent<UIDocument>();
            var panel = document.panelSettings;
            var previous = SceneManager.GetActiveScene();
            var next = SceneManager.CreateScene("IapUiTest");
            SceneManager.SetActiveScene(next);
            Assert.That(document != null, Is.True);
            Assert.That(document.gameObject.scene.name, Is.EqualTo("DontDestroyOnLoad"));
            SceneManager.SetActiveScene(previous);
            yield return SceneManager.UnloadSceneAsync(next);
            Object.Destroy(document.gameObject);
            yield return null;
            yield return null;
            Assert.That(panel == null, Is.True);
        }

        [UnityTest]
        public IEnumerator ThemeRefreshUpdatesOpenSheet() {
            var current = IapFakeStoreSheet.Look.Current;
            IapFakeStoreSheet.Show(product, IapProductType.Consumable, new IapFakeStoreSheet.Look(false, !current.Dark), 32000, _ => { }, true);
            yield return null;
            var root = Object.FindAnyObjectByType<IapFakeStoreSheet>().GetComponent<UIDocument>().rootVisualElement;
            Assert.That(root.ClassListContains(current.Dark ? "iap-dark" : "iap-light"), Is.True);
        }

        [UnityTest]
        public IEnumerator PaymentPagesFadeWithoutReplacingSharedElements() {
            Time.timeScale = 0;
            IapFakeStoreSheet.Show(product, IapProductType.Consumable, new IapFakeStoreSheet.Look(false, false), 32000, _ => { });
            yield return new WaitForSecondsRealtime(0.35f);
            var document = Object.FindAnyObjectByType<IapFakeStoreSheet>().GetComponent<UIDocument>();
            var root = document.rootVisualElement;
            var panel = document.panelSettings;
            var sheet = root.Q("Sheet");
            var shade = root.Q("Dim");
            var pages = root.Q("Pages");
            var purchase = root.Q("Purchase");
            var methods = root.Q("Payment Methods");
            var method = root.Q<Button>("Payment Method");
            var buy = root.Q<Button>("Buy");

            Submit(method);
            Assert.That(purchase.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(methods.style.display.value, Is.EqualTo(DisplayStyle.None));
            // Submits during a transition cannot purchase or change the destination.
            Submit(buy);
            Assert.That(root.Q("Result"), Is.Null);
            yield return CheckFade(purchase, methods);
            Submit(root.Q<Button>("Card3"));
            yield return CheckFade(methods, purchase);
            Assert.That(root.Q<Button>("Payment Method"), Is.SameAs(method));
            Assert.That(method.Q<Label>("Payment Caption").text, Does.Contain("declines after"));
            Assert.That(root.Q<Button>("Buy"), Is.SameAs(buy));
            Assert.That(root.focusController.focusedElement, Is.SameAs(method));
            Submit(method);
            yield return CheckFade(purchase, methods);
            Assert.That(root.Q<Button>("Card3").Q<IapStoreIcon>("Selected").style.visibility.value, Is.EqualTo(Visibility.Visible));
            Submit(methods.Q<Button>());
            yield return CheckFade(methods, purchase);
            Assert.That(root.Q("Sheet"), Is.SameAs(sheet));
            Assert.That(root.Q("Dim"), Is.SameAs(shade));
            Assert.That(root.Q("Pages"), Is.SameAs(pages));
            Assert.That(document.panelSettings, Is.SameAs(panel));
        }

        [UnityTest]
        public IEnumerator ResultsFadeWhilePausedAndKeepCallbackTiming() {
            Time.timeScale = 0;
            foreach (var apple in new[] { false, true }) {
                var count = 0;
                var started = 0f;
                var elapsed = 0f;
                IapFakeStoreSheet.Show(product, IapProductType.Consumable, new IapFakeStoreSheet.Look(apple, true), 32000, value => {
                    Assert.That(value, Is.EqualTo(IapFakeStoreSheet.Answer.Buy));
                    elapsed = Time.realtimeSinceStartup - started;
                    count++;
                });
                yield return new WaitForSecondsRealtime(0.35f);
                var document = Object.FindAnyObjectByType<IapFakeStoreSheet>().GetComponent<UIDocument>();
                var root = document.rootVisualElement;
                var purchase = root.Q("Purchase");
                var strip = root.Q("Fake Store");
                started = Time.realtimeSinceStartup;
                Submit(root.Q<Button>("Buy"));
                var result = root.Q("Result");
                Assert.That(purchase.style.display.value, Is.EqualTo(DisplayStyle.Flex));
                if (strip != null) Assert.That(strip.style.display.value, Is.EqualTo(DisplayStyle.Flex));
                yield return CheckFade(purchase, result);
                if (strip != null) Assert.That(strip.style.display.value, Is.EqualTo(DisplayStyle.None));
                Assert.That(root.focusController.focusedElement, Is.SameAs(result));
                Assert.That(count, Is.Zero);
                yield return new WaitUntil(() => count > 0);
                Assert.That(document != null, Is.True, "The callback begins closing before the panel is destroyed.");
                Assert.That(elapsed, Is.InRange(1.3f, 1.6f));
                yield return new WaitForSecondsRealtime(0.3f);
                Assert.That(count, Is.EqualTo(1));
                Assert.That(document == null, Is.True);
            }
        }

        [UnityTest]
        public IEnumerator CancelDuringPageFadeAnswersOnceAndReleasesPanel() {
            var count = 0;
            IapFakeStoreSheet.Show(product, IapProductType.Consumable, new IapFakeStoreSheet.Look(false, false), 32000, value => {
                Assert.That(value, Is.EqualTo(IapFakeStoreSheet.Answer.Cancel));
                count++;
            });
            yield return new WaitForSecondsRealtime(0.35f);
            var document = Object.FindAnyObjectByType<IapFakeStoreSheet>().GetComponent<UIDocument>();
            var panel = document.panelSettings;
            Submit(document.rootVisualElement.Q<Button>("Payment Method"));
            Assert.That(document.rootVisualElement.focusController.focusedElement, Is.SameAs(document.rootVisualElement));
            using (var cancel = NavigationCancelEvent.GetPooled()) { cancel.target = document.rootVisualElement; document.rootVisualElement.SendEvent(cancel); }
            Assert.That(count, Is.EqualTo(1));
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.That(document == null, Is.True);
            Assert.That(panel == null, Is.True);
            Assert.That(count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator NavigationAndTabWrapAndSkipUnavailableControls() {
            IapFakeStoreSheet.ScreenSize = new Vector2(400, 720);
            IapFakeStoreSheet.Show(product, IapProductType.Consumable, new IapFakeStoreSheet.Look(false, false), 32000, _ => { });
            yield return new WaitForSecondsRealtime(0.35f);
            var root = Object.FindAnyObjectByType<IapFakeStoreSheet>().GetComponent<UIDocument>().rootVisualElement;
            var method = root.Q<Button>("Payment Method");
            var buy = root.Q<Button>("Buy");
            var propagated = 0;
            root.parent.RegisterCallback<NavigationMoveEvent>(_ => propagated++);
            root.parent.RegisterCallback<KeyDownEvent>(_ => propagated++);
            root.Focus();
            Move(root, Vector2.down);
            Assert.That(root.focusController.focusedElement, Is.SameAs(method));
            Move(root, Vector2.down);
            Assert.That(root.focusController.focusedElement, Is.SameAs(buy));
            Move(root, Vector2.down);
            Assert.That(root.focusController.focusedElement, Is.SameAs(method));
            Move(root, Vector2.up);
            Assert.That(root.focusController.focusedElement, Is.SameAs(buy));
            Tab(root, true);
            Assert.That(root.focusController.focusedElement, Is.SameAs(method));
            Tab(root, false);
            Assert.That(root.focusController.focusedElement, Is.SameAs(buy));
            Assert.That(propagated, Is.Zero);

            buy.SetEnabled(false);
            method.Focus();
            Move(root, Vector2.down);
            Assert.That(root.focusController.focusedElement, Is.SameAs(method));
            buy.SetEnabled(true);
            buy.style.visibility = Visibility.Hidden;
            yield return null;
            Tab(root, false);
            Assert.That(root.focusController.focusedElement, Is.SameAs(method));
            buy.style.visibility = Visibility.Visible;
            buy.style.display = DisplayStyle.None;
            yield return null;
            Move(root, Vector2.down);
            Assert.That(root.focusController.focusedElement, Is.SameAs(method));
            buy.style.display = DisplayStyle.Flex;

            Submit(method);
            yield return new WaitForSecondsRealtime(0.35f);
            var first = root.Q("Payment Methods").Q<Button>();
            var last = root.Q<Button>("Card3");
            first.Focus();
            Tab(root, true);
            Assert.That(root.focusController.focusedElement, Is.SameAs(last));
            Move(root, Vector2.down);
            Assert.That(root.focusController.focusedElement, Is.SameAs(first));
            root.Q("Payment Methods").style.display = DisplayStyle.None;
            yield return null;
            root.Focus();
            Move(root, Vector2.down);
            Tab(root, false);
            Assert.That(root.focusController.focusedElement, Is.SameAs(root));
        }

        [UnityTest]
        public IEnumerator NavigationKeepsTransitionResultAndClosingFocusAndAnswersOnce() {
            var count = 0;
            IapFakeStoreSheet.ScreenSize = new Vector2(400, 720);
            IapFakeStoreSheet.Show(product, IapProductType.Consumable, new IapFakeStoreSheet.Look(false, false), 32000, value => {
                Assert.That(value, Is.EqualTo(IapFakeStoreSheet.Answer.Buy));
                count++;
            });
            yield return new WaitForSecondsRealtime(0.35f);
            var document = Object.FindAnyObjectByType<IapFakeStoreSheet>().GetComponent<UIDocument>();
            var root = document.rootVisualElement;
            Submit(root.Q<Button>("Payment Method"));
            Move(root, Vector2.down);
            Tab(root, true);
            Assert.That(root.focusController.focusedElement, Is.SameAs(root));
            yield return new WaitForSecondsRealtime(0.35f);
            Submit(root.Q<Button>("Card0"));
            yield return new WaitForSecondsRealtime(0.35f);
            Submit(root.Q<Button>("Buy"));
            yield return new WaitForSecondsRealtime(0.35f);
            var result = root.Q("Result");
            Move(root, Vector2.up);
            Tab(root, false);
            Assert.That(root.focusController.focusedElement, Is.SameAs(result));
            Assert.That(count, Is.Zero);
            yield return new WaitUntil(() => count > 0);
            Assert.That(root.Q("Sheet").enabledInHierarchy, Is.False);
            var closingFocus = root.focusController.focusedElement;
            Move(root, Vector2.down);
            Tab(root, true);
            Assert.That(root.focusController.focusedElement, Is.SameAs(closingFocus));
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.That(count, Is.EqualTo(1));
            Assert.That(document == null, Is.True);
        }

        private static void Move(VisualElement root, Vector2 direction) {
            using var move = NavigationMoveEvent.GetPooled(direction);
            move.target = root.focusController.focusedElement as VisualElement ?? root;
            root.SendEvent(move);
        }

        private static void Tab(VisualElement root, bool backward) {
            using var tab = KeyDownEvent.GetPooled(new Event {
                type = EventType.KeyDown, keyCode = KeyCode.Tab,
                modifiers = backward ? EventModifiers.Shift : EventModifiers.None
            });
            tab.target = root.focusController.focusedElement as VisualElement ?? root;
            root.SendEvent(tab);
        }

        [UnityTest]
        public IEnumerator PaymentPageFadeKeepsItsCurveAndHandlesAFrameLongerThanTheTransition() {
            Time.timeScale = 0;
            IapFakeStoreSheet.Show(product, IapProductType.Consumable, new IapFakeStoreSheet.Look(false, false), 32000, _ => { });
            yield return new WaitForSecondsRealtime(0.35f);
            var context = Object.FindAnyObjectByType<IapFakeStoreSheet>();
            context.enabled = false;
            var root = context.GetComponent<UIDocument>().rootVisualElement;
            var purchase = root.Q("Purchase");
            var methods = root.Q("Payment Methods");
            Submit(root.Q<Button>("Payment Method"));
            context.UpdatePage(0.06f);
            Assert.That(purchase.style.opacity.value, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(methods.style.display.value, Is.EqualTo(DisplayStyle.None));
            context.UpdatePage(0.06f);
            Assert.That(purchase.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(methods.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(methods.style.opacity.value, Is.EqualTo(0).Within(0.001f));
            context.UpdatePage(0.06f);
            Assert.That(methods.style.opacity.value, Is.EqualTo(0.5f).Within(0.001f));
            context.UpdatePage(0.061f);
            Assert.That(methods.style.opacity.value, Is.EqualTo(1));
            Submit(methods.Q<Button>());
            context.UpdatePage(0.5f);
            Assert.That(methods.style.opacity.value, Is.EqualTo(0));
            Assert.That(methods.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(purchase.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(purchase.style.opacity.value, Is.EqualTo(1));
            Assert.That(root.focusController.focusedElement, Is.SameAs(root.Q<Button>("Payment Method")));
        }

        private static IEnumerator CheckFade(VisualElement outgoing, VisualElement incoming) {
            var elapsed = 0f;
            var deadline = Time.realtimeSinceStartup + 5;
            var trace = new System.Text.StringBuilder();
            while (true) {
                trace.AppendLine($"frame={Time.frameCount} delta={Time.unscaledDeltaTime:R} elapsed={elapsed:R} out={outgoing.style.display.value}/{outgoing.style.opacity.value:R} in={incoming.style.display.value}/{incoming.style.opacity.value:R}");
                var message = trace.ToString();
                var opacity = outgoing.style.opacity.keyword is StyleKeyword.Null ? outgoing.resolvedStyle.opacity : outgoing.style.opacity.value;
                if (elapsed < 0.12f) {
                    Assert.That(outgoing.style.display.value, Is.EqualTo(DisplayStyle.Flex), message);
                    Assert.That(incoming.style.display.value, Is.EqualTo(DisplayStyle.None), message);
                    Assert.That(opacity, Is.EqualTo(1 - elapsed / 0.12f).Within(0.001f), message);
                } else {
                    Assert.That(outgoing.style.display.value, Is.EqualTo(DisplayStyle.None), message);
                    Assert.That(outgoing.style.opacity.value, Is.EqualTo(0), message);
                    Assert.That(incoming.style.display.value, Is.EqualTo(DisplayStyle.Flex), message);
                    Assert.That(incoming.style.opacity.value, Is.EqualTo(Mathf.Clamp01((elapsed - 0.12f) / 0.12f)).Within(0.001f), message);
                }
                if (elapsed >= 0.24f) break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "No completed transition. " + message);
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
            TestContext.WriteLine(trace.ToString());
        }

        private static void Submit(Button button) {
            Assert.That(button, Is.Not.Null);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }
    }
}