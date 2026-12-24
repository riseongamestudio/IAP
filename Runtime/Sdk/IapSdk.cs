using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using RiseOn.Bootstrap;
using RiseOn.Core;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Purchasing;
using UnityEngine.Purchasing.Security;

namespace RiseOn.Iap {
    /// <summary>
    /// Unity IAP, connected by IapSdk.Boot; catalog and ownership fetches continue after the step completes.<br/>
    /// A paid consumable goes to its product's <see cref="IIapGranter"/> before confirmation; the pack confirms other purchases itself and reports ownership through <see cref="Owns"/> and <see cref="OwnershipChanged"/>.<br/>
    /// Unity's thread only; every event comes on it.
    /// </summary>
    public static class IapSdk {
        internal static readonly IapBootStep boot = new();
        public static BootStep Boot => boot;
        public static bool IsSupported => Application.isEditor || Application.platform is RuntimePlatform.Android or RuntimePlatform.IPhonePlayer;
        private static bool initialized;
        private static StoreConnectionFailureDescription connectionFailure;

        // Transactions this session handed to a grant or to the store's confirmation and not confirmed yet: the store hands one
        // again on a restore or a reconnection, and none may be granted or confirmed twice in one session.
        private static readonly HashSet<string> handling = new();
        // Keep successful confirmations for this session: a repeated live pending callback must not grant or report revenue again.
        private static readonly HashSet<string> confirmed = new();
        // A later answer for an earlier deferred transaction must not settle a new request for the same product.
        private static readonly HashSet<string> deferredTransactions = new();

        // Pending transactions the store handed before their product was fetched, kept for the fetch after the products: Unity takes their type
        // as Unknown, so Google Play would only acknowledge a consumable rather than consume it and hand it again, and their price is unknown.
        // Unity hands a transaction to OnPurchasePending once a session, so that later fetch is where they go on.
        private static readonly HashSet<string> waiting = new();

        private static readonly HashSet<string> ownedByStore = new();
        private static readonly HashSet<string> boughtHere   = new();
        private static readonly HashSet<string> owned        = new();
        private static bool ownershipAnswered;

        private static IapSettings settings;
        private static StoreController store;
        private static IapFakeStore fakeStore;
        private static CrossPlatformValidator validator;
        private static Running running;
        private static bool purchasesRequested;
        private static bool purchasesRequestedEarly;
        // The products came back, or their fetch gave up: no later fetch of them will ask for the purchases again.
        private static bool productsDone;
        private static int purchasesRetries;
        private static bool ready;
        private static UniTaskCompletionSource readySource = new();
        private static UniTaskCompletionSource<bool> purchasesAnswer;

        /// <summary>Products or ownership changed: the store answered, a purchase went through, an ownership ended.</summary>
        public static event Action Changed;

        /// <summary>
        /// The store confirmed a purchase handled in this session; each purchase once.<br/>
        /// The analytics pack logs its revenue from here when installed.
        /// </summary>
        public static event Action<IapPurchase> Purchased;

        /// <summary>
        /// The store deferred the current request. Raised before PurchaseAsync returns Deferred.
        /// Save a nonempty TransactionId for attribution only. Approval and delivery can occur in a later session.
        /// </summary>
        public static event Action<IapOrder> Deferred;

        /// <summary>A consumable's granter gave an order's content and saved it; the pack confirms it right after.</summary>
        public static event Action<IapOrder> Granted;

        /// <summary>
        /// A non-consumable or subscription became owned or stopped being: bought, restored, found among the account's purchases at launch, refunded, lapsed.<br/>
        /// Ownership starts false and the first answer of the store comes a moment after launch, so code that listens late reads <see cref="Owns"/> once as it starts listening.
        /// </summary>
        public static event Action<IapProductId, bool> OwnershipChanged;

        private static IapSettings Settings => settings ??= IapSettings.Load();

        /// <summary>The store returned the account's purchases, or said it could not, so <see cref="Owns"/> holds its answer; the products come before, or after a failed try that is retried meanwhile.</summary>
        public static bool IsReady => ready;

        /// <summary>A purchase is running; another one returns <see cref="IapCode.Busy"/> until it ends.</summary>
        public static bool IsPurchasing => running != null;

        /// <summary>The product with the store's price once it answered.</summary>
        public static IapProduct Product(IapProductId product) {
            EnsureInitialized();
            var entry = Entry(product);
            return new IapProduct(entry.Id, entry.Type, store?.GetProductById(entry.Id));
        }

        /// <summary>
        /// The account has this non-consumable or live subscription, as the store says, or it was bought in this session.<br/>
        /// Until the store answers, a moment after launch or later when it cannot be reached, this is the store's last answer on this device.<br/>
        /// <see cref="OwnershipChanged"/> tells what the store answers first in each session, and every change after that.
        /// </summary>
        public static bool Owns(IapProductId product) {
            EnsureInitialized();
            var entry = Entry(product);
            if (entry.Type is IapProductType.Consumable) throw new ArgumentException($"{nameof(IapSdk)}: {product} is consumable, and the store keeps no ownership of those");

            return owned.Contains(entry.Id);
        }

