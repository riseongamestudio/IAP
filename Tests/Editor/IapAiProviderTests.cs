using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using NUnit.Framework;
using RiseOn.Core.Editor;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace RiseOn.Iap.Editor.Tests {
    public sealed class IapAiProviderTests {
        static IssueCollectContext Context(BuildTarget target = BuildTarget.NoTarget, string scope = "all", bool info = true)
            => new(target, "iap", scope, info);
        static void WithSettings(Action<IapSettings> test) {
            var settings = ScriptableObject.CreateInstance<IapSettings>();
            try { test(settings); } finally { UnityEngine.Object.DestroyImmediate(settings); }
        }
        static IssueDescriptor[] Read(IapSettings settings, IssueCollectContext context = null)
            => IapIssueProvider.CollectSettings(settings, context ?? Context(), "0123456789abcdef0123456789abcdef");

        [Test] public void RegistrationHasStableOwnerAndSetupActions() {
            RuntimeHelpers.RunClassConstructor(typeof(IapAiRegistration).TypeHandle);
            Assert.That(ProviderRegistry.TryGetProvider("iap", out var provider), Is.True);
            Assert.That(provider.Id, Is.EqualTo("iap"));
            Assert.That(provider.DisplayName, Is.EqualTo("RiseOn IAP"));
            Assert.That(IssueService.DescribeActions("iap").Select(action => action.id), Is.EquivalentTo(new[] { IapSetupAction.Create, IapSetupAction.PreviewCatalog, IapSetupAction.ApplyCatalog, IapFakeAccountAction.Id }));
            Assert.That(provider.Collect(new IssueCollectContext(BuildTarget.Android, "ads")), Is.Empty);
        }
        [Test] public void MissingSettingsIsOptionalAuthoringInfo() {
            var issues = Read(null, Context(scope: "settings"));
            Assert.That(issues.Single().id, Is.EqualTo("iap/settings/missing"));
            Assert.That(issues.Single().blocking, Is.False);
            Assert.That(Read(null, Context(scope: "build")), Is.Empty);
            Assert.That(Read(null, Context(info: false)), Is.Empty);
        }
        [Test] public void MobileTargetsAndScopesMatchBuildPolicy() => WithSettings(settings => {
            settings.products.Add(new IapSettings.Entry(1, "coins", IapProductType.Consumable, 1));
            settings.applePrefix = "invalid!";
            var android = Read(settings, Context(BuildTarget.Android, "build"));
            var ios = Read(settings, Context(BuildTarget.iOS, "build"));
            Assert.That(android.Any(x => x.ruleId == "iap.google.key-missing"), Is.True);
            Assert.That(android.Any(x => x.ruleId == "iap.apple.prefix"), Is.False);
            Assert.That(ios.Any(x => x.ruleId == "iap.apple.prefix"), Is.True);
            Assert.That(ios.Any(x => x.ruleId.StartsWith("iap.google.")), Is.False);
            Assert.That(android.Single(x => x.ruleId == "iap.granter.missing").blocking, Is.True);
            Assert.That(Read(settings, Context(scope: "settings")), Is.Empty);
            Assert.That(Read(settings, Context(BuildTarget.StandaloneWindows64, "build")), Is.Empty);
        });
        [Test] public void FakeStoreIsReadOnlyWarningAndSkipsLicensingKey() => WithSettings(settings => {
            settings.fakeStore = true;
            settings.products.Add(new IapSettings.Entry(1, "coins", IapProductType.NonConsumable, 1));
            var before = JsonUtility.ToJson(settings);
            var issues = Read(settings, Context(BuildTarget.Android));
            var issue = issues.Single(x => x.ruleId == "iap.store.fake");
            Assert.That(issue.blocking, Is.False);
            Assert.That(issue.severity, Is.EqualTo(IssueSeverity.Warning));
            Assert.That(issues.Any(x => x.ruleId.StartsWith("iap.google.")), Is.False);
            Assert.That(JsonUtility.ToJson(settings), Is.EqualTo(before));
            Assert.That(issues.All(x => x.fixes.Count == 0), Is.True);
        });
        [Test] public void RawValuesCannotReachSerializedOutput() => WithSettings(settings => {
            const string secret = "SECRET_SENTINEL_9f68!";
            settings.googlePlayKey = secret;
            settings.applePrefix = secret;
            settings.products.Add(new IapSettings.Entry(17, secret, IapProductType.Consumable, 1));
            var output = JsonConvert.SerializeObject(Read(settings));
            Assert.That(output, Does.Not.Contain(secret));
            Assert.That(Read(settings).Any(x => x.ruleId == "iap.google.key-invalid"), Is.True);
            Assert.That(Read(settings).All(x => x.edit == null || x.edit.settingsPath == IapSettingsProvider.PagePath), Is.True);
        });
        [Test] public void ReorderingAndRenamingNumberedRowsKeepsIssueIdentity() => WithSettings(settings => {
            settings.products.Add(new IapSettings.Entry(1, "coins", IapProductType.Consumable, 1));
            settings.products.Add(new IapSettings.Entry(2, "gems", IapProductType.Consumable, 1));
            var before = Read(settings).Where(x => x.ruleId == "iap.granter.missing").Select(x => x.id).ToArray();
            settings.products.Reverse();
            var row = settings.products[0]; row.id = "gems_renamed"; settings.products[0] = row;
            Assert.That(Read(settings).Where(x => x.ruleId == "iap.granter.missing").Select(x => x.id), Is.EqualTo(before));
        });
        [Test] public void DuplicateRowsAndCollisionGroupsHaveUniqueStableIds() => WithSettings(settings => {
            settings.products.Add(new IapSettings.Entry(7, "coins", IapProductType.Consumable, 1));
            settings.products.Add(new IapSettings.Entry(7, "coins", IapProductType.Consumable, 1));
            settings.products.Add(new IapSettings.Entry(7, "gems", IapProductType.Consumable, 1));
            var before = Read(settings).Select(x => x.id).ToArray();
            Assert.That(before.Distinct().Count(), Is.EqualTo(before.Length));
            settings.products.Reverse();
            Assert.That(Read(settings).Select(x => x.id), Is.EqualTo(before));
        });
        [Test] public void UnnumberedRowsAndMemberCollisionStayStableWhenReordered() => WithSettings(settings => {
            settings.products.Add(new IapSettings.Entry(0, "no_ads", IapProductType.Consumable, 1));
            settings.products.Add(new IapSettings.Entry(0, "no.ads", IapProductType.Consumable, 1));
            var before = Read(settings).Select(x => x.id).ToArray();
            Assert.That(Read(settings).Any(x => x.ruleId == "iap.product.member-collision"), Is.True);
            settings.products.Reverse();
            Assert.That(Read(settings).Select(x => x.id), Is.EqualTo(before));
        });
        [Test] public void SharedDiagnosticsPreserveExistingUiAndBuildValidation() => WithSettings(settings => {
            settings.products.Add(new IapSettings.Entry(1, "Bad Id!", IapProductType.Consumable, 1));
            settings.fakeStore = true;
            var legacy = IapSettingsProvider.Issues(settings).ToArray();
            var diagnostics = IapSettingsProvider.Diagnostics(settings).ToArray();
            Assert.That(diagnostics.Select(x => x.Message), Is.EqualTo(legacy.Select(x => x.Message)));
            Assert.That(diagnostics.Select(x => x.Blocking), Is.EqualTo(legacy.Select(x => x.Blocking)));
            Assert.That(Read(settings).Length, Is.EqualTo(diagnostics.Length));
            Assert.That(legacy.Single(x => x.Message.StartsWith("Fake Store")).Fix, Is.Not.Null);
            Assert.That(Read(settings).All(x => x.fixes.Count == 0), Is.True);
        });
        [TestCase("")]
        [TestCase("android.test.reserved")]
        [TestCase("Bad Id!")]
        public void CatalogNamingDiagnosticsAreReused(string id) => WithSettings(settings => {
            settings.products.Add(new IapSettings.Entry(1, id, IapProductType.NonConsumable, 1));
            Assert.That(Read(settings).Any(x => x.ruleId == (id == "" ? "iap.product.id-missing" : "iap.product.id-invalid")), Is.True);
        });
        [TestCase("coins\n")]
        [TestCase("coins\r\n")]
        [TestCase(" \tcoins \t")]
        [TestCase("\u00a0coins\u00a0")]
        public void ProductIdBoundaryWhitespaceIsNormalizedBeforeValidation(string raw) => WithSettings(settings => {
            settings.products.Add(new IapSettings.Entry(1, raw, IapProductType.NonConsumable, 1));
            var before = JsonUtility.ToJson(settings);
            Assert.That(settings.Products[0].Id, Is.EqualTo("coins"));
            Assert.That(new IapProduct(settings.Products[0].Id, IapProductType.NonConsumable, null).Id, Is.EqualTo("coins"));
            Assert.That(IapProductsFile.CanApply(settings), Is.True);
            Assert.That(Read(settings).Any(x => x.ruleId.StartsWith("iap.product.")), Is.False);
            Assert.That(JsonUtility.ToJson(settings), Is.EqualTo(before));
        });
        [TestCase(null)]
        [TestCase("")]
        [TestCase(" \t\r\n")]
        public void EmptyNormalizedProductIdRemainsMissing(string raw) => WithSettings(settings => {
            settings.products.Add(new IapSettings.Entry(1, raw, IapProductType.NonConsumable, 1));
            Assert.That(settings.Products[0].Id, Is.Empty);
            Assert.That(IapProductsFile.CanApply(settings), Is.False);
            Assert.That(Read(settings).Single(x => x.ruleId == "iap.product.id-missing").blocking, Is.True);
            Assert.That(Read(settings).Any(x => x.ruleId == "iap.product.id-invalid"), Is.False);
        });
        [TestCase("coins\nextra")]
        [TestCase("coins\r\nextra")]
        [TestCase("coins extra")]
        [TestCase("coins\textra")]
        public void EmbeddedProductWhitespaceRemainsInvalid(string raw) => WithSettings(settings => {
            settings.products.Add(new IapSettings.Entry(1, raw, IapProductType.NonConsumable, 1));
            var before = JsonUtility.ToJson(settings);
            Assert.That(settings.Products[0].Id, Is.EqualTo(raw));
            Assert.That(IapProductsFile.CanApply(settings), Is.False);
            Assert.That(Read(settings).Single(x => x.ruleId == "iap.product.id-invalid").blocking, Is.True);
            Assert.That(JsonUtility.ToJson(settings), Is.EqualTo(before));
        });
        [TestCase("com.game.\n", "com.game.")]
        [TestCase("com.game.\r\n", "com.game.")]
        [TestCase(" \tcom.game. \t", "com.game.")]
        [TestCase("\u00a0com.game.\u00a0", "com.game.")]
        [TestCase("\n", "")]
        [TestCase(null, "")]
        public void ApplePrefixBoundaryWhitespaceIsNormalizedBeforeValidation(string raw, string expected) => WithSettings(settings => {
            settings.applePrefix = raw;
            settings.products.Add(new IapSettings.Entry(1, "coins", IapProductType.NonConsumable, 1));
            var before = JsonUtility.ToJson(settings);
            Assert.That(settings.ApplePrefix, Is.EqualTo(expected));
            Assert.That(Read(settings, Context(BuildTarget.iOS)).Any(x => x.ruleId == "iap.apple.prefix"), Is.False);
            Assert.That(JsonUtility.ToJson(settings), Is.EqualTo(before));
        });
        [TestCase("com.\ngame.")]
        [TestCase("com.\r\ngame.")]
        [TestCase("com. game.")]
        [TestCase("com.\tgame.")]
        public void EmbeddedApplePrefixWhitespaceIsAnIosBlocker(string raw) => WithSettings(settings => {
            settings.applePrefix = raw;
            settings.products.Add(new IapSettings.Entry(1, "coins", IapProductType.NonConsumable, 1));
            var before = JsonUtility.ToJson(settings);
            Assert.That(settings.ApplePrefix, Is.EqualTo(raw));
            Assert.That(Read(settings, Context(BuildTarget.iOS)).Single(x => x.ruleId == "iap.apple.prefix").blocking, Is.True);
            Assert.That(Read(settings, Context(BuildTarget.Android)).Any(x => x.ruleId == "iap.apple.prefix"), Is.False);
            Assert.That(JsonUtility.ToJson(settings), Is.EqualTo(before));
        });
        [TestCase(95, false)]
        [TestCase(96, true)]
        public void AppleIdLengthUsesNormalizedPrefixAndProduct(int prefixLength, bool blocked) => WithSettings(settings => {
            settings.applePrefix = " \t" + new string('a', prefixLength) + "\r\n";
            settings.products.Add(new IapSettings.Entry(1, " coins\r\n", IapProductType.NonConsumable, 1));
            Assert.That(settings.ApplePrefix.Length + settings.Products[0].Id.Length, Is.EqualTo(prefixLength + 5));
            Assert.That(Read(settings, Context(BuildTarget.iOS)).Any(x => x.ruleId == "iap.apple.id-length" && x.blocking), Is.EqualTo(blocked));
            Assert.That(Read(settings, Context(BuildTarget.Android)).Any(x => x.ruleId == "iap.apple.id-length"), Is.False);
        });

        [Test] public void LongAppleIdIsIosOnly() => WithSettings(settings => {
            settings.applePrefix = new string('a', 100);
            settings.products.Add(new IapSettings.Entry(1, "coins", IapProductType.NonConsumable, 1));
            Assert.That(Read(settings, Context(BuildTarget.iOS)).Any(x => x.ruleId == "iap.apple.id-length"), Is.True);
            Assert.That(Read(settings, Context(BuildTarget.Android)).Any(x => x.ruleId == "iap.apple.id-length"), Is.False);
        });
        private sealed class EditorOnlyGranter : IIapGranter {
            Cysharp.Threading.Tasks.UniTask IIapGranter.GrantAsync(IapOrder order) => Cysharp.Threading.Tasks.UniTask.CompletedTask;
        }
        [Test] public void GranterInTestAssemblyIsBuildBlocking() => WithSettings(settings => {
            settings.products.Add(new IapSettings.Entry(1, "coins", IapProductType.Consumable, 1) { granter = new EditorOnlyGranter() });
            var issues = Read(settings);
            Assert.That(issues.Single(x => x.ruleId == "iap.granter.player-assembly").blocking, Is.True);
            Assert.That(JsonConvert.SerializeObject(issues), Does.Not.Contain(nameof(EditorOnlyGranter)));
        });
        [Test] public void ValidLicensingKeyPassesAndInvalidKeyRetainsSameRuleIdentity() => WithSettings(settings => {
            settings.products.Add(new IapSettings.Entry(1, "coins", IapProductType.NonConsumable, 1));
            settings.googlePlayKey = "bad-key-one";
            var first = Read(settings).Single(x => x.ruleId == "iap.google.key-invalid").id;
            settings.googlePlayKey = "bad-key-two";
            Assert.That(Read(settings).Single(x => x.ruleId == "iap.google.key-invalid").id, Is.EqualTo(first));
            // Disposable RSA-2048 public test vector. Unity Mono cannot export SPKI.
            settings.googlePlayKey =
                "MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA3KIu2UmdZqrx6O1deNN3e0cuMylUljt+eO2bnZ1/2h8wHbstYCk4fV" +
                "nbS7i/zgpiPr4cL0szNAhewjh2X4DWnCcO6cHeSOwb6koCJnCDDFSHjn8V+H1AeVYTz4uATyo6S/46Rr3Ze3UoqW5f/KGRh/AD" +
                "egV6ZCFBzsjyqUgEU15zf+sdrRpYppAt4Ugc1MnrKP576K/qMm2dVA5DxDPFOv5Xbqvrk2VGFzofOk1a6EUVDHTufKfDyYL2Hf" +
                "8R1PLdI1nLQg2XucBHaQjkqlqcU7Y7zq4Sc2PgsnRzXDkICY0UAIlr+NjImMQHvo6/lm3t20584WQwvP3EKNT2d3IFuQIDAQAB";
            Assert.That(Read(settings).Any(x => x.ruleId.StartsWith("iap.google.")), Is.False);
        });
        [Test] public void WrongAssemblyGraphIsRejectedBySharedValidator() => WithSettings(settings => {
            var graph = PlayerAssemblyGraph.ReadFresh(AssembliesType.Player);
            Assert.Throws<ArgumentException>(() => IapIssueProvider.CollectSettings(settings, Context(), "asset", graph));
        });
        [Test] public void CollectionDoesNotChangeCatalogOrGeneratedFiles() => WithSettings(settings => {
            settings.products.Add(new IapSettings.Entry(0, "coins", IapProductType.Consumable, 1));
            var before = JsonUtility.ToJson(settings);
            var generated = System.IO.File.Exists(IapProductsFile.Path) ? System.IO.File.ReadAllText(IapProductsFile.Path) : null;
            Read(settings); Read(settings);
            Assert.That(JsonUtility.ToJson(settings), Is.EqualTo(before));
            Assert.That(System.IO.File.Exists(IapProductsFile.Path) ? System.IO.File.ReadAllText(IapProductsFile.Path) : null, Is.EqualTo(generated));
        });
        [Test] public void UiValidationDoesNotRequestAiIdentities() => WithSettings(settings => {
            settings.applePrefix = new string('a', 100);
            settings.products.Add(new IapSettings.Entry(7, "Bad Id!", IapProductType.Consumable, 1));
            settings.products.Add(new IapSettings.Entry(7, "Bad Id!", IapProductType.Consumable, 1));
            var ui = IapSettingsProvider.Diagnostics(settings, page: true, includeKeys: false).ToArray();
            Assert.That(ui.All(x => x.Key == null || x.Key == "settings"), Is.True);
            var ai = IapSettingsProvider.Diagnostics(settings, page: true).ToArray();
            Assert.That(ui.Select(x => (x.Rule, x.Message, x.FieldPath)), Is.EqualTo(ai.Select(x => (x.Rule, x.Message, x.FieldPath))));
            Assert.That(ai.Where(x => x.FieldPath != null && x.FieldPath.StartsWith("products.")).All(x => x.Key != null), Is.True);
        });
        [Test] public void ProductKeysRetainStableNumbersAndUsePositionsForInvalidRows() => WithSettings(settings => {
            var random = new System.Random(1428);
            var names = new[] { "", "coins", "no_ads", "no.ads", "Bad Id!", " coins " };
            for (var scenario = 0; scenario < 100; scenario++) {
                settings.products.Clear();
                for (var i = 0; i < scenario % 17; i++)
                    settings.products.Add(new IapSettings.Entry(random.Next(-1, 5), names[random.Next(names.Length)], IapProductType.Consumable, 1));
                var keys = new IapSetupDiagnostic.ProductKeys(settings);
                for (var i = 0; i < settings.Products.Count; i++) {
                    var row = settings.Products[i];
                    var number = row.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    var identity = row.Number > 0 && settings.Products.Count(x => x.Number == row.Number) == 1 ? number : number + "\0" + row.Id;
                    using var sha = System.Security.Cryptography.SHA256.Create();
                    var hash = BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(identity))).Replace("-", "").ToLowerInvariant();
                    var occurrence = settings.Products.Take(i).Count(x => x.Number == row.Number && x.Id == row.Id);
                    var expected = row.Number > 0 && settings.Products.Count(x => x.Number == row.Number) == 1 ? "product-" + hash + "-0" : "product-row-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    Assert.That(keys.Get(i), Is.EqualTo(expected));
                    Assert.That(keys.Get(i), Is.SameAs(keys.Get(i)));
                }
            }
        });
        [Test] public void SharedPageCatalogPreservesWarningOrderAndNextReadIsFresh() => WithSettings(settings => {
            settings.products.Add(new IapSettings.Entry(4, "Bad Id!", IapProductType.Consumable, 1));
            settings.products.Add(new IapSettings.Entry(4, "Bad Id!", IapProductType.Consumable, 1));
            var catalog = IapProductsFile.Diagnostics(settings, includeKeys: false).ToArray();
            var fresh = IapSettingsProvider.Issues(settings, page: true).Select(x => x.Message).ToArray();
            Assert.That(IapSettingsProvider.Issues(settings, page: true, catalog: catalog).Select(x => x.Message), Is.EqualTo(fresh));
            settings.products.Clear();
            settings.products.Add(new IapSettings.Entry(8, "valid", IapProductType.NonConsumable, 1));
            Assert.That(IapProductsFile.Diagnostics(settings).Any(), Is.False);
            Assert.That(IapSettingsProvider.Diagnostics(settings).Any(x => x.Rule == "granter.missing" || x.Rule.StartsWith("product.")), Is.False);
        });
    }
}