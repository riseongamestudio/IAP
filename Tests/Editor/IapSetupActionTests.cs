using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RiseOn.Core.Editor;
using RiseOn.Iap.Editor;

namespace RiseOn.Iap.Tests {
    public sealed class IapSetupActionTests {
        sealed class Backend : IIapSetupBackend {
            internal string revision = "project-before", state = "authoring-before";
            internal bool playing;
            internal int writes;
            internal Exception failure;
            internal Action previewing;
            internal List<FileChange> changes = new() { new FileChange("Assets/RiseOn/IAP/Generated/Products.RiseOnIapGenerator.additionalfile", "old", "new", "update") };
            public string Revision => revision;
            public string State => state;
            public bool Playing => playing;
            public List<FileChange> Preview(string id) {
                previewing?.Invoke();
                return changes.Select(change => new FileChange(change.path, change.beforeHash, change.afterHash, change.operation)).ToList();
            }
            public void Apply(string id) {
                writes++;
                if (failure != null)
                    throw failure;
            }
            public List<FileChange> Readback(List<FileChange> entries) => entries;
        }

        [TestCase(IapSetupAction.Create)]
        [TestCase(IapSetupAction.PreviewCatalog)]
        [TestCase(IapSetupAction.ApplyCatalog)]
        public void DiscoveryRegistersTypedHeadlessActions(string id) {
            Assert.That(ProviderRegistry.TryGetAction(id, out var action), Is.True);
            Assert.That(action, Is.InstanceOf<ITypedCoreAction>());
            Assert.That(action.Descriptor.headless, Is.True);
            Assert.That(action.Descriptor.requiresRequestId, Is.EqualTo(id != IapSetupAction.PreviewCatalog));
            Assert.That(action.Descriptor.inputSchema, Is.EqualTo("{}"));
        }

        [Test]
        public void PreviewListsCatalogAndApplyDelegatesOnceWithoutStoreCalls() {
            var backend = new Backend();
            var action = new IapSetupAction(IapSetupAction.ApplyCatalog, backend);
            var plan = action.Preview("{}");
            var result = action.Apply(plan, plan.revision);
            Assert.That(result.status, Is.EqualTo("applied"));
            Assert.That(result.changed, Is.True);
            Assert.That(backend.writes, Is.EqualTo(1));
        }

        [Test]
        public void CatalogPreviewIsReadOnly() {
            var backend = new Backend();
            var action = new IapSetupAction(IapSetupAction.PreviewCatalog, backend);
            var result = action.Apply(action.Preview("{}"), backend.revision);
            Assert.That(result.status, Is.EqualTo("previewed"));
            Assert.That(result.changed, Is.False);
            Assert.That(backend.writes, Is.Zero);
        }

        [Test]
        public void CurrentCatalogIsAccurateNoOp() {
            var backend = new Backend { changes = new List<FileChange>() };
            var action = new IapSetupAction(IapSetupAction.ApplyCatalog, backend);
            var plan = action.Preview("{}");
            var result = action.Apply(plan, plan.revision);
            Assert.That(result.status, Is.EqualTo("noOp"));
            Assert.That(result.changed, Is.False);
            Assert.That(backend.writes, Is.Zero);
        }

        [TestCase("revision")]
        [TestCase("authoring")]
        [TestCase("output")]
        [TestCase("tampered-list")]
        public void StalePlansCannotWrite(string change) {
            var backend = new Backend();
            var action = new IapSetupAction(IapSetupAction.ApplyCatalog, backend);
            var plan = action.Preview("{}");
            if (change == "revision")
                backend.revision = "edited";
            if (change == "authoring")
                backend.state = "edited";
            if (change == "output")
                backend.changes[0].beforeHash = "same-length-edit";
            if (change == "tampered-list")
                plan.changes.Clear();
            Assert.That(action.Apply(plan, plan.revision).status, Is.EqualTo("stalePlan"));
            Assert.That(backend.writes, Is.Zero);
        }

        [Test]
        public void PlayModeRefusesMutation() {
            var backend = new Backend { playing = true };
            var action = new IapSetupAction(IapSetupAction.ApplyCatalog, backend);
            var plan = action.Preview("{}");
            Assert.That(action.Apply(plan, plan.revision).status, Is.EqualTo("unsupportedMode"));
            Assert.That(backend.writes, Is.Zero);
        }

        [Test]
        public void SafetyErrorsAreSanitized() {
            var backend = new Backend { failure = new InvalidOperationException("PRIVATE PRODUCT") };
            var action = new IapSetupAction(IapSetupAction.ApplyCatalog, backend);
            var result = action.Apply(action.Preview("{}"), backend.revision);
            Assert.That(result.status, Is.EqualTo("needsInput"));
            StringAssert.DoesNotContain("PRIVATE", result.message);
            backend.failure = new IOException("PRIVATE PATH");
            result = action.Apply(action.Preview("{}"), backend.revision);
            Assert.That(result.status, Is.EqualTo("writeFailed"));
            StringAssert.DoesNotContain("PRIVATE", result.message);
        }
    }
}