        /// <summary>
        /// Opens the store's payment sheet, after waiting for Boot and the store's first answer.<br/>
        /// Before this returns <see cref="IapCode.Purchased"/>, a consumable is granted and saved or ownership is recorded, and confirmation has been sent.<br/>
        /// Only <see cref="Purchased"/> reports the store's successful confirmation callback.<br/>
        /// Throws for a consumable with no granter. Canceling ends only this wait: an open payment sheet stays, and its outcome still arrives through the events.
        /// </summary>
        public static async UniTask<Result<IapCode>> PurchaseAsync(IapProductId target, CancellationToken token = default) {
            const string operation = nameof(PurchaseAsync);
            token.ThrowIfCancellationRequested();
            if (!IsSupported) return Unsupported(operation);
            if (!await WaitForReadyAsync(token)) return NotReady(operation);
            var entry = Entry(target);
            if (entry.Type is IapProductType.Consumable && entry.Granter == null) throw new InvalidOperationException($"{nameof(IapSdk)}: {entry.Id} has no Granter in Project Settings > RiseOn > IAP, so nothing would give it");
            if (running != null) return Failure(IapCode.Busy, operation, $"A purchase is already running. Wait until {nameof(IsPurchasing)} is false, and disable the buy button meanwhile.");

            var product = store?.GetProductById(entry.Id);
            if (product is not { availableToPurchase: true }) {
                Debug.LogWarning($"{nameof(IapSdk)}: the store has not returned {entry.Id}, check it in the store's console");
                return Failure(IapCode.NotAvailable, operation, $"The store did not return {entry.Id}. Check its id and status in App Store Connect or the Play Console, or try again later.");
            }

            var current = running = new Running(Settings.StoreId(entry.Id));
            return await BuyAsync(current, product).AttachExternalCancellation(token);

            // Lasts as long as the payment sheet, whether or not the caller still waits.
            static async UniTask<Result<IapCode>> BuyAsync(Running current, Product product) {
                using var leave = PlannedLeave.Begin();
                store.PurchaseProduct(product);
                return await current.Source.Task;
            }
        }

        /// <summary>
        /// Asks the store again for every non-consumable and subscription the account owns, for the App Store's required Restore button.<br/>
        /// What comes back is owned again, and what the store no longer holds stops being. <see cref="IapCode.Restored"/> is the success, and <see cref="Owns"/> is up to date by then.<br/>
        /// Waits for Boot first. Canceling ends only this wait.
        /// </summary>
        public static async UniTask<Result<IapCode>> RestoreAsync(CancellationToken token = default) {
            const string operation = nameof(RestoreAsync);
            token.ThrowIfCancellationRequested();
            if (!IsSupported) return Unsupported(operation);
            if (!await WaitForReadyAsync(token)) return NotReady(operation);
            if (store == null) return Failure(IapCode.Failed, operation, "No IAP products are configured. Add them in Project Settings > RiseOn > IAP.");

            // Unity IAP routes no restore to a custom store. The fake store's purchases come back confirmed, as Google Play's do.
            if (fakeStore == null) {
                var restored = await AskStoreAsync().AttachExternalCancellation(token);
                if (!restored.IsSuccess) return restored;
            }

            // Unity IAP reports the restore before the purchases arrive.
            if (await FetchOwnershipAsync().AttachExternalCancellation(token)) return Result<IapCode>.Success(IapCode.Restored);
            return Failure(IapCode.Failed, operation, "The store did not return the account's purchases after the restore. Let the player try again.");

            static async UniTask<Result<IapCode>> AskStoreAsync() {
                var source = new UniTaskCompletionSource<Result<IapCode>>();
                using var leave = PlannedLeave.Begin(); // iOS can ask for the Apple account password.
                store.RestoreTransactions((done, error) => {
                    if (done) {
                        source.TrySetResult(Result<IapCode>.Success(IapCode.Restored));
                        return;
                    }
                    Debug.LogWarning($"{nameof(IapSdk)}: restore failed; the store did not complete restoration.");
                    var message = "The store did not complete the restore. Let the player try again." + (string.IsNullOrEmpty(error) ? "" : " Store: " + error);
                    source.TrySetResult(Failure(IapCode.Failed, nameof(RestoreAsync), message));
                });
                return await source.Task;
            }
        }

        /// <summary>Asks for the account's purchases; false when the store fails to answer. The ownership is up to date once this returns true.</summary>
        internal static UniTask<bool> FetchOwnershipAsync() {
            var answer = purchasesAnswer ??= new UniTaskCompletionSource<bool>();
            store.FetchPurchases();
            return answer.Task;
        }

