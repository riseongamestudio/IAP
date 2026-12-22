using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using RiseOn.Bootstrap;
using UnityEngine;

namespace RiseOn.Iap {
    internal sealed class IapBootStep : BootStep {
        internal enum Stage { Connect }
        public override BootStepSettings CreateDefaults() {
            var result = new BootStepSettings { Background = true };
            result.Stages.Add(new("Connect", "Connecting store"));
            return result;
        }
        public override string Name => "IAP";
        public override bool CanRetry => true;
        public override void Declare(BootDeclaration declaration) { declaration.Stages<Stage>(); }
        public override async UniTask<BootResult> ExecuteAsync(BootContext context, CancellationToken token) {
            try {
                context?.Begin(Stage.Connect);
                context?.Indeterminate();
                var connected = await IapSdk.InitializeAsync(token);
                if (!IapSdk.IsSupported) return BootResult.NotApplicable("IAP supports Android and iOS only.", true);
                return connected ? BootResult.Succeeded(Application.isEditor ? "Editor fake store connected; catalog fetch continues" : "Store connected; catalog fetch continues")
                    : BootResult.Skipped("No IAP products are configured.", true);
            } catch (OperationCanceledException) { return BootResult.Canceled("IAP startup canceled."); }
            catch (Exception error) {
                return BootResult.Failed(new BootFailure("RiseOn.Iap", error.GetType().Name, "Connect", "Store connection failed", string.IsNullOrWhiteSpace(error.Message) ? "The store did not connect." : error.Message, new[] { BootAction.Retry }, exception: error));
            }
        }
        public override UniTask<BootResult> RecoverAsync(BootAction action, BootContext context, CancellationToken token) {
            if (action is not BootAction.Retry) throw new InvalidOperationException("IAP supports Retry only.");
            return ExecuteAsync(context, token);
        }
    }
}