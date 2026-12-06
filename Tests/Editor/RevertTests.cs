using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace RiseOn.Iap.Tests {
    internal sealed class RevertTests {
        [Serializable] private sealed class Granter : IIapGranter {
            public int amount;
            UniTask IIapGranter.GrantAsync(IapOrder order) { return UniTask.CompletedTask; }
        }
        [Test] public void RepeatedRevertClonesProductAuthoringAndKeepsStoreSettings() {
            const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            var file = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("RiseOn.Iap.Editor.IapProductsFile")).First(t => t != null);
            var jsonField = file.GetField("appliedJson", Flags);
            var appliedField = file.GetField("applied", Flags);
            var oldJson = jsonField.GetValue(null);
            var oldApplied = appliedField.GetValue(null);
            var settings = ScriptableObject.CreateInstance<IapSettings>();
            try {
                var baseline = Activator.CreateInstance(file.GetNestedType("Applied", Flags), true);
                var entry = new IapSettings.Entry(42, "gems", IapProductType.Consumable, .99f) { granter = new Granter { amount = 5 } };
                baseline.GetType().GetField("products", Flags).SetValue(baseline, new List<IapSettings.Entry> { entry });
                baseline.GetType().GetField("file", Flags).SetValue(baseline, "42 Gems\n");
                jsonField.SetValue(null, JsonUtility.ToJson(baseline));
                appliedField.SetValue(null, null);
                settings.applePrefix = "keep.this.";
                settings.fakeStore = true;
                file.GetMethod("Revert", Flags).Invoke(null, new object[] { settings });
                Assert.That(((Granter)settings.EditableProducts[0].Granter).amount, Is.EqualTo(5));
                ((Granter)settings.EditableProducts[0].Granter).amount = 9;
                file.GetMethod("Revert", Flags).Invoke(null, new object[] { settings });
                Assert.That(((Granter)settings.EditableProducts[0].Granter).amount, Is.EqualTo(5), "Editing a restored SerializeReference must not mutate the applied snapshot.");
                Assert.That(settings.applePrefix, Is.EqualTo("keep.this."));
                Assert.That(settings.fakeStore, Is.True);
            } finally {
                jsonField.SetValue(null, oldJson); appliedField.SetValue(null, oldApplied);
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }
    }
}