        private static void AnswerOwnership(bool succeeded) {
            var answer = purchasesAnswer;
            purchasesAnswer = null;
            answer?.TrySetResult(succeeded);
        }

        private static async UniTask<bool> WaitForReadyAsync(CancellationToken token) {
            if (ready) return true;
            if (!initialized) {
                // Boot throws when it is not part of the running startup; that is NotReady like any boot that did not succeed.
                try { await Boot.WhenReady(token); } catch (InvalidOperationException) { }
            }
            if (initialized && !ready) {
                // A failed connection is Boot's to report; the caller only learns that IAP is not ready.
                try { await readySource.Task.AttachExternalCancellation(token); }
                catch (Exception error) when (error is not OperationCanceledException) { }
            }
            return ready;
        }

        private static Result<IapCode> Failure(IapCode code, string operation, string message, string vendorCode = null, Exception exception = null) {
            return Result<IapCode>.Failure(code, new ResultError(operation, message, vendorCode == null ? null : "UnityIAP", vendorCode, exception));
        }

        private static Result<IapCode> NotReady(string operation) {
            return Failure(IapCode.NotReady, operation, "IAP is not ready. Add IapSdk.Boot to the boot profile and check its result.");
        }

        private static Result<IapCode> Unsupported(string operation) {
            return Failure(IapCode.Unsupported, operation, $"IAP runs on Android and iOS only, not on {Application.platform}. Hide the store there.");
        }

        internal static async Task<bool> InitializeAsync(CancellationToken token) {
            token.ThrowIfCancellationRequested();
            if (!IsSupported) {
                Debug.LogError($"IAP: {Application.platform} is unsupported; the store SDK does not start.");
                return false;
            }
            if (initialized) return store != null;
            if (store != null) Listen(store, false);
            connectionFailure = null;
            if (readySource.Task.Status is not UniTaskStatus.Pending) readySource = new();
            // The Editor runs a copy, so that the granters' state neither dirties the asset nor outlives Play mode.
            var asset = IapSettings.Current;
            settings = Application.isEditor ? UnityEngine.Object.Instantiate(asset) : asset;

            // A paying player must not lose what they own because the store is slow, offline or failing.
            if (!ownershipAnswered) {
                ownedByStore.UnionWith(OwnedRecord.Read());
                owned.UnionWith(ownedByStore);
            }

            if (Settings.Products.Count == 0) {
                initialized = true;
                MarkReady();
                return false;
            }

            foreach (var entry in Settings.Products.Where(entry => entry.Type is IapProductType.Consumable && entry.Granter == null)) {
                Debug.LogError($"{nameof(IapSdk)}: {entry.Id} has no Granter in Project Settings > RiseOn > IAP, so its purchases wait unconfirmed");
            }

            if (Settings.FakeStore && !Application.isEditor) Debug.LogWarning($"{nameof(IapSdk)}: FAKE STORE, purchases charge nothing. Turn Fake Store off in Project Settings > RiseOn > IAP before shipping");

            // Google Play's signature check; StoreKit 2 verifies App Store transactions on the device itself.
            if (Application.platform is RuntimePlatform.Android && !Settings.FakeStore) validator = new CrossPlatformValidator(Convert.FromBase64String(Settings.GooglePlayKey), Application.identifier);

            // Only the Editor or an explicit mobile test build uses the fake store.
            if (Application.isEditor || Settings.FakeStore) {
                fakeStore = new IapFakeStore(Settings, id => store.GetProducts().FirstOrDefault(product => product.definition.storeSpecificId == id));
                UnityIAPServices.AddNewCustomStore(fakeStore);
            }

            store = UnityIAPServices.StoreController(fakeStore != null ? IapFakeStore.Name : null);

            // Retryable connection failures need a reconnection policy to use the SDK's backoff.
            store.SetStoreReconnectionRetryPolicyOnDisconnection(new ExponentialBackOffRetryPolicy());

            var attemptStore = store;
            var attemptSource = readySource;
            Listen(attemptStore, true);
            try {
                // Connect has no cancellation API; keep this attempt until the SDK answers.
                await attemptStore.Connect();
                // A completed Connect from an earlier play session must not alter this session.
                if (!ReferenceEquals(attemptSource, readySource)) throw new OperationCanceledException("The IAP session ended during Connect.");
                // Unity also completes Connect after a terminal failure callback.
                if (!initialized || attemptStore.GetConnectionState() is not ConnectionState.Connected)
                    throw new InvalidOperationException(connectionFailure?.Message ?? "The store completed Connect without a connected callback/state.");
                return true;
            } catch (Exception error) {
                if (!ReferenceEquals(attemptSource, readySource)) throw new OperationCanceledException("The IAP session ended during Connect.", error);
                initialized = false;
                Listen(attemptStore, false);
                attemptSource.TrySetException(error);
                // Boot reports this failure and calls that wait for readiness see it; reading it here keeps the finalizer from logging it a second time as unobserved.
                try { attemptSource.Task.GetAwaiter().GetResult(); } catch (Exception) { }
                throw;
            }
        }

