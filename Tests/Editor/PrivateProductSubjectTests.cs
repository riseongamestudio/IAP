using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using NUnit.Framework;
using RiseOn.Iap.Editor;
namespace RiseOn.Iap.Editor.Tests {
    public sealed class PrivateProductSubjectTests {
        readonly List<IapSettings> created = new();
        [TearDown] public void Cleanup() {
            foreach (var settings in created) Object.DestroyImmediate(settings);
            created.Clear();
        }
        IapSettings Make(string first, string second) {
            var settings = ScriptableObject.CreateInstance<IapSettings>();
            created.Add(settings);
            settings.products = new List<IapSettings.Entry> {
                new IapSettings.Entry(0, first, IapProductType.Consumable, 1),
                new IapSettings.Entry(0, second, IapProductType.Consumable, 1) };
            return settings;
        }
        [Test] public void InvalidProductKeysCannotVerifyStoreIdGuessesAndRemainDistinct() {
            var a = new IapSetupDiagnostic.ProductKeys(Make("secret.alpha", "secret.beta"));
            var b = new IapSetupDiagnostic.ProductKeys(Make("secret.gamma", "secret.delta"));
            Assert.That(a.Get(0), Is.EqualTo(b.Get(0))); Assert.That(a.Get(1), Is.EqualTo(b.Get(1)));
            Assert.That(a.Get(0), Is.Not.EqualTo(a.Get(1))); Assert.That(a.Get(0), Is.EqualTo("product-row-0"));
        }
        [Test] public void InvalidIdsAndCollisionGroupsKeepBothIndependentDiagnostics() {
            var settings = Make("Bad A!", "Bad B!");
            var result = IapProductsFile.Diagnostics(settings).ToArray();
            Assert.That(result.Count(x => x.Rule == "product.id-invalid"), Is.EqualTo(2));
            Assert.That(result.Where(x => x.Rule == "product.id-invalid").Select(x => x.Key), Is.EqualTo(new[] { "id-row-0", "id-row-1" }));
            var a = IapProductsFile.Diagnostics(Make("no.ads", "no_ads")).Single(x => x.Rule == "product.member-collision");
            var b = IapProductsFile.Diagnostics(Make("secret.key", "secret_key")).Single(x => x.Rule == "product.member-collision");
            Assert.That(a.Key, Is.EqualTo(b.Key)); Assert.That(a.Key, Is.EqualTo("group-row-1"));
        }
        [Test] public void CollisionKeysSurviveReorderingWithoutFreezingTheEditTarget() {
            var settings = Make("coins", "coins");
            settings.products.Add(new IapSettings.Entry(4, "gems", IapProductType.Consumable, 1));
            settings.products.Add(new IapSettings.Entry(4, "gems", IapProductType.Consumable, 1));
            settings.products.Add(new IapSettings.Entry(5, "token", IapProductType.Consumable, 1));
            IapSetupDiagnostic[] Groups() => IapProductsFile.Diagnostics(settings).Where(x => x.Rule.EndsWith("-collision")).ToArray();
            var before = Groups();
            Assert.That(before.Select(x => x.Rule + "/" + x.Key).Distinct().Count(), Is.EqualTo(3));
            settings.products.Reverse();
            var after = Groups();
            Assert.That(after.Select(x => x.Rule + "/" + x.Key), Is.EqualTo(before.Select(x => x.Rule + "/" + x.Key)));
            Assert.That(after.Single(x => x.Rule == "product.number-collision").FieldPath, Is.EqualTo("products.Array.data[2].id"));
            Assert.That(after.Where(x => x.Rule == "product.member-collision").Select(x => x.FieldPath),
                Is.EqualTo(new[] { "products.Array.data[2].id", "products.Array.data[4].id" }));
        }
        [Test] public void PositiveUniqueSerializedNumberSurvivesRenameAndReorder() {
            var settings = Make("coins", "gems");
            settings.products = new List<IapSettings.Entry> { new IapSettings.Entry(7, "coins", IapProductType.Consumable, 1), new IapSettings.Entry(8, "gems", IapProductType.Consumable, 1) };
            var before = new IapSetupDiagnostic.ProductKeys(settings).Get(0);
            settings.products.Reverse(); settings.products[1] = new IapSettings.Entry(7, "renamed", IapProductType.Consumable, 1);
            Assert.That(new IapSetupDiagnostic.ProductKeys(settings).Get(1), Is.EqualTo(before));
        }
    }
}