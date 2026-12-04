using NUnit.Framework;
using UnityEngine;

namespace RiseOn.Iap.Tests {
    internal sealed class SettingsTests {
        [Test]
        public void ExistingCatalogWithoutOrderUsesDefault() {
            var settings = ScriptableObject.CreateInstance<IapSettings>();
            try {
                JsonUtility.FromJsonOverwrite("{\"fakeStore\":true,\"products\":[]}", settings);
                Assert.That(settings.fakeStoreSortingOrder, Is.EqualTo(32000));
                Assert.That(settings.FakeStore, Is.True);
            } finally { Object.DestroyImmediate(settings); }
        }

        [TestCase(-1)]
        [TestCase(27001)]
        [TestCase(40000)]
        public void CustomOrderRoundTripsWithoutBandClamping(int order) {
            var settings = ScriptableObject.CreateInstance<IapSettings>();
            var restored = ScriptableObject.CreateInstance<IapSettings>();
            try {
                settings.fakeStoreSortingOrder = order;
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(settings), restored);
                Assert.That(restored.fakeStoreSortingOrder, Is.EqualTo(order));
            } finally {
                Object.DestroyImmediate(settings);
                Object.DestroyImmediate(restored);
            }
        }
    }
}