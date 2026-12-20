using System.IO;
using NUnit.Framework;
using RiseOn.Core.TestSupport;
using RiseOn.Iap.Editor;
using UnityEngine;

namespace RiseOn.Iap.Tests {
    [Category("UnityRequired")]
    public sealed class IapSetupBackendTests {
        [Test]
        public void RenamesAndRemovalsFailClosedWithoutRefactorOrWrite() {
            var settings = ScriptableObject.CreateInstance<IapSettings>();
            using var guard = new FileGuard(IapProductsFile.Path);
            try {
                settings.products.Add(new IapSettings.Entry(1234, "coins", IapProductType.Consumable, .99f));
                File.WriteAllText(IapProductsFile.Path, "1234 Coins\n5678 OldProduct\n");
                settings.EditableProducts[0] = new IapSettings.Entry(1234, "renamed", IapProductType.Consumable, .99f);

                var original = File.ReadAllBytes(IapProductsFile.Path);
                var problem = IapProductsFile.HeadlessMutationProblem(settings);
                StringAssert.Contains("production refactor workflow", problem);
                StringAssert.Contains("renames", problem);
                StringAssert.Contains("removed products", problem);
                CollectionAssert.AreEqual(original, File.ReadAllBytes(IapProductsFile.Path));
            } finally { Object.DestroyImmediate(settings); }
        }

        [Test]
        public void CurrentCatalogWithMissingMetaIsAHeadlessNoOp() {
            var settings = ScriptableObject.CreateInstance<IapSettings>();
            using var guard = new FileGuard(IapProductsFile.Path);
            try {
                settings.products.Add(new IapSettings.Entry(1234, "coins", IapProductType.Consumable, .99f));
                File.WriteAllText(IapProductsFile.Path, "1234 Coins\n");
                File.Delete(IapProductsFile.Path + ".meta");

                Assert.That(IapProductsFile.IsCurrent(settings), Is.True);
                Assert.That(IapProductsFile.Sync(settings), Is.False);
                Assert.That(File.Exists(IapProductsFile.Path + ".meta"), Is.False);
            } finally { Object.DestroyImmediate(settings); }
        }
    }
}