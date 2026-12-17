using System;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using UnityEngine;

namespace RiseOn.Iap.Tests {
    public sealed class GranterFoldTests {
        [Serializable] private sealed class Empty : IIapGranter {
            UniTask IIapGranter.GrantAsync(IapOrder order) => UniTask.CompletedTask;
        }
        [Serializable] private sealed class Populated : IIapGranter {
            public int amount = 7;
            UniTask IIapGranter.GrantAsync(IapOrder order) => UniTask.CompletedTask;
        }
        [Serializable] private sealed class Hidden : IIapGranter {
            [HideInInspector] public int amount;
            UniTask IIapGranter.GrantAsync(IapOrder order) => UniTask.CompletedTask;
        }
        [Serializable] private sealed class Mixed : IIapGranter {
            public int amount = 7;
            [HideInInspector] public int hiddenAmount;
            UniTask IIapGranter.GrantAsync(IapOrder order) => UniTask.CompletedTask;
        }
        [Serializable] public sealed class Fixture {
            [ShowInInspector, SerializeReference] public IIapGranter granter;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CatalogEntryExposesManagedReferenceToProductDrawer(bool assigned) {
            var asset = ScriptableObject.CreateInstance<IapSettings>();
            try {
                var entry = new IapSettings.Entry(1, "test", IapProductType.Consumable, 1f);
                if (assigned) entry.granter = new Empty();
                asset.products.Add(entry);
                using var tree = PropertyTree.Create(asset);
                tree.UpdateTree();
                var products = tree.GetPropertyAtPath(nameof(IapSettings.products));
                Assert.That(products, Is.Not.Null);
                products.Update(true);
                var product = products.Children[0];
                product.Update(true);
                var field = product.Children[nameof(IapSettings.Entry.granter)];
                Assert.That(field, Is.Not.Null, string.Join(", ", product.Children.Select(c => c.Name)));
                field.Update(true);
                Assert.That(field.ValueEntry.WeakSmartValue, Is.SameAs(entry.granter));
            } finally { UnityEngine.Object.DestroyImmediate(asset); }
        }

        [TestCase("empty", false)]
        [TestCase("populated", true)]
        [TestCase("hidden", false)]
        [TestCase("mixed", true)]
        [TestCase("none", false)]
        public void FoldDependsOnDrawableChildren(string kind, bool expected) {
            var asset = new Fixture();
            try {
                asset.granter = kind switch { "empty" => new Empty(), "populated" => new Populated(), "hidden" => new Hidden(), "mixed" => new Mixed(), _ => null };
                var original = asset.granter;
                using var tree = PropertyTree.Create(asset);
                tree.UpdateTree();
                tree.RootProperty.Update(true);
                var property = tree.GetPropertyAtPath(nameof(Fixture.granter));
                Assert.That(property, Is.Not.Null, string.Join(", ", tree.RootProperty.Children.Select(c => c.Name)));
                property.Update(true);
                foreach (var child in property.Children) child.Update(true);
                TestContext.WriteLine($"type={property.ValueEntry?.TypeOfValue}, children={property.Children.Count}: " +
                    string.Join(", ", property.Children.Select(c => c.Name + "=" + c.State.Visible)));
                var drawer = AppDomain.CurrentDomain.GetAssemblies().Single(assembly => assembly.GetName().Name == "RiseOn.Iap.Editor")
                    .GetType("RiseOn.Iap.Editor.IapGranterDrawer", true);
                var actual = (bool)drawer.GetMethod("HasVisibleChildren", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { property });
                Assert.That(actual, Is.EqualTo(expected));
                Assert.That(asset.granter, Is.SameAs(original), "Inspecting children must not replace the selected granter.");
            } finally { asset.granter = null; }
        }
    }
}