        private static void EnsureInitialized() {
            if (!IsSupported) throw new PlatformNotSupportedException($"IAP does not run on {Application.platform}.");
            if (!initialized) throw new InvalidOperationException("Run IapSdk.Boot before calling IapSdk.");
        }

        // Static state outlives a play session when the Editor skips the domain reload.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics() {
            if (store != null) Listen(store, false);
            var endedPurchase = running;
            running = null;

            handling.Clear();
            confirmed.Clear();
            deferredTransactions.Clear();
            waiting.Clear();
            ownedByStore.Clear();
            boughtHere.Clear();
            owned.Clear();
            ownershipAnswered = false;
            GrantRecord.Reset();
            var endedReady = readySource;
            var endedAnswer = purchasesAnswer;
            purchasesAnswer         = null;
            connectionFailure       = null;
            initialized             = false;
            settings                = null;
            store                   = null;
            fakeStore               = null;
            validator               = null;
            purchasesRequested      = false;
            purchasesRequestedEarly = false;
            productsDone            = false;
            purchasesRetries        = 0;
            ready                   = false;
            readySource             = new UniTaskCompletionSource();
            Changed                 = null;
            Purchased               = null;
            Deferred                = null;
            Granted                 = null;
            OwnershipChanged        = null;
            // Settle callers of the ended session after all of its state has been detached.
            endedReady.TrySetCanceled();
            endedAnswer?.TrySetCanceled();
            endedPurchase?.Source.TrySetCanceled();
        }

        private static void Listen(StoreController target, bool on) {
            if (on) {
                target.OnStoreConnected       += OnStoreConnected;
                target.OnStoreDisconnected    += OnStoreDisconnected;
                target.OnProductsFetched      += OnProductsFetched;
                target.OnProductsFetchFailed  += OnProductsFetchFailed;
                target.OnPurchasesFetched     += OnPurchasesFetched;
                target.OnPurchasesFetchFailed += OnPurchasesFetchFailed;
                target.OnPurchasePending      += OnPurchasePending;
                target.OnPurchaseConfirmed    += OnPurchaseConfirmed;
                target.OnPurchaseFailed       += OnPurchaseFailed;
                target.OnPurchaseDeferred     += OnPurchaseDeferred;
                if (target.AppleStoreExtendedPurchaseService != null) target.AppleStoreExtendedPurchaseService.OnEntitlementRevoked += OnEntitlementRevoked;
                if (fakeStore != null) IapFakeAccount.Lost += OnFakeProductLost;
            } else {
                target.OnStoreConnected       -= OnStoreConnected;
                target.OnStoreDisconnected    -= OnStoreDisconnected;
                target.OnProductsFetched      -= OnProductsFetched;
                target.OnProductsFetchFailed  -= OnProductsFetchFailed;
                target.OnPurchasesFetched     -= OnPurchasesFetched;
                target.OnPurchasesFetchFailed -= OnPurchasesFetchFailed;
                target.OnPurchasePending      -= OnPurchasePending;
                target.OnPurchaseConfirmed    -= OnPurchaseConfirmed;
                target.OnPurchaseFailed       -= OnPurchaseFailed;
                target.OnPurchaseDeferred     -= OnPurchaseDeferred;
                if (target.AppleStoreExtendedPurchaseService != null) target.AppleStoreExtendedPurchaseService.OnEntitlementRevoked -= OnEntitlementRevoked;
                if (fakeStore != null) IapFakeAccount.Lost -= OnFakeProductLost;
            }
        }

        private static void OnStoreConnected() {
            // A synchronous fetch may notify readers before Connect's task completes.
            initialized = true;
            connectionFailure = null;
            store.FetchProducts(Settings.Products.Select(entry => new ProductDefinition(entry.Id, Settings.StoreId(entry.Id), ToUnity(entry.Type))).ToList(), new ProductsRetry());

            static ProductType ToUnity(IapProductType type) {
                return type switch {
                IapProductType.Consumable    => ProductType.Consumable
              , IapProductType.NonConsumable => ProductType.NonConsumable
              , IapProductType.Subscription  => ProductType.Subscription
              , _                            => throw new ArgumentOutOfRangeException(nameof(type), type, null)
                };
            }
        }

        private static void OnStoreDisconnected(StoreConnectionFailureDescription failure) {
            connectionFailure = failure;
            Debug.LogWarning($"{nameof(IapSdk)}: store disconnected; the SDK reconnection policy handles retryable failures.");
        }

        private static void OnProductsFetched(List<Product> products) {
            productsDone = true;
            RaiseChanged();
            RequestPurchases();
        }

