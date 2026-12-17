using System;
using System.Linq;
using NUnit.Framework;
using RiseOn.Core.Editor;
using UnityEditor.Compilation;
using UnityEngine;
namespace RiseOn.Iap.Editor.Tests {
    public sealed class PlayerAssemblyValidationTests {
        private sealed class EditorGranter : IIapGranter {
            Cysharp.Threading.Tasks.UniTask IIapGranter.GrantAsync(IapOrder order) => Cysharp.Threading.Tasks.UniTask.CompletedTask;
        }
        [Test] public void IapRequiresWithoutTestsAndKeepsAllOtherDiagnostics() {
            var settings = ScriptableObject.CreateInstance<IapSettings>();
            settings.products.Add(new IapSettings.Entry(123, "EditorOnly", IapProductType.Consumable, 1) { granter = new EditorGranter() });
            settings.products.Add(new IapSettings.Entry(124, "AlsoEditorOnly", IapProductType.Consumable, 1) { granter = new EditorGranter() });
            try {
                var player = PlayerAssemblyGraph.ReadFresh(AssembliesType.Player);
                var withoutTests = PlayerAssemblyGraph.ReadFresh(AssembliesType.PlayerWithoutTestAssemblies);
                Assert.Throws<ArgumentException>(() => IapSettingsProvider.Issues(settings, true, player).ToArray());
                Assert.That(withoutTests.Contains(typeof(PlayerAssemblyValidationTests)), Is.False);
                Assert.That(IapSettingsProvider.Issues(settings, true, withoutTests).Count(x => x.Message.Contains("an Editor-only assembly")), Is.EqualTo(2));
                Assert.That(IapSettingsProvider.Issues(settings, true, withoutTests).Select(x => x.Message), Is.EqualTo(IapSettingsProvider.Issues(settings, true).Select(x => x.Message)));
            } finally { UnityEngine.Object.DestroyImmediate(settings); }
        }
    }
}