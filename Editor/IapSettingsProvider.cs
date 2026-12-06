using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using RiseOn.Utils.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Compilation;
using UnityEngine;

namespace RiseOn.Iap.Editor {
    /// <summary>
    /// Project Settings > RiseOn > IAP: what blocks the build, then the catalog with each consumable's granter, and the stores' keys.<br/>
    /// Edits go straight to the asset, with undo; the products file waits for Apply or for the page to close, since writing it recompiles.<br/>
    /// The settings asset's Inspector only opens this page.
    /// </summary>
    internal static class IapSettingsProvider {
        internal const string PagePath = "Project/RiseOn/IAP";

        private static readonly Regex applePrefixPattern = new("^[A-Za-z0-9_.-]*$");
        private const int AppleIdLimit = 100;

        // A recompile closes the page as the domain unloads: a write then would land after the compile and wait,
        // unseen, for the next one. The page comes back after the reload and still says the file waits.
        private static bool reloading;

        private static readonly SettingsTree tree = new();
        private static CodeRename.Plan refactorPlan;
        private static string refactorRevision;

        [InitializeOnLoadMethod]
        private static void WatchReload() {
            AssemblyReloadEvents.beforeAssemblyReload += () => reloading = true;
        }

        [MenuItem("RiseOn/IAP")]
        internal static void Open() {
            SettingsService.OpenProjectSettings(PagePath);
        }

        [SettingsProvider]
        private static SettingsProvider Create() {
            // Unity deactivates the page it rebuilds after a reload before it draws; only a drawn page has edits to write.
            var drawn = false;

            return new SettingsProvider(PagePath, SettingsScope.Project) {
                guiHandler = _ => {
                    using var page = SettingsPage.Begin();
                    IapProductsFile.held = true;
                    drawn = true;
                    var settings = Find();
                    if (settings) Draw(settings);
                    else if (HelpBoxUtils.Draw("Create IAP settings to edit the catalog. Boot uses an empty catalog until then.", MessageType.Info, new GUIContent("Create IAP settings"))) LoadOrCreate();
                }
              , deactivateHandler = () => {
                    // Leaving or closing the window asks once, for every edit made here: one write and one recompile, or none.
                    IapProductsFile.held = false;
                    var settings = Find();
                    if (settings && drawn && !reloading && IapProductsFile.IsPending(settings)) AskOnLeave(settings);
                    drawn = false;
                    tree.Dispose();
                }
              , keywords = new[] { "iap", "purchase", "product", "store", "google play", "app store" }
            };

            static void AskOnLeave(IapSettings settings) {
                var message = $"The products changed since {nameof(IapProductId)} was last written. Apply writes product names only; it does not refactor scripts. Discard restores unapplied product entries from this machine's last applied snapshot, without changing scripts or store settings. Use Preview product usages before applying renamed products if scripts need updating.";
                var revert  = IapProductsFile.RevertProblem();
                if (!IapProductsFile.CanApply(settings)) {
                    var detail = "Product names have validation errors. Apply is unavailable; fix the issues on the page. Discard restores unapplied product entries without changing scripts or store/service settings.";
                    if (revert == null) {
                        if (EditorUtility.DisplayDialog("Invalid product edits", detail, "Discard product edits", "Keep product edits")) IapProductsFile.Revert(settings);
                    } else EditorUtility.DisplayDialog("Invalid product edits", detail + " No matching applied snapshot is available on this machine.", "Keep product edits");
                    return;
                }
                if (revert == null) {
                    if (EditorUtility.DisplayDialog("Unapplied product edits", message, "Apply product names", "Discard product edits")) IapProductsFile.Sync(settings);
                    else IapProductsFile.Revert(settings);
                } else if (EditorUtility.DisplayDialog("Unapplied product edits", $"{message} They cannot be discarded: {revert.Substring(revert.IndexOf('\n') + 1)}", "Apply product names", "Keep product edits")) {
                    IapProductsFile.Sync(settings);
                }
            }
        }