        private static void OnProductsFetchFailed(ProductFetchFailed failure) {
            var missing = string.Join(", ", failure.FailedFetchProducts.Select(definition => definition.storeSpecificId));
            Debug.LogError($"{nameof(IapSdk)}: the store did not return {missing} ({failure.FailureReason}); check the ids in App Store Connect or the Play Console");
            productsDone = true;
            RaiseChanged();
            RequestPurchases();
        }

        // After the products, so that the purchases come back with their products known.
        private static void RequestPurchases() {
            if (purchasesRequested) return;

            purchasesRequested = true;
            store.FetchPurchases();
        }

        private static void OnPurchasesFetched(Orders orders) {
            ownedByStore.Clear();
            foreach (var order in orders.ConfirmedOrders) {
                var (_, id, type, _) = Describe(order);
                if (type is not IapProductType.Consumable && Verified(order)) ownedByStore.Add(id);
            }

            // A record outlives its use once the store holds the transaction confirmed: the store never hands a confirmed consumable again.
            var open = orders.PendingOrders.Cast<Order>().Concat(orders.DeferredOrders).Select(order => order.Info.TransactionID).Concat(handling);
            GrantRecord.KeepOnly(open);

            foreach (var order in orders.PendingOrders.Where(order => waiting.Contains(order.Info.TransactionID) && !ProductUnknown(order)).ToList()) {
                waiting.Remove(order.Info.TransactionID);
                OnPurchasePending(order);
            }

            // With the products in, a purchase still without its product is of one the store did not return: it waits unconfirmed until it does.
            // Before them, as the early fetch is, every purchase is without one and goes on once they come.
            foreach (var order in orders.PendingOrders.Where(order => productsDone && ProductUnknown(order))) {
                Debug.LogError($"{nameof(IapSdk)}: the store did not return product {Describe(order).id}; its purchase remains unconfirmed. Keep the product in the Products section and in the store");
            }

            purchasesRetries = 0;

            UpdateOwned(!ownershipAnswered);
            ownershipAnswered = true;
            MarkReady();
            RaiseChanged();
            AnswerOwnership(true);
        }

        private static void OnPurchasesFetchFailed(PurchasesFetchFailureDescription failure) {
            Debug.LogWarning($"{nameof(IapSdk)}: the store did not return the account's purchases; a fetch retry will follow when products are available.");
            // Asked again with the next try at the products, with their next fetch on a reconnection, and, the products in, on their own.
            purchasesRequested      = false;
            purchasesRequestedEarly = false;
            MarkReady();
            RaiseChanged();
            AnswerOwnership(false);
            if (productsDone) RetryPurchasesAsync(store).Forget();

            // Five seconds, doubling to a minute, until a fetch comes back; a new store from a reset drops the chain.
            static async UniTaskVoid RetryPurchasesAsync(StoreController from) {
                var seconds = Math.Min(60, 5 << Math.Min(purchasesRetries++, 4));
                await UniTask.Delay(TimeSpan.FromSeconds(seconds), DelayType.Realtime);
                if (store != from || purchasesRequested) return;

                RequestPurchases();
            }
        }

        private static void OnPurchasePending(PendingOrder order) {
            var transaction = order.Info.TransactionID;
            if (handling.Contains(transaction) || confirmed.Contains(transaction)) return;

            if (ProductUnknown(order)) {
                waiting.Add(transaction);
                return;
            }

            if (!Verified(order)) {
                if (Answers(order)) Finish(Failure(IapCode.Failed, nameof(PurchaseAsync), "The receipt did not pass validation, so nothing was given. Check the Google Play key in Project Settings > RiseOn > IAP."));
                return;
            }

            if (Describe(order).type is IapProductType.Consumable) {
                GrantAsync(order).Forget();
            } else {
                Confirm(order);
            }

            // The same order for every game: a transaction the record holds was given already, the content is saved before the record,
            // and the record before the confirmation. The game's ledger, saved with the content by its granter, closes the crash window
            // between those two saves; the pack's record still guards confirmation and redelivery after a completed grant.
            static async UniTaskVoid GrantAsync(PendingOrder pending) {
                var session = readySource;
                var ownerStore = store;
                var transaction = pending.Info.TransactionID;
                var requested   = Answers(pending);
                if (requested) running.Granting = true;
                var (product, id, type, quantity) = Describe(pending);
                var order       = new IapOrder(pending, product, id, type, quantity, requested);

                handling.Add(transaction);
                try {
                    if (!GrantRecord.Holds(transaction)) {
                        var granter = Granter(id) ?? throw new InvalidOperationException($"{nameof(IapSdk)}: nothing gives {id}: it has no Granter in Project Settings > RiseOn > IAP, or the catalog no longer has it");
                        await granter.GrantAsync(order);
                        // A completed grant from an ended session must not mutate or confirm through the next one.
                        if (!ReferenceEquals(session, readySource)) return;
                        GrantRecord.Add(transaction);
                        Raise(Granted, handler => handler(order));
                    }
                } catch (Exception exception) {
                    if (!ReferenceEquals(session, readySource)) return;
                    Debug.LogException(exception);
                    Debug.LogError($"{nameof(IapSdk)}: the grant of {order} threw, so it stays unconfirmed and comes back at the next launch");
                    handling.Remove(transaction);
                    if (requested && Answers(pending)) Finish(Failure(IapCode.Failed, nameof(PurchaseAsync), "The granter threw, so the purchase stays unconfirmed and comes back at the next launch. Fix the exception it logged.", exception: exception));
                    return;
                }

                // Granted listeners can themselves end a session.
                if (!ReferenceEquals(session, readySource)) return;
                ownerStore.ConfirmPurchase(pending);
                if (!ReferenceEquals(session, readySource)) return;
                if (requested && Answers(pending)) Finish(Result<IapCode>.Success(IapCode.Purchased));

                static IIapGranter Granter(string id) {
                    foreach (var entry in Settings.Products) {
                        if (entry.Id == id) return entry.Granter;
                    }

                    return null;
                }
            }

            // A non-consumable or subscription: the store keeps it, so there is nothing to give, only to confirm.
            static void Confirm(PendingOrder pending) {
                var session = readySource;
                var requested = Answers(pending);
                var id = Describe(pending).id;
                handling.Add(pending.Info.TransactionID);
                store.ConfirmPurchase(pending);
                // Confirmation and ownership callbacks can synchronously end this session.
                if (!ReferenceEquals(session, readySource)) return;
                boughtHere.Add(id);
                UpdateOwned();
                if (!ReferenceEquals(session, readySource)) return;
                RaiseChanged();
                if (!ReferenceEquals(session, readySource)) return;
                if (requested) Finish(Result<IapCode>.Success(IapCode.Purchased));
            }
        }

