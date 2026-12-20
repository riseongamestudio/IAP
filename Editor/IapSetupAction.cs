using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RiseOn.Core.Editor;

namespace RiseOn.Iap.Editor {
    /// <summary>Headless IAP authoring actions. They only inspect or write project catalog files; they never contact a store or purchase anything.</summary>
    internal sealed class IapSetupAction : ICoreAction {
        internal const string Create = "iap.settings.create";
        internal const string PreviewCatalog = "iap.catalog.preview";
        internal const string ApplyCatalog = "iap.catalog.apply";

        readonly IIapSetupBackend backend;
        public ActionDescriptor Descriptor {
            get;
        }

        internal IapSetupAction(string id) : this(id, new IapSetupBackend()) { }
        internal IapSetupAction(string id, IIapSetupBackend backend) {
            if (id is not (Create or PreviewCatalog or ApplyCatalog))
                throw new ArgumentException("Unknown IAP setup action.", nameof(id));
            this.backend = backend ?? throw new ArgumentNullException(nameof(backend));
            Descriptor = new ActionDescriptor {
                id = id,
                kind = id == PreviewCatalog ? ActionKind.Edit : ActionKind.Mutation,
                headless = true,
                requiresRequestId = id != PreviewCatalog,
                requiresRecompile = id == ApplyCatalog,
                description = id == Create ? "Create authored IAP settings without replacing an existing asset" : id == PreviewCatalog ? "Preview the IAP catalog and validation state without writing" : "Apply the validated IAP product catalog through the official writer",
                sideEffects = id == Create ? "Creates IAP settings and Unity metadata; never contacts a store" : id == PreviewCatalog ? "None" : "Writes only the authored IAP settings/catalog files and Unity metadata; never purchases or contacts a store"
            };
        }

        public ActionPlan Preview(string inputJson) {
            ActionInput.Parse<EmptyActionInput>(inputJson);
            var revision = backend.Revision;
            var state = backend.State;
            var changes = backend.Preview(Descriptor.id);
            if (revision != backend.Revision || state != backend.State)
                throw new InvalidOperationException("IAP authoring changed during preview. Preview again.");
            return new ActionPlan {
                actionId = Descriptor.id,
                inputJson = inputJson ?? "{}",
                revision = revision,
                preparationJson = state,
                changes = changes,
                requiresRecompile = Descriptor.requiresRecompile && changes.Any(change => string.Equals(change.path, IapProductsFile.Path, StringComparison.OrdinalIgnoreCase)),
                warnings = changes.Any(change => string.IsNullOrEmpty(change.afterHash))
                    ? new[] { "Unity serializes IAP settings and metadata on execution; paths with no predicted after-hash are included for review." }
                    : Array.Empty<string>()
            };
        }

        public ActionResult Apply(ActionPlan plan, string expectedRevision) {
            if (plan == null || string.IsNullOrEmpty(expectedRevision) || plan.revision != expectedRevision || expectedRevision != backend.Revision)
                return Error("stalePlan", "IAP project revision changed. Preview again.");
            if (plan.actionId != Descriptor.id)
                return Error("invalidInput", "The plan belongs to another action.");
            try {
                ActionInput.Parse<EmptyActionInput>(plan.inputJson);
            } catch (ArgumentException) {
                return Error("invalidInput", "IAP setup requires an empty JSON object.");
            }
            try {
                if (string.IsNullOrEmpty(plan.preparationJson) || plan.preparationJson != backend.State)
                    return Error("stalePlan", "IAP authoring, catalog or local outputs changed. Preview again.");
                if (Descriptor.id != PreviewCatalog && backend.Playing)
                    return Error("unsupportedMode", "Change IAP settings outside Play mode.");
                var changes = backend.Preview(Descriptor.id);
                if (expectedRevision != backend.Revision || plan.preparationJson != backend.State || !SameChanges(plan.changes, changes))
                    return Error("stalePlan", "IAP outputs changed after preview. Preview again.");
                if (Descriptor.id == PreviewCatalog)
                    return new ActionResult { status = "previewed", changes = changes };
                if (changes.Count == 0)
                    return new ActionResult { status = "noOp" };
                backend.Apply(Descriptor.id);
                return new ActionResult {
                    status = "applied",
                    changed = true,
                    changes = backend.Readback(changes),
                    requiresRecompile = changes.Any(change => string.Equals(change.path, IapProductsFile.Path, StringComparison.OrdinalIgnoreCase))
                };
            } catch (InvalidOperationException) {
                return Error("needsInput", "IAP setup needs valid authored settings. Review the catalog and preview again; product renames/removals use the production refactor workflow.");
            } catch (IOException) {
                return Error("writeFailed", "IAP setup could not write its project files. Check file access and preview again.");
            } catch (UnauthorizedAccessException) {
                return Error("writeFailed", "IAP setup files are not writable. Check file access and preview again.");
            }
        }

        static bool SameChanges(List<FileChange> first, List<FileChange> second) => first != null && second != null && first.Count == second.Count && first.Zip(second,
            (a, b) => a != null && b != null && a.path == b.path && a.beforeHash == b.beforeHash && a.afterHash == b.afterHash && a.operation == b.operation).All(equal => equal);
        static ActionResult Error(string code, string message) => new() { status = code, errorCode = code, message = message };
    }

    internal interface IIapSetupBackend {
        string Revision {
            get;
        }
        string State {
            get;
        }
        bool Playing {
            get;
        }
        List<FileChange> Preview(string id);
        void Apply(string id);
        List<FileChange> Readback(List<FileChange> changes);
    }
}