        /// <summary>The whole page for one settings asset.</summary>
        internal static void Draw(IapSettings settings) {
            SettingsIssue.Draw(Issues(settings, true));
            DrawApply(settings);

            tree.Draw(settings);

            static void DrawApply(IapSettings settings) {
                if (!IapProductsFile.IsPending(settings)) {
                    IapProductsFile.Remember(settings);
                    return;
                }

                var canApply = IapProductsFile.CanApply(settings);

                var renames = IapProductsFile.Renames(settings);
                var renamed = renames.Count == 0 ? "" : $" Renamed members: {string.Join(", ", renames.Select(rename => $"{nameof(IapProductId)}.{rename.From} to {rename.To}"))}. Apply writes only the catalog. Preview Refactor lists script changes before a separate action writes them.";
                var revert  = IapProductsFile.RevertProblem();
                var picked  = HelpBoxUtils.Draw($"{IapProductsFile.Path} does not list the products yet, so {nameof(IapProductId)} is out of date and builds stop. Fix validation errors before Apply. Apply writes it; Revert takes the products back to the last time they matched it.{renamed}", MessageType.Warning,
                    // Revert then Apply, as Unity's import settings order them.
                    (new GUIContent("Revert product edits", revert ?? "Takes the products back to the last time they matched the products file"), revert == null), (new GUIContent("Apply product names", $"Writes the products file; Unity recompiles {nameof(IapProductId)}"), canApply));
                if (picked == 1) {
                    IapProductsFile.Sync(settings);
                    refactorPlan = null;
                    GUIUtility.ExitGUI();
                }
                if (picked == 0) {
                    IapProductsFile.Revert(settings);
                    refactorPlan = null;
                    GUIUtility.ExitGUI();
                }

                if (!canApply || renames.Count == 0) return;
                var revision = IapProductsFile.Revision(settings);
                if (refactorRevision != revision) refactorPlan = null;
                if (GUILayout.Button(new GUIContent("Preview product usages", "Finds references to the old enum members by symbol; writes no scripts"))) {
                    refactorPlan = null;
                    refactorPlan = CodeRename.Preview(typeof(IapProductId), renames);
                    refactorRevision = revision;
                }
                if (refactorPlan == null) return;
                var files = refactorPlan.Paths.Count == 0 ? "No script references need changes." : string.Join("\n", refactorPlan.Paths);
                EditorGUILayout.HelpBox($"Refactor may write only these scripts before Apply regenerates the enum:\n{files}", MessageType.Info);
                if (GUILayout.Button(new GUIContent("Refactor usages + names", "Writes the reviewed scripts and then the catalog; stale previews stop without modifying scripts"))) {
                    IapProductsFile.Refactor(settings, refactorPlan, refactorRevision);
                    refactorPlan = null;
                    GUIUtility.ExitGUI();
                }
            }
        }

