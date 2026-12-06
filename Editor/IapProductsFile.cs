using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RiseOn.Utils.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Iap.Editor {
    /// <summary>
    /// The products as the pack's source generator reads them, one "number Member" line each; it compiles them into RiseOn.Iap as <see cref="IapProductId"/>.<br/>
    /// Written only by an explicit catalog action; imports report pending work without modifying assets or scripts.<br/>
    /// Symbol refactoring has a separate preview and action before the catalog is regenerated.
    /// </summary>
    internal sealed class IapProductsFile : AssetPostprocessor {
        // Unity hands a project's *.{generator assembly}.additionalfile to that generator.
        internal const string Path = "Assets/RiseOn/IAP/Generated/Products.RiseOnIapGenerator.additionalfile";

        /// <summary>While the settings page draws: it saves the asset on every edit, and writes the file only when Apply is pressed or chosen as it closes.</summary>
        internal static bool held;
        // Google Play's product-id rule also gates catalog actions.
        private static readonly Regex productIdPattern = new("^[a-z0-9][a-z0-9_.]{0,39}$");

        // The products as they were the last time the page saw them match the file, for Revert. In Library, as only this machine kept them.
        private const string AppliedPath = "Library/RiseOn/IapProductsApplied.json";

        private static string  appliedJson;
        private static Applied applied;

        [Serializable]
        private sealed class Applied {
            public string                  file;
            public List<IapSettings.Entry> products;
        }

        /// <summary>
        /// Products that make the same member, one id listed twice or ids that differ only in case or separators, or that share a number, each with the id to edit: the later one's.
        /// </summary>
        internal static IEnumerable<SettingsIssue> Issues(IapSettings settings) {
            var productIds = settings.Products.Select(entry => entry.Id).ToList();
            foreach (var id in productIds.Distinct()) {
                // The first product with the id, for Edit.
                var field = $"{nameof(IapSettings.products)}.Array.data[{productIds.IndexOf(id)}].{nameof(IapSettings.Entry.id)}";
                if (id.Length == 0) {
                    yield return new SettingsIssue(BuildTarget.NoTarget, true, "A product has no id.", fieldAsset: settings, fieldPath: field);
                } else if (!productIdPattern.IsMatch(id) || id.StartsWith("android.test")) {
                    yield return new SettingsIssue(BuildTarget.NoTarget, true, $"Product {id}: Google Play takes 1 to 40 lower-case letters, digits, '_' and '.', starting with a letter or digit, and reserves android.test.",
                                                   fieldAsset: settings, fieldPath: field);

                }
            }

            var products = settings.Products.Select((entry, index) => (entry, index)).ToList();
            foreach (var group in products.Where(product => product.entry.Id.Length > 0).GroupBy(product => Member(product.entry.Id)).Where(group => group.Count() > 1)) {
                var ids = group.Select(product => product.entry.Id).Distinct().ToList();
                yield return Issue(settings, ids.Count == 1 ? $"Product {ids[0]} is listed more than once." : $"Products {string.Join(", ", ids)} all become {nameof(IapProductId)}.{group.Key}; rename one.", group.Last().index);
            }

            // NewNumber never repeats a number of the list it adds to, so only two branches meet here, under one in a
            // hundred thousand for 200 products. Each number may be saved in enum fields on its branch, so only a
            // person can tell which product keeps it.
            foreach (var group in products.Where(product => product.entry.Number > 0).GroupBy(product => product.entry.Number).Where(group => group.Count() > 1)) {
                yield return Issue(settings, $"Products {string.Join(", ", group.Select(product => product.entry.Id))} share the number {group.Key}. Remove the one serialized enum fields do not mean and add it again for a new number.", group.Last().index);
            }

            static SettingsIssue Issue(IapSettings settings, string message, int index) {
                return new SettingsIssue(BuildTarget.NoTarget, true, message, fieldAsset: settings, fieldPath: $"{nameof(IapSettings.products)}.Array.data[{index}].{nameof(IapSettings.Entry.id)}");
            }
        }

        /// <summary>The file says what the products say.</summary>
        internal static bool IsCurrent(IapSettings settings) => FileText() == Text(settings);

        /// <summary>Authoring differs from the applied snapshot or cannot be generated, including invalid edits.</summary>
        internal static bool IsPending(IapSettings settings) => !IsCurrent(settings) || !CanApply(settings) || RevertProblem() == null && Snapshot(settings) != LoadAppliedJson();

        internal static bool CanApply(IapSettings settings) => !Issues(settings).Any();

        /// <summary>The members whose name changed since the file was written, by number, as code names them.</summary>
        internal static List<(string From, string To)> Renames(IapSettings settings) {
            var written = new Dictionary<int, string>();
            foreach (var line in FileText().Split('\n')) {
                var parts = line.Split(' ');
                if (parts.Length == 2 && int.TryParse(parts[0], out var number)) written[number] = parts[1].Trim();
            }

            return settings.Products.Where(entry => entry.Id.Length > 0 && written.TryGetValue(entry.Number, out var member) && member != Member(entry.Id))
                           .Select(entry => (written[entry.Number], Member(entry.Id))).ToList();
        }

        /// <summary>
        /// Numbers the products and writes the catalog after an explicit Apply; this never refactors scripts.
        /// </summary>
        internal static void Sync(IapSettings settings) {
            if (!CanApply(settings)) return;
            Number(settings);
            if (!IsPending(settings)) return;

            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.WriteAllText(Path, Text(settings), new UTF8Encoding(false));
            Remember(settings);
            AssetDatabase.Refresh();

            static void Number(IapSettings settings) {
                var asset    = new SerializedObject(settings);
                var products = asset.FindProperty(nameof(IapSettings.products));
                for (var i = 0; i < products.arraySize; ++i) {
                    var number = products.GetArrayElementAtIndex(i).FindPropertyRelative(nameof(IapSettings.Entry.number));
                    if (number.intValue > 0) continue;

                    number.intValue = settings.NewNumber();
                    asset.ApplyModifiedPropertiesWithoutUndo();
                }

                AssetDatabase.SaveAssetIfDirty(settings);
            }
        }

        /// <summary>Captures both catalog states so a reviewed refactor cannot apply after another edit or import.</summary>
        internal static string Revision(IapSettings settings) {
            return FileText() + "\0" + JsonUtility.ToJson(settings);
        }

        /// <summary>Applies only the reviewed scripts before generating the new enum in the same refresh.</summary>
        internal static void Refactor(IapSettings settings, CodeRename.Plan plan, string revision) {
            if (revision != Revision(settings) || !IsPending(settings) || !CanApply(settings)) throw new InvalidOperationException("IAP: catalog preview is stale; preview again.");
            CodeRename.Apply(plan);
            Sync(settings);
        }

        /// <summary>Keeps the products while the file matches them, so <see cref="Revert"/> can come back to them; the page calls it as it draws.</summary>
        internal static void Remember(IapSettings settings) {
            var json = Snapshot(settings);
            if (json == LoadAppliedJson()) return;

            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(AppliedPath)!);
            File.WriteAllText(AppliedPath, json, new UTF8Encoding(false));
            appliedJson = json;
            applied     = null;
        }

        /// <summary>Why <see cref="Revert"/> cannot run, as a button's tooltip; null when it can.</summary>
        internal static string RevertProblem() {
            var last = LoadApplied();
            if (last == null) return "Revert is off.\nThis machine kept no products from the last time they matched the products file.";
            if (last.file != FileText()) return "Revert is off.\nThe products file changed elsewhere (a pull, a merge) after this machine last wrote it.";
            return null;
        }

        /// <summary>Takes the products back to when the file last matched them, with undo; check <see cref="RevertProblem"/> first.</summary>
        internal static void Revert(IapSettings settings) {
            var last = JsonUtility.FromJson<Applied>(LoadAppliedJson());
            Undo.RecordObject(settings, "Revert IAP Products");
            settings.EditableProducts.Clear();
            settings.EditableProducts.AddRange(last.products);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
        }

        private static string Snapshot(IapSettings settings) {
            return JsonUtility.ToJson(new Applied { file = Text(settings), products = settings.EditableProducts });
        }

        private static string FileText() {
            return File.Exists(Path) ? File.ReadAllText(Path) : "";
        }

        private static string LoadAppliedJson() {
            appliedJson ??= File.Exists(AppliedPath) ? File.ReadAllText(AppliedPath) : "";
            return appliedJson;
        }

        private static Applied LoadApplied() {
            var json = LoadAppliedJson();
            if (json.Length == 0) return null;

            try {
                applied ??= JsonUtility.FromJson<Applied>(json);
            } catch (ArgumentException) {
                // A file cut short reads as none.
                return null;
            }

            return applied;
        }

        /// <summary>Snake case and dots to PascalCase: <c>no_ads</c> becomes <c>NoAds</c>.</summary>
        internal static string Member(string id) {
            var builder = new StringBuilder();
            var upper   = true;
            foreach (var c in id) {
                if (!char.IsLetterOrDigit(c)) {
                    upper = true;
                    continue;
                }

                builder.Append(upper ? char.ToUpperInvariant(c) : c);
                upper = false;
            }

            if (builder.Length == 0 || char.IsDigit(builder[0])) builder.Insert(0, '_');
            return builder.ToString();
        }

        private static string Text(IapSettings settings) {
            var text = new StringBuilder();
            foreach (var entry in settings.Products.Where(entry => entry.Id.Length > 0).OrderBy(entry => entry.Number)) {
                text.Append($"{entry.Number} {Member(entry.Id)}\n");
            }

            return text.ToString();
        }

        // A pull or a merge changed the settings, or someone deleted the file.
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom) {
            if (held) return;
            if (!imported.Any(path => System.IO.Path.GetFileNameWithoutExtension(path) is IapSettings.ResourceName) && !deleted.Contains(Path)) return;

            var settings = IapSettingsProvider.Find();
            if (settings && IsPending(settings)) Debug.LogWarning($"IAP: catalog changes are pending. Open Project Settings > RiseOn > IAP to preview refactoring or Apply; importing never changes scripts or assigns numbers.");
        }
    }
}