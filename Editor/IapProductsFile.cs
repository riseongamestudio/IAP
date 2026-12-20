using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RiseOn.Core.Editor;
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
        internal const string AppliedPath = "Library/RiseOn/IapProductsApplied.json";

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
            foreach (var issue in Diagnostics(settings, includeKeys: false))
                yield return new SettingsIssue(issue.Target, issue.Blocking, issue.Message, fieldAsset: settings, fieldPath: issue.FieldPath);
        }

        internal static IEnumerable<IapSetupDiagnostic> Diagnostics(IapSettings settings, bool includeKeys = true) {
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < settings.Products.Count; index++) {
                var id = settings.Products[index].Id;
                if (!seenIds.Add(id)) continue;
                // The first product with the id, for Edit.
                var field = $"{nameof(IapSettings.products)}.Array.data[{index}].{nameof(IapSettings.Entry.id)}";
                if (id.Length == 0) {
                    yield return new IapSetupDiagnostic("product.id-missing", "A product has no id.", BuildTarget.NoTarget, true, "A product has no id.", fieldPath: field, key: includeKeys ? IapSetupDiagnostic.IdKey(index) : null);
                } else if (!productIdPattern.IsMatch(id) || id.StartsWith("android.test")) {
                    yield return new IapSetupDiagnostic("product.id-invalid", "A product id violates Google Play naming rules.", BuildTarget.NoTarget, true, $"Product {id}: Google Play takes 1 to 40 lower-case letters, digits, '_' and '.', starting with a letter or digit, and reserves android.test.",
                                                   fieldPath: field, key: includeKeys ? IapSetupDiagnostic.IdKey(index) : null);

                }
            }

            var products = settings.Products.Select((entry, index) => (entry, index)).ToList();
            // The edit target follows the current row, while the public ID counts groups per rule.
            // Neither a private store ID nor the last occurrence's position identifies a collision.
            var memberOrdinal = 0;
            var numberOrdinal = 0;
            foreach (var group in products.Where(product => product.entry.Id.Length > 0).GroupBy(product => Member(product.entry.Id)).Where(group => group.Count() > 1)) {
                var ids = group.Select(product => product.entry.Id).Distinct().ToList();
                yield return Issue(settings, "product.member-collision", "Multiple products generate the same C# enum member.", ids.Count == 1 ? $"Product {ids[0]} is listed more than once." : $"Products {string.Join(", ", ids)} all become {nameof(IapProductId)}.{group.Key}; rename one.", group.Last().index, includeKeys ? IapSetupDiagnostic.GroupKey(++memberOrdinal) : null);
            }

            // NewNumber never repeats a number of the list it adds to, so only two branches meet here, under one in a
            // hundred thousand for 200 products. Each number may be saved in enum fields on its branch, so only a
            // person can tell which product keeps it.
            foreach (var group in products.Where(product => product.entry.Number > 0).GroupBy(product => product.entry.Number).Where(group => group.Count() > 1)) {
                yield return Issue(settings, "product.number-collision", "Multiple products share a serialized product number.", $"Products {string.Join(", ", group.Select(product => product.entry.Id))} share the number {group.Key}. Remove the one serialized enum fields do not mean and add it again for a new number.", group.Last().index, includeKeys ? IapSetupDiagnostic.GroupKey(++numberOrdinal) : null);
            }

            static IapSetupDiagnostic Issue(IapSettings settings, string rule, string safeMessage, string message, int index, string key) {
                return new IapSetupDiagnostic(rule, safeMessage, BuildTarget.NoTarget, true, message, key: key, fieldPath: $"{nameof(IapSettings.products)}.Array.data[{index}].{nameof(IapSettings.Entry.id)}");
            }
        }

        /// <summary>The file says what the products say.</summary>
        internal static bool IsCurrent(IapSettings settings) => FileText() == Text(settings);

        /// <summary>Whether the local applied checkpoint contains this exact authored catalog.</summary>
        internal static bool IsSnapshotCurrent(IapSettings settings) => File.Exists(AppliedPath) && Snapshot(settings) == LoadAppliedJson();

        /// <summary>Authoring differs from the applied snapshot or cannot be generated, including invalid edits.</summary>
        internal static bool IsPending(IapSettings settings) => !IsCurrent(settings) || !CanApply(settings) || RevertProblem() == null && Snapshot(settings) != LoadAppliedJson();

        internal static bool CanApply(IapSettings settings) => !Issues(settings).Any();

        /// <summary>Returns a safe refusal for headless catalog writes that would rename or remove generated members.</summary>
        internal static string HeadlessMutationProblem(IapSettings settings) {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            var baseline = FileText();
            if (string.IsNullOrWhiteSpace(baseline)) baseline = AppliedFile();
            if (string.IsNullOrEmpty(baseline)) return null;

            var written = new Dictionary<int, string>();
            foreach (var line in baseline.Split('\n')) {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var parts = line.TrimEnd('\r').Split(' ');
                if (parts.Length != 2 || !int.TryParse(parts[0], out var number) || number <= 0 || !written.TryAdd(number, parts[1].Trim()))
                    return "The existing IAP product catalog is malformed. Repair it before applying through the headless action.";
            }

            var current = settings.Products.Where(entry => entry.Number > 0).ToDictionary(entry => entry.Number, entry => Member(entry.Id));
            var renames = written.Where(pair => current.TryGetValue(pair.Key, out var member) && member != pair.Value)
                .Select(pair => $"{pair.Value} -> {current[pair.Key]}").ToArray();
            var removals = written.Where(pair => !current.ContainsKey(pair.Key)).Select(pair => pair.Value).ToArray();
            if (renames.Length is 0 && removals.Length is 0) return null;

            var details = new List<string>();
            if (renames.Length > 0) details.Add("renames: " + string.Join(", ", renames));
            if (removals.Length > 0) details.Add("removed products: " + string.Join(", ", removals));
            return "IAP catalog members changed (" + string.Join("; ", details) + "). Use the production refactor workflow in Project Settings > RiseOn > IAP before regenerating the catalog.";

            static string AppliedFile() {
                var json = File.Exists(AppliedPath) ? File.ReadAllText(AppliedPath) : "";
                if (string.IsNullOrEmpty(json)) return "";
                try { return JsonUtility.FromJson<Applied>(json)?.file ?? ""; }
                catch (ArgumentException error) { throw new InvalidOperationException("The applied IAP catalog snapshot is malformed. Repair it before applying through the headless action.", error); }
            }
        }

        // A single synchronous page read. Actions and build checks keep their fresh existing gates.
        internal sealed class PageState {
            internal bool Pending, CanApply;
            internal string RevertProblem, Revision;
            internal List<(string From, string To)> Renames;
        }
        // Only Draw supplies validation from this same synchronous read. Actions use fresh gates.
        internal static PageState ReadPage(IapSettings settings, bool? canApply = null) {
            var file = FileText();
            var text = Text(settings);
            var result = new PageState { CanApply = canApply ?? CanApply(settings), RevertProblem = RevertProblemForFile(file) };
            result.Pending = file != text || !result.CanApply || result.RevertProblem == null && SnapshotForText(settings, text) != LoadAppliedJson();
            if (result.Pending) {
                result.Renames = RenamesFromFile(settings, file);
                if (result.CanApply && result.Renames.Count > 0) result.Revision = file + "\0" + JsonUtility.ToJson(settings);
            }
            return result;
        }

        /// <summary>The members whose name changed since the file was written, by number, as code names them.</summary>
        internal static List<(string From, string To)> Renames(IapSettings settings) => RenamesFromFile(settings, FileText());
        private static List<(string From, string To)> RenamesFromFile(IapSettings settings, string file) {
            var written = new Dictionary<int, string>();
            foreach (var line in file.Split('\n')) {
                var parts = line.Split(' ');
                if (parts.Length == 2 && int.TryParse(parts[0], out var number)) written[number] = parts[1].Trim();
            }

            return settings.Products.Where(entry => entry.Id.Length > 0 && written.TryGetValue(entry.Number, out var member) && member != Member(entry.Id))
                           .Select(entry => (written[entry.Number], Member(entry.Id))).ToList();
        }

        /// <summary>
        /// Numbers the products and writes the catalog after an explicit Apply; this never refactors scripts.
        /// </summary>
        internal static bool Sync(IapSettings settings) {
            if (!CanApply(settings)) return false;
            Number(settings);
            if (!IsPending(settings)) return false;

            if (IsCurrent(settings)) {
                Remember(settings);
                return true;
            }

            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.WriteAllText(Path, Text(settings), new UTF8Encoding(false));
            Remember(settings);
            AssetDatabase.Refresh();
            return true;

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
            if (File.Exists(AppliedPath) && File.ReadAllText(AppliedPath) == json) {
                if (appliedJson != json) { appliedJson = json; applied = null; }
                return;
            }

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
        private static string RevertProblemForFile(string file) {
            var last = LoadApplied();
            if (last == null) return "Revert is off.\nThis machine kept no products from the last time they matched the products file.";
            if (last.file != file) return "Revert is off.\nThe products file changed elsewhere (a pull, a merge) after this machine last wrote it.";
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

        private static string Snapshot(IapSettings settings) => SnapshotForText(settings, Text(settings));
        private static string SnapshotForText(IapSettings settings, string text) {
            return JsonUtility.ToJson(new Applied { file = text, products = settings.EditableProducts });
        }

        private static string FileText() {
            return File.Exists(Path) ? File.ReadAllText(Path) : "";
        }

        internal static void ReloadCheckpoint() {
            appliedJson = null;
            applied = null;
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