        private static void OnPurchaseConfirmed(Order order) {
            var session = readySource;
            var mine = handling.Remove(order.Info.TransactionID);
            switch (order) {
                case ConfirmedOrder when mine:
                    confirmed.Add(order.Info.TransactionID);
                    var (_, id, type, quantity) = Describe(order);
                    var metadata = order.CartOrdered.Items().FirstOrDefault()?.Product?.metadata;
                    var purchase = new IapPurchase(id, quantity, (metadata?.localizedPrice ?? 0) * quantity, metadata?.isoCurrencyCode ?? "", order.Info.Google?.OrderId ?? order.Info.TransactionID, order.Info.TransactionID);
                    Raise(Purchased, handler => handler(purchase));
                    if (!ReferenceEquals(session, readySource)) return;
                    if (type is IapProductType.Consumable) GrantRecord.Remove(order.Info.TransactionID);
                    break;

                // Acknowledged before, by a backend or another device: the store will not hand it again either.
                case FailedOrder { FailureReason: PurchaseFailureReason.DuplicateTransaction }:
                    // Already acknowledged elsewhere: keep the same terminal session guard as a successful confirmation.
                    confirmed.Add(order.Info.TransactionID);
                    GrantRecord.Remove(order.Info.TransactionID);
                    break;

                case FailedOrder failed:
                    Debug.LogWarning($"{nameof(IapSdk)}: the store did not confirm {Describe(order).id} ({failed.FailureReason}); it comes back at the next launch");
                    break;
            }
        }

        private static void OnPurchaseFailed(FailedOrder order) {
            if (order.FailureReason is not PurchaseFailureReason.UserCancelled) Debug.LogWarning($"{nameof(IapSdk)}: purchase of {Describe(order).id} failed ({order.FailureReason})");
            if (!Answers(order)) return;
            if (order.FailureReason is PurchaseFailureReason.DuplicateTransaction) {
                AnswerAlreadyOwnedAsync(running, order).Forget();
                return;
            }

            var canceled = order.FailureReason is PurchaseFailureReason.UserCancelled;
            var message = canceled ? "The player closed the payment sheet. No action is needed." : "The store did not complete the purchase. Let the player try again.";
            if (!string.IsNullOrEmpty(order.Details)) message += " Store: " + order.Details;
            Finish(Failure(canceled ? IapCode.Canceled : IapCode.Failed, nameof(PurchaseAsync), message, order.FailureReason.ToString()));

            // The account already has the product, for example bought on another device: its purchases are read again, as every retry would fail the same way.
            static async UniTaskVoid AnswerAlreadyOwnedAsync(Running current, FailedOrder failed) {
                await FetchOwnershipAsync();
                // An earlier unfinished purchase came back with them: its grant ends this one.
                if (running != current || current.Granting) return;

                var (_, id, type, _) = Describe(failed);
                if (owned.Contains(id)) {
                    Finish(Result<IapCode>.Success(IapCode.Restored));
                    return;
                }

                var reason = type is IapProductType.Consumable
                    ? "An earlier purchase of this product is not finished. Its content is given when the store hands it over again, at the latest at the next launch; let the player buy again after that."
                    : "The store says the account owns this product but did not return its purchase. Let the player try again or restore.";
                if (!string.IsNullOrEmpty(failed.Details)) reason += " Store: " + failed.Details;
                Finish(Failure(IapCode.Failed, nameof(PurchaseAsync), reason, failed.FailureReason.ToString()));
            }
        }