        /// <summary>Everything that would leave purchases unpaid, ungranted or unconfirmed, for the page and the build.</summary>
        /// <param name="page">For the settings page, which also tells what only the Editor meets.</param>
        internal static IEnumerable<SettingsIssue> Issues(IapSettings settings, bool page = false) {
            if (SettingsAssetUtils.OutsideResources<IapSettings>(IapSettings.ResourceName) is { } path) {
                yield return new SettingsIssue(BuildTarget.NoTarget, true, $"{path} is outside a Resources folder, so the game cannot load it and sells nothing.", "Move it", MoveSettings);
            }

            for (var i = 0; i < settings.Products.Count; i++) {
                var entry = settings.Products[i];
                if (settings.ApplePrefix.Length + entry.Id.Length > AppleIdLimit)
                    yield return new SettingsIssue(BuildTarget.iOS, true, $"Product {settings.ApplePrefix}{entry.Id} is over the App Store's {AppleIdLimit} characters.", fieldAsset: settings, fieldPath: $"{nameof(IapSettings.products)}.Array.data[{i}].{nameof(IapSettings.Entry.id)}");
                if (entry.Type is not IapProductType.Consumable) continue;

                var field = $"{nameof(IapSettings.products)}.Array.data[{i}].{nameof(IapSettings.Entry.granter)}";
                var name  = entry.Id.Length > 0 ? entry.Id : "A consumable";
                if (entry.Granter == null) {
                    yield return new SettingsIssue(BuildTarget.NoTarget, true, $"{name} has no Granter, so its purchases would never be given nor confirmed, and Google Play refunds them after three days.", fieldAsset: settings, fieldPath: field);
                } else if (!InBuilds(entry.Granter.GetType())) {
                    yield return new SettingsIssue(BuildTarget.NoTarget, true, $"{name}'s Granter, {entry.Granter.GetType().Name}, is in {entry.Granter.GetType().Assembly.GetName().Name}, an Editor-only assembly: Play mode runs it, builds do not have it; move it to a runtime assembly.",
                                                   fieldAsset: settings, fieldPath: field);
                }
            }

            foreach (var issue in IapProductsFile.Issues(settings)) yield return issue;

            // The page shows its own Apply and Revert for it.
            if (!page && !IapProductsFile.IsCurrent(settings)) {
                yield return new SettingsIssue(BuildTarget.NoTarget, true, $"{IapProductsFile.Path} does not list the products, so {nameof(IapProductId)} is out of date: press Apply on the page.");
            }

            if (!applePrefixPattern.IsMatch(settings.ApplePrefix)) {
                yield return new SettingsIssue(BuildTarget.iOS, true, "The Apple prefix takes letters, digits, '_', '.' and '-', as App Store product ids do.", fieldAsset: settings, fieldPath: nameof(IapSettings.applePrefix));
            }

            if (settings.FakeStore) {
                yield return new SettingsIssue(BuildTarget.NoTarget, false, "Fake Store is on: builds charge nothing and check no receipt. Turn it off before shipping.", "Turn off", () => TurnOffFakeStore(settings));
            } else if (settings.Products.Count > 0) {
                if (settings.GooglePlayKey.Length == 0) {
                    yield return new SettingsIssue(BuildTarget.Android, true, "The Google Play key is empty, so no purchase could be checked.", fieldAsset: settings, fieldPath: nameof(IapSettings.googlePlayKey));
                } else if (!IsPublicKey(settings.GooglePlayKey)) {
                    yield return new SettingsIssue(BuildTarget.Android, true, "The Google Play key is not the base64 public key from Play Console > Monetization setup > Licensing.",
                                                   fieldAsset: settings, fieldPath: nameof(IapSettings.googlePlayKey));
                }
            }

            static void TurnOffFakeStore(IapSettings settings) {
                var serialized = new SerializedObject(settings);
                serialized.FindProperty(nameof(IapSettings.fakeStore)).boolValue = false;
                serialized.ApplyModifiedProperties();
            }

            static bool IsPublicKey(string key) {
                try {
                    var bytes = Convert.FromBase64String(key);
                    var position = 0;
                    var outer = Element(bytes, ref position, bytes.Length, 0x30);
                    if (outer != bytes.Length) return false;
                    var algorithm = Element(bytes, ref position, outer, 0x30);
                    var oid = Element(bytes, ref position, algorithm, 0x06);
                    var rsaOid = new byte[] { 0x2a, 0x86, 0x48, 0x86, 0xf7, 0x0d, 0x01, 0x01, 0x01 };
                    if (oid - position != rsaOid.Length) return false;
                    for (var i = 0; i < rsaOid.Length; i++) if (bytes[position++] != rsaOid[i]) return false;
                    if (Element(bytes, ref position, algorithm, 0x05) != position || position != algorithm) return false;
                    var bits = Element(bytes, ref position, outer, 0x03);
                    if (bits != outer || position >= bits || bytes[position++] != 0) return false;
                    var sequence = Element(bytes, ref position, bits, 0x30);
                    if (sequence != bits) return false;
                    var modulus = Integer(bytes, ref position, sequence);
                    var exponent = Integer(bytes, ref position, sequence);
                    if (position != sequence || (modulus[^1] & 1) == 0 || (exponent[^1] & 1) == 0 || exponent.Length == 1 && exponent[0] < 3) return false;
                    using var rsa = RSA.Create();
                    rsa.ImportParameters(new RSAParameters { Modulus = modulus, Exponent = exponent });
                    return true;
                } catch (Exception exception) when (exception is FormatException or CryptographicException or ArgumentException) {
                    return false;
                }

                static int Element(byte[] bytes, ref int position, int end, int tag) {
                    if (position + 2 > end || bytes[position++] != tag) throw new FormatException("Invalid DER tag");
                    var length = (int) bytes[position++];
                    if ((length & 0x80) != 0) {
                        var count = length & 0x7f;
                        if (count is 0 or > 4 || position + count > end || bytes[position] == 0) throw new FormatException("Invalid DER length");
                        long size = 0;
                        for (var i = 0; i < count; i++) size = (size << 8) | bytes[position++];
                        if (size < 128 || size > end - position) throw new FormatException("Invalid DER length");
                        length = (int) size;
                    }
                    if (length > end - position) throw new FormatException("Truncated DER");
                    return position + length;
                }

                static byte[] Integer(byte[] bytes, ref int position, int end) {
                    var limit = Element(bytes, ref position, end, 0x02);
                    if (position == limit || (bytes[position] & 0x80) != 0) throw new FormatException("Invalid RSA integer");
                    if (bytes[position] == 0) {
                        if (++position == limit || (bytes[position] & 0x80) == 0) throw new FormatException("Noncanonical RSA integer");
                    }
                    var value = new byte[limit - position];
                    Buffer.BlockCopy(bytes, position, value, 0, value.Length);
                    position = limit;
                    return value;
                }
            }

            static bool InBuilds(Type type) {
                playerAssemblies ??= new HashSet<string>(CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies).Select(assembly => assembly.name));
                return playerAssemblies.Contains(type.Assembly.GetName().Name);
            }
        }

