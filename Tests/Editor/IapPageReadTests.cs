using System.Linq;
using NUnit.Framework;
using RiseOn.Iap.Editor;
using UnityEngine;

namespace RiseOn.Iap.Tests {
    internal sealed class IapPageReadTests {
        [Test]
        public void ExistingReflectionEntryPointsStayUnambiguous() {
            foreach (var name in new[] { "Snapshot", "RevertProblem", "Renames" })
                Assert.That(typeof(IapProductsFile).GetMethod(name, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic), Is.Not.Null, name);
        }
        [TestCase("empty")] [TestCase("valid")] [TestCase("invalid")] [TestCase("duplicate")] [TestCase("renamed")]
        public void PageSnapshotMatchesFreshExistingDecisionsWithoutWriting(string kind) {
            var settings = ScriptableObject.CreateInstance<IapSettings>();
            try {
                if (kind != "empty") settings.products.Add(new IapSettings.Entry(1, kind == "invalid" ? "BAD ID" : kind == "renamed" ? "test_renamed" : "test_item", IapProductType.Consumable, 0.99f));
                if (kind == "duplicate") settings.products.Add(new IapSettings.Entry(1, "test_item", IapProductType.Consumable, 0.99f));
                var before = JsonUtility.ToJson(settings);
                var actual = IapProductsFile.ReadPage(settings);
                Assert.That(actual.Pending, Is.EqualTo(IapProductsFile.IsPending(settings)));
                Assert.That(actual.CanApply, Is.EqualTo(IapProductsFile.CanApply(settings)));
                Assert.That(actual.RevertProblem, Is.EqualTo(IapProductsFile.RevertProblem()));
                if (actual.Pending) Assert.That(actual.Renames, Is.EqualTo(IapProductsFile.Renames(settings)));
                if (actual.Pending && actual.CanApply && actual.Renames.Count > 0)
                    Assert.That(actual.Revision, Is.EqualTo(IapProductsFile.Revision(settings)));
                Assert.That(JsonUtility.ToJson(settings), Is.EqualTo(before));
            } finally { Object.DestroyImmediate(settings); }
        }
    }
}