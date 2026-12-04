using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Purchasing;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace RiseOn.Iap.Tests {
    internal sealed class FakeStoreTests {
        private readonly ProductMetadata product = new("$1.99", "Test product", "Test description", "USD", 1.99m);

        [UnityTearDown]
        public IEnumerator Cleanup() {
            Time.timeScale = 1;
            IapFakeStoreSheet.ScreenSize = null;
            foreach (var sheet in Object.FindObjectsByType<IapFakeStoreSheet>(FindObjectsSortMode.None)) Object.Destroy(sheet.gameObject);
            foreach (var events in Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None)) Object.Destroy(events.gameObject);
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
                    IapFakeStoreSheet.Show(product, IapProductType.Subscription, new IapFakeStoreSheet.Look(apple, dark), 27001, _ => { });
                    yield return null;
                    var document = Object.FindAnyObjectByType<IapFakeStoreSheet>().GetComponent<UIDocument>();
                    Assert.That(document.panelSettings.sortingOrder, Is.EqualTo(27001));
                    Assert.That(document.rootVisualElement.ClassListContains(dark ? "iap-dark" : "iap-light"), Is.True);
                    Assert.That(document.rootVisualElement.Q<Button>("Buy").text, Is.EqualTo("Subscribe"));
                    Assert.That(Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None), Is.Empty);
                    Assert.That(Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None), Is.Empty);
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
                yield return null;
                Submit(root.Q<Button>("Card" + i));
                yield return null;
                Assert.That(root.Q<Button>("Payment Method").text, Does.Contain(i == 0 ? "always approves" : i == 1 ? "always declines" : i == 2 ? "approves after" : "declines after"));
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
            using (var cancel = NavigationCancelEvent.GetPooled()) first.rootVisualElement.SendEvent(cancel);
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
                var events = new GameObject("Game input", typeof(EventSystem));
                if (valid) events.AddComponent<StandaloneInputModule>();
                IapFakeStoreSheet.Show(product, IapProductType.Consumable, 32000, _ => { });
                yield return null;
                Assert.That(Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
                Assert.That(events.GetComponents<BaseInputModule>().Length, Is.EqualTo(valid ? 1 : 0));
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

        private static void Submit(Button button) {
            Assert.That(button, Is.Not.Null);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }
    }
}