        // GetAssemblies takes some 150 ms and the page asks on every GUI event; a recompile reloads the domain, which
        // clears this with the assemblies it lists.
        private static HashSet<string> playerAssemblies;

        /// <summary>The project's asset wherever it is, Resources or not; null when the project never saved one.</summary>
        internal static IapSettings Find() => SettingsAssetUtils.Find<IapSettings>(IapSettings.ResourceName);

        internal const string AssetPath = "Assets/RiseOn/IAP/Resources/RiseOnIapSettings.asset";
        internal static IapSettings LoadOrCreate() {
            var settings = Find();
            if (settings) return settings;
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(AssetPath)!);
            AssetDatabase.Refresh();
            settings = ScriptableObject.CreateInstance<IapSettings>();
            AssetDatabase.CreateAsset(settings, AssetPath);
            AssetDatabase.SaveAssets();
            return settings;
        }

        private static void MoveSettings() {
            var from = SettingsAssetUtils.FindPath<IapSettings>(IapSettings.ResourceName);
            if (from == null) return;
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(AssetPath)!);
            AssetDatabase.Refresh();
            var error = AssetDatabase.MoveAsset(from, AssetPath);
            if (!string.IsNullOrEmpty(error)) Debug.LogError(error);
        }
    }

    [CustomEditor(typeof(IapSettings))]
    internal sealed class IapSettingsInspector : SettingsAssetInspector {
        protected override string PagePath => IapSettingsProvider.PagePath;
    }

    /// <summary>Stops a build whose purchases would go unpaid, ungranted or unconfirmed.</summary>
    internal sealed class IapBuildCheck : IPreprocessBuildWithReport {
        public int callbackOrder => int.MinValue;

        public void OnPreprocessBuild(BuildReport report) {
            if (report.summary.platform is not BuildTarget.Android and not BuildTarget.iOS) return;
            var settings = IapSettingsProvider.Find();
            if (!settings) return;

            var issues = IapSettingsProvider.Issues(settings).Where(issue => issue.Concerns(report.summary.platform)).ToList();
            foreach (var warning in issues.Where(issue => !issue.Blocking && !issue.IsInfo)) Debug.LogWarning("IAP: " + warning.Message);

            var blocking = issues.Where(issue => issue.Blocking).Select(issue => issue.Message).ToList();
            if (blocking.Count > 0) throw new BuildFailedException("IAP: fix these before building, Project Settings > RiseOn > IAP has a button for some:\n- " + string.Join("\n- ", blocking));
        }
    }
}