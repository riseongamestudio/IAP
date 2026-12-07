using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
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
            using var guard = new FileGuard(path);
            var json = type.GetField("appliedJson", Flags); var applied = type.GetField("applied", Flags);
            var oldJson = json.GetValue(null); var oldApplied = applied.GetValue(null);
            try {
                settings.EditableProducts.Add(new IapSettings.Entry(1206, "catalog_probe", IapProductType.NonConsumable, 1.99f));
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
                json.SetValue(null, oldJson); applied.SetValue(null, oldApplied);
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        // Makes the file's folders through the AssetDatabase and gives the project back as it was: the file's old bytes or none, and no folder the test made.
        private sealed class FileGuard : IDisposable {
            private readonly string path;
            private readonly byte[] before;
            private readonly string topmost;

            public FileGuard(string path) {
                this.path = path;
                before = File.Exists(path) ? File.ReadAllBytes(path) : null;
                var missing = new Stack<string>();
                for (var folder = Parent(path); !AssetDatabase.IsValidFolder(folder); folder = Parent(folder)) missing.Push(folder);
                foreach (var folder in missing) {
                    AssetDatabase.CreateFolder(Parent(folder), System.IO.Path.GetFileName(folder));
                    Assert.That(AssetDatabase.IsValidFolder(folder), Is.True, $"{folder} exists on disk without the AssetDatabase knowing it; an earlier test left it.");
                    topmost ??= folder;
                }
            }

            public void Dispose() {
                if (before != null) File.WriteAllBytes(path, before);
                else if (!AssetDatabase.DeleteAsset(path)) File.Delete(path);
                if (topmost != null) AssetDatabase.DeleteAsset(topmost);
            }

            private static string Parent(string path) => System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        }
    }
}