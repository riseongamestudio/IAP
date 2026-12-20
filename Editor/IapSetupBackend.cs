using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using RiseOn.Core.Editor;
using UnityEditor;

namespace RiseOn.Iap.Editor {
    internal sealed class IapSetupBackend : IIapSetupBackend {
        public string Revision => RiseOn.Core.Editor.Revision.Current();
        public bool Playing => EditorApplication.isPlayingOrWillChangePlaymode;
        public string State => AuthoringState();

        internal static string AuthoringState() {
            var settings = IapSettingsProvider.Find();
            var path = settings ? AssetDatabase.GetAssetPath(settings) : IapSettingsProvider.AssetPath;
            return Hash(Encoding.UTF8.GetBytes(
                (settings ? AssetDatabase.AssetPathToGUID(path) + "\n" + path + "\n" + EditorJsonUtility.ToJson(settings) + "\n" + EditorUtility.IsDirty(settings) : "absent") + "\n" +
                EditorApplication.isPlayingOrWillChangePlaymode + "\n" +
                string.Join("\n", new[] { path, IapProductsFile.Path, IapProductsFile.AppliedPath }.Select(output => output + ":" + FileHash(output) + ":" + FileHash(output + ".meta")))));
        }

        public List<FileChange> Preview(string id) {
            var settings = IapSettingsProvider.Find();
            if (id == IapSetupAction.Create) {
                if (settings)
                    return new List<FileChange>();
                RequireFree(IapSettingsProvider.AssetPath);
                var create = new List<FileChange> { Change(IapSettingsProvider.AssetPath, null, "create") };
                AddMetadata(create, new[] { IapSettingsProvider.AssetPath });
                return Sorted(create);
            }

            if (!settings)
                throw new InvalidOperationException("Create IAP settings before applying the product catalog.");
            Validate(settings);
            IapProductsFile.ReloadCheckpoint();
            if (!IapProductsFile.IsPending(settings) && !EditorUtility.IsDirty(settings))
                return new List<FileChange>();

            var changes = new List<FileChange>();
            var catalogChanged = !IapProductsFile.IsCurrent(settings);
            var snapshotChanged = File.Exists(IapProductsFile.AppliedPath) && !IapProductsFile.IsSnapshotCurrent(settings);
            var numbersMissing = settings.Products.Any(product => product.Number <= 0 && product.Id.Length > 0);
            if (numbersMissing || EditorUtility.IsDirty(settings))
                changes.Add(Change(AssetDatabase.GetAssetPath(settings), null, "update"));
            if (catalogChanged)
                changes.Add(Change(IapProductsFile.Path, null, File.Exists(IapProductsFile.Path) ? "update" : "create"));
            if (snapshotChanged || catalogChanged)
                changes.Add(Change(IapProductsFile.AppliedPath, null, File.Exists(IapProductsFile.AppliedPath) ? "update" : "create"));
            AddMetadata(changes, changes.Where(change => change.path.StartsWith("Assets/", StringComparison.Ordinal)).Select(change => change.path).ToArray());
            return Sorted(changes);
        }

        public void Apply(string id) {
            IssueService.RequireMutation();
            if (id == IapSetupAction.Create) {
                var settings = IapSettingsProvider.LoadOrCreate();
                AssetDatabase.SaveAssetIfDirty(settings);
                return;
            }

            var catalog = IapSettingsProvider.Find() ?? throw new InvalidOperationException("Create IAP settings before applying the product catalog.");
            Validate(catalog);
            IapProductsFile.ReloadCheckpoint();
            IapProductsFile.Sync(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
        }

        public List<FileChange> Readback(List<FileChange> changes) => changes.Select(change => {
            if (!File.Exists(change.path))
                throw new IOException("A planned output was not written.");
            return new FileChange(change.path, change.beforeHash, FileHash(change.path), change.operation);
        }).ToList();

        static void Validate(IapSettings settings) {
            if (!AssetDatabase.GetAssetPath(settings).StartsWith("Assets/", StringComparison.Ordinal))
                throw new InvalidOperationException("IAP settings must be a project-owned asset.");
            if (SettingsAssetUtility.OutsideResources<IapSettings>(IapSettings.ResourceName) is { } outside)
                throw new InvalidOperationException($"IAP settings must be inside Resources: {outside}.");
            var blocking = IapProductsFile.Diagnostics(settings).Where(issue => issue.Blocking).Select(issue => issue.Message).ToArray();
            if (blocking.Length > 0)
                throw new InvalidOperationException("IAP catalog is invalid:\n- " + string.Join("\n- ", blocking));
            if (IapProductsFile.HeadlessMutationProblem(settings) is { } problem)
                throw new InvalidOperationException(problem);
        }

        static void RequireFree(string path) {
            if (File.Exists(path) || Directory.Exists(path) || File.Exists(path + ".meta") || AssetDatabase.LoadMainAssetAtPath(path) != null)
                throw new InvalidOperationException("An IAP settings output path is occupied. Resolve it before creating settings.");
        }

        static List<FileChange> Sorted(List<FileChange> changes) => changes.OrderBy(change => change.path, StringComparer.Ordinal).ToList();
        static FileChange Change(string path, string after, string operation) => new(path, FileHash(path), after, operation);
        static string FileHash(string path) => File.Exists(path) ? Hash(File.ReadAllBytes(path)) : "";
        internal static string Hash(byte[] bytes) {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        static void AddMetadata(List<FileChange> changes, IEnumerable<string> outputs) {
            foreach (var output in outputs) {
                var path = output;
                while (path.StartsWith("Assets/", StringComparison.Ordinal)) {
                    if (!Path.GetFileName(path).StartsWith(".", StringComparison.Ordinal) && !File.Exists(path + ".meta") && !changes.Any(change => change.path == path + ".meta"))
                        changes.Add(Change(path + ".meta", null, "create"));
                    path = Path.GetDirectoryName(path)?.Replace('\\', '/') ?? "";
                }
            }
        }
    }
}