        private static void OnPurchaseDeferred(DeferredOrder order) {
            if (!Answers(order)) return;
            var (product, id, type, quantity) = Describe(order);
            var deferred = new IapOrder(order, product, id, type, quantity, true);
            if (!string.IsNullOrEmpty(deferred.TransactionId)) deferredTransactions.Add(deferred.TransactionId);
            // Detach this request before notifying listeners. A listener can start another purchase.
            var done = running;
            running = null;
            Raise(Deferred, handler => handler(deferred));
            done.Source.TrySetResult(Failure(IapCode.Deferred, nameof(PurchaseAsync), "The purchase waits for approval. Give nothing now; the content is granted when the store approves, maybe in a later session."));
        }

        private static void OnFakeProductLost(string storeId) {
            if (IapFakeStoreSheet.Look.Current.Apple) OnEntitlementRevoked(storeId);
        }

        private static void OnEntitlementRevoked(string storeId) {
            var id = CatalogId(storeId);
            ownedByStore.Remove(id);
            boughtHere.Remove(id);
            UpdateOwned();
            RaiseChanged();
        }

        // What the store holds and what this session bought; each product whose ownership changes is told, and all of them with the first answer.
        private static void UpdateOwned(bool first = false) {
            var now     = new HashSet<string>(ownedByStore.Concat(boughtHere));
            var changed = owned.Concat(now).Where(id => first || owned.Contains(id) != now.Contains(id)).Distinct().ToList();
            owned.Clear();
            owned.UnionWith(now);
            OwnedRecord.Write(owned);

            foreach (var id in changed) {
                foreach (var entry in Settings.Products) {
                    if (entry.Id == id) Raise(OwnershipChanged, handler => handler((IapProductId) entry.Number, now.Contains(id)));
                }
            }
        }

        private static bool Verified(Order order) {
            if (validator == null) return true;

            try {
                var receipts = validator.Validate(order.Info.Receipt);
                var items = order.CartOrdered.Items().ToList();
                if (receipts.Length != 1 || receipts[0] is not GooglePlayReceipt receipt || items.Count != 1) throw new IAPSecurityException("Signed Google receipt does not match the order");
                var item = items[0];
                if (string.IsNullOrEmpty(receipt.productID) || receipt.productID != item.Product?.definition?.storeSpecificId
                    || string.IsNullOrEmpty(receipt.purchaseToken) || receipt.purchaseToken != order.Info.TransactionID
                    || receipt.purchaseState is not GooglePurchaseState.Purchased || receipt.packageName != Application.identifier) throw new IAPSecurityException("Signed Google receipt does not match the order");

                // Read quantity and state from the exact JSON whose signature Validate checked, never the outer wrapper.
                var wrapper = MiniJson.JsonDecode(order.Info.Receipt) as Dictionary<string, object>;
                if (wrapper == null || !wrapper.TryGetValue("Payload", out var payload) || payload is not string payloadText) throw new IAPSecurityException("Signed Google receipt does not match the order");
                var details = MiniJson.JsonDecode(payloadText) as Dictionary<string, object>;
                if (details == null || !details.TryGetValue("json", out var json) || json is not string signedJson) throw new IAPSecurityException("Signed Google receipt does not match the order");
                var data = MiniJson.JsonDecode(signedJson) as Dictionary<string, object>;
                if (data == null || !data.TryGetValue("purchaseState", out var state) || state is not long signedState || signedState != 0) throw new IAPSecurityException("Signed Google receipt does not match the order");
                // Google uses one when quantity is absent; a present value must be a positive integer matching the cart.
                var quantity = data.TryGetValue("quantity", out var value) ? value is long count ? count : 0 : 1;
                if (quantity <= 0 || quantity > int.MaxValue || quantity != item.Quantity) throw new IAPSecurityException("Signed Google receipt does not match the order");
                return true;
            } catch (IAPSecurityException) {
                Debug.LogError($"{nameof(IapSdk)}: {Describe(order).id} failed Google Play receipt validation (signature, product, token, state or quantity) and is not taken");
                return false;
            }
        }

        private static void RaiseChanged() {
            Raise(Changed, handler => handler());
        }

        // Each handler alone, so that one failing in the game neither stops the others nor the pack's own bookkeeping.
        private static void Raise<T>(T handlers, Action<T> call) where T : Delegate {
            if (handlers == null) return;

            foreach (var handler in handlers.GetInvocationList()) {
                try {
                    call((T) handler);
                } catch (Exception exception) {
                    Debug.LogException(exception);
                }
            }
        }

