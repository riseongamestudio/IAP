using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using RiseOn.Core.Editor;
using UnityEditor;

namespace RiseOn.Iap.Editor {
    // Data only. The settings UI owns callbacks; AI never constructs or serializes SettingsIssue.
    internal sealed class IapSetupDiagnostic {
        internal readonly string Rule, SafeMessage, Message, FieldPath, Key;
        internal readonly BuildTarget Target;
        internal readonly bool Blocking;
        internal IapSetupDiagnostic(string rule, string safeMessage, BuildTarget target, bool blocking, string message,
            string fieldPath = null, string key = "settings") {
            Rule = rule; SafeMessage = safeMessage; Target = target; Blocking = blocking;
            Message = message; FieldPath = fieldPath; Key = key;
        }

        // Serialized positive unique product numbers are stable identifiers. Invalid rows use
        // their collection position; never derive an exported key from an authored store ID.
        internal sealed class ProductKeys {
            readonly IapSettings settings;
            Dictionary<int, int> counts;
            string[] keys;
            internal ProductKeys(IapSettings settings) => this.settings = settings;
            internal string Get(int index) {
                if (keys == null) {
                    counts = new Dictionary<int, int>();
                    keys = new string[settings.Products.Count];
                    foreach (var row in settings.Products) {
                        counts.TryGetValue(row.Number, out var count);
                        counts[row.Number] = count + 1;
                    }
                }
                if (keys[index] != null) return keys[index];
                var entry = settings.Products[index];
                return keys[index] = entry.Number > 0 && counts[entry.Number] == 1
                    ? "product-" + Hash(entry.Number.ToString(CultureInfo.InvariantCulture)) + "-0"
                    : "product-row-" + index.ToString(CultureInfo.InvariantCulture);
            }
        }
        internal static string IdKey(int index) => "id-row-" + index.ToString(CultureInfo.InvariantCulture);
        internal static string GroupKey(int index) => "group-row-" + index.ToString(CultureInfo.InvariantCulture);
        static string Hash(string value) {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "").ToLowerInvariant();
        }
    }

    [InitializeOnLoad]
    internal static class IapAiRegistration {
        static IapAiRegistration() {
            var actions = new List<ICoreAction>();
            ProviderRegistry.Register<EmptyActionInput>(new IapSetupAction(IapSetupAction.Create), actions);
            ProviderRegistry.Register<EmptyActionInput>(new IapSetupAction(IapSetupAction.PreviewCatalog), actions);
            ProviderRegistry.Register<EmptyActionInput>(new IapSetupAction(IapSetupAction.ApplyCatalog), actions);
            ProviderRegistry.Register<IapFakeAccountInput>(new IapFakeAccountAction(), actions);
            ProviderRegistry.Register(new IapIssueProvider(), actions.ToArray());
        }
    }

    internal sealed class IapIssueProvider : IIssueProvider {
        public string Id => "iap";
        public string DisplayName => "RiseOn IAP";

        public IEnumerable<IssueDescriptor> Collect(IssueCollectContext context) {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (!string.IsNullOrEmpty(context.Pack) && !string.Equals(context.Pack, Id, StringComparison.OrdinalIgnoreCase))
                return Array.Empty<IssueDescriptor>();
            try {
                var settings = IapSettingsProvider.Find();
                var subject = settings == null ? "iap.settings" : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(settings));
                if (string.IsNullOrEmpty(subject)) subject = "iap.settings";
                return CollectSettings(settings, context, subject);
            } catch (Exception) {
                // Core includes exception.Message in providerErrors. Do not pass asset values or paths through it.
                return Filter(new[] { new IssueDescriptor("iap/validation/unavailable", "iap.validation-unavailable",
                    IssueSeverity.Error, true, "all", "IAP validation could not complete. Inspect the IAP settings and player assembly graph locally.", "iap.settings") { scope = "build" } }, context);
            }
        }

        internal static IssueDescriptor[] CollectSettings(IapSettings settings, IssueCollectContext context, string subject,
            PlayerAssemblyGraph.Snapshot graph = null) {
            if (settings == null) return Filter(new[] { new IssueDescriptor("iap/settings/missing", "iap.settings-missing",
                IssueSeverity.Info, false, "all", "No IAP settings asset exists. Boot uses an empty catalog.", "iap.settings") }, context);
            if (context.Scope == "settings" || context.Target is not (BuildTarget.NoTarget or BuildTarget.Android or BuildTarget.iOS))
                return Array.Empty<IssueDescriptor>();
            // Materialize inside the guarded caller: no deferred exception can leak raw validator data.
            return Filter(IapSettingsProvider.Diagnostics(settings, graph: graph).Select(issue => {
                var target = issue.Target == BuildTarget.NoTarget ? "all" : issue.Target.ToString();
                var id = "iap/" + subject + "/" + issue.Key + "/" + issue.Rule;
                return new IssueDescriptor(id, "iap." + issue.Rule, issue.Blocking ? IssueSeverity.Error : IssueSeverity.Warning,
                    issue.Blocking, target, issue.SafeMessage, subject,
                    issue.FieldPath == null ? null : new IssueEditLocator(subject, issue.FieldPath, IapSettingsProvider.PagePath)) { scope = "build" };
            }), context);
        }

        static IssueDescriptor[] Filter(IEnumerable<IssueDescriptor> issues, IssueCollectContext context) => issues.Where(issue =>
            (context.Scope == "all" || context.Scope == issue.scope)
            && (context.IncludeInfo || issue.severity != IssueSeverity.Info)
            && (context.Target == BuildTarget.NoTarget || issue.Concerns(context.Target))
            // IapBuildCheck only validates Android and iOS; do not invent desktop build blockers.
            && (issue.scope != "build" || context.Target is BuildTarget.NoTarget or BuildTarget.Android or BuildTarget.iOS))
            .OrderBy(issue => issue.id, StringComparer.Ordinal).ToArray();
    }
}