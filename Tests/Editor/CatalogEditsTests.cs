using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace RiseOn.Iap.Tests {
    internal sealed class CatalogEditsTests {
        private const BindingFlags Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        [TestCase("catalog_probe")]
        [TestCase("bad name!")]
        [TestCase("")]
        public void InvalidEditsRemainPendingAndDiscardRestoresOnlyAuthoring(string name) {
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("RiseOn.Iap.Editor.IapProductsFile")).First(t => t != null);
            var settings = ScriptableObject.CreateInstance<IapSettings>();
            var path = (string)(type.GetField("FilePath", Flags) ?? type.GetField("Path", Flags)).GetRawConstantValue();
            var before = File.Exists(path) ? File.ReadAllBytes(path) : null;
            var json = type.GetField("appliedJson", Flags); var applied = type.GetField("applied", Flags);
            var oldJson = json.GetValue(null); var oldApplied = applied.GetValue(null);
            try {
                settings.EditableProducts.Add(new IapSettings.Entry(1206, "catalog_probe", IapProductType.NonConsumable, 1.99f));
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                File.WriteAllText(path, (string)type.GetMethod("Text", Flags).Invoke(null, new object[] { settings }));
                json.SetValue(null, type.GetMethod("Snapshot", Flags).Invoke(null, new object[] { settings }));
                applied.SetValue(null, null);
                settings.applePrefix = new string('x', 101);
                Assert.That(type.GetMethod("IsPending", Flags).Invoke(null, new object[] { settings }), Is.False, "Store-only validation must not create unapplied catalog edits.");
                Assert.That(type.GetMethod("CanApply", Flags).Invoke(null, new object[] { settings }), Is.True);
                settings.EditableProducts.Add(new IapSettings.Entry(1207, name, IapProductType.NonConsumable, 1.99f));
                settings.applePrefix = "keep.prefix."; settings.fakeStore = true;
                Assert.That(type.GetMethod("IsPending", Flags).Invoke(null, new object[] { settings }), Is.True, "Leaving the page must still prompt for invalid authoring.");
                Assert.That(type.GetMethod("CanApply", Flags).Invoke(null, new object[] { settings }), Is.False);
                Assert.That(type.GetMethod("RevertProblem", Flags).Invoke(null, null), Is.Null);
                var generated = File.ReadAllBytes(path);
                type.GetMethod("Sync", Flags).Invoke(null, new object[] { settings });
                Assert.That(File.ReadAllBytes(path), Is.EqualTo(generated), "Invalid Apply must not generate or refactor.");
                type.GetMethod("Revert", Flags).Invoke(null, new object[] { settings });
                Assert.That(settings.EditableProducts.Count, Is.EqualTo(1));
                Assert.That(type.GetMethod("IsPending", Flags).Invoke(null, new object[] { settings }), Is.False);
                Assert.That(settings.applePrefix, Is.EqualTo("keep.prefix.")); Assert.That(settings.fakeStore, Is.True);
                Assert.That(File.ReadAllBytes(path), Is.EqualTo(generated), "Discard must leave generated source unchanged.");
            } finally {
                if (before != null) File.WriteAllBytes(path, before); else File.Delete(path);
                json.SetValue(null, oldJson); applied.SetValue(null, oldApplied);
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }
    }
}