        private static bool Answers(Order order) {
            return running != null && StoreId(order) == running.StoreId
                   && (string.IsNullOrEmpty(order.Info?.TransactionID) || !deferredTransactions.Contains(order.Info.TransactionID));

            static string StoreId(Order order) {
                return order.CartOrdered.Items().FirstOrDefault()?.Product?.definition?.storeSpecificId ?? "";
            }
        }

        private static void Finish(Result<IapCode> result) {
            var done = running;
            running = null;
            done?.Source.TrySetResult(result);
        }

        private static void MarkReady() {
            ready = true;
            readySource.TrySetResult();
        }

        private static bool ProductUnknown(Order order) {
            return order.CartOrdered.Items().FirstOrDefault()?.Product?.definition?.type is null or ProductType.Unknown;
        }

        private static (IapProductId product, string id, IapProductType type, int quantity) Describe(Order order) {
            var item = order.CartOrdered.Items().FirstOrDefault();
            var id   = CatalogId(item?.Product?.definition?.storeSpecificId ?? "");
            foreach (var entry in Settings.Products) {
                if (entry.Id == id) return ((IapProductId)entry.Number, id, entry.Type, item?.Quantity ?? 1);
            }

            return (0, id, FromUnity(item?.Product?.type ?? ProductType.Unknown), item?.Quantity ?? 1);

            static IapProductType FromUnity(ProductType type) {
                return type switch {
                ProductType.NonConsumable => IapProductType.NonConsumable
              , ProductType.Subscription  => IapProductType.Subscription
              , _                         => IapProductType.Consumable
                };
            }
        }

        private static string CatalogId(string storeId) {
            foreach (var entry in Settings.Products) {
                if (Settings.StoreId(entry.Id) == storeId) return entry.Id;
            }

            return storeId;
        }

        // Only a cast number misses: every member comes from the catalog.
        private static IapSettings.Entry Entry(IapProductId product) {
            foreach (var entry in Settings.Products) {
                if (entry.Number == (int)product) return entry;
            }

            throw new ArgumentException($"{nameof(IapSdk)}: {product} is not in the catalog of Project Settings > RiseOn > IAP");
        }

        // The non-consumables and subscriptions the store last said the account has, kept in PlayerPrefs.
        private static class OwnedRecord {
            private const string Key = "RiseOn.Iap.Owned";

            public static IEnumerable<string> Read() {
                return PlayerPrefs.GetString(Key, "").Split('\n').Where(id => id.Length > 0);
            }

            public static void Write(IEnumerable<string> ids) {
                var value = string.Join("\n", ids.OrderBy(id => id, StringComparer.Ordinal));
                if (PlayerPrefs.GetString(Key, "") == value) return;
                PlayerPrefs.SetString(Key, value);
                PlayerPrefs.Save();
            }
        }

        // The consumable transactions given and not yet confirmed by the store, kept in PlayerPrefs, so that one the store hands again
        // after a crash or a failed confirmation is not given twice. Each goes once the store confirms it.
        private static class GrantRecord {
            private const string Key = "RiseOn.Iap.GrantedTransactions";

            private static HashSet<string> held;

            private static HashSet<string> Held => held ??= new HashSet<string>(PlayerPrefs.GetString(Key, "").Split('\n').Where(transaction => transaction.Length > 0));

            public static bool Holds(string transaction) {
                return Held.Contains(transaction);
            }

            public static void Add(string transaction) {
                if (Held.Add(transaction)) Save();
            }

            public static void Remove(string transaction) {
                if (Held.Remove(transaction)) Save();
            }

            public static void KeepOnly(IEnumerable<string> transactions) {
                var keep = new HashSet<string>(transactions);
                if (Held.RemoveWhere(transaction => !keep.Contains(transaction)) > 0) Save();
            }

            public static void Reset() {
                held = null;
            }

            private static void Save() {
                PlayerPrefs.SetString(Key, string.Join("\n", Held));
                PlayerPrefs.Save();
            }
        }

        // Unity IAP retries retryable product fetch failures without a failure callback while retrying.
        // The ownership does not wait for it: both stores answer the purchases from their copy on the device.
        private sealed class ProductsRetry : IRetryPolicy {
            private readonly ExponentialBackOffRetryPolicy backOff = new();

            public Task<bool> ShouldRetry(IRetryPolicyInformation info) {
                RequestPurchasesEarly();
                return backOff.ShouldRetry(info);

                // Before them, while their fetch fails, for the ownership; what needs the products waits for the fetch after them.
                static void RequestPurchasesEarly() {
                    if (purchasesRequested || purchasesRequestedEarly) return;

                    purchasesRequestedEarly = true;
                    store.FetchPurchases();
                }
            }
        }

        private sealed class Running {
            public readonly string StoreId;
            public readonly UniTaskCompletionSource<Result<IapCode>> Source = new();
            public bool Granting;

            public Running(string storeId) {
                StoreId = storeId;
            }
        }
    }
}