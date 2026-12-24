using System;
using System.Linq;
using Newtonsoft.Json;
using RiseOn.Core.Editor;

namespace RiseOn.Iap.Editor {
    [Serializable]
    internal sealed class IapFakeAccountInput {
        /// <summary>The product's id on the settings page.</summary>
        [JsonProperty(Required = Required.Always)] public string product;
        [JsonProperty(Required = Required.Always)] public bool owns;
    }

    /// <summary>The settings page's Fake store account, for the CLI. It also runs in Play mode, where a loss reaches the running game.</summary>
    internal sealed class IapFakeAccountAction : ICoreAction {
        internal const string Id = "iap.fakeaccount.set";

        public ActionDescriptor Descriptor { get; } = new() {
            id = Id, headless = true, kind = ActionKind.Mutation,
            description = "Make the Editor's fake store account own a product, or lose it as after a refund or an ended subscription",
            sideEffects = "Changes only this user's fake store account"
        };

        public ActionPlan Preview(string inputJson) {
            StoreId(inputJson);
            return new ActionPlan { actionId = Id, inputJson = inputJson, revision = Revision.Current() };
        }

        public ActionResult Apply(ActionPlan plan, string expectedRevision) {
            if (plan == null || plan.actionId != Id || plan.revision != expectedRevision || plan.revision != Revision.Current()) return new ActionResult { status = "stalePlan", errorCode = "stalePlan" };
            var (id, owns) = StoreId(plan.inputJson);
            if (IapFakeAccount.Owns(id) == owns) return new ActionResult { status = "noOp" };
            IapFakeAccount.Set(id, owns);
            return new ActionResult { status = "applied", changed = true };
        }

        private static (string Id, bool Owns) StoreId(string json) {
            var input    = ActionInput.Parse<IapFakeAccountInput>(json);
            var settings = IapSettingsProvider.Find();
            var known    = settings && settings.Products.Any(entry => entry.Id == input.product && entry.Type is not IapProductType.Consumable);
            if (!known) throw new ArgumentException($"\"{input.product}\" is not a non-consumable or subscription of Project Settings > RiseOn > IAP.");
            return (settings.StoreId(input.product), input.owns);
        }
    }
}