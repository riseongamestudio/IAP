using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine.Purchasing;
using UnityEngine.Purchasing.Extension;

namespace RiseOn.Iap {
    /// <summary>
    /// The pack's fake store, through Unity IAP's custom store API: products as the catalog's Title, Description and Price, and each purchase ended on <see cref="IapFakeStoreSheet"/>.<br/>
    /// A slow test card or Ask to Buy holds the purchase, then approves or declines it a few seconds later, as a store's answer arrives outside the purchase.<br/>
    /// <see cref="IapFakeAccount"/> holds what the account owns.
    /// </summary>
    internal sealed class IapFakeStore : Store, IStoreWrapper {
        public const string Name     = "RiseOnFake";
        public const string Currency = "USD";

        private const string FakeReceipt = "RiseOnFakeReceipt";

        // How long a held purchase waits for its answer: Play's slow test cards take minutes, a test here only seconds.
        private const float HeldSeconds = 8;

        private readonly IapSettings settings;
        private readonly Func<string, Product> find;

        // Products with a held purchase not yet answered: buying one again fails, as on the stores, so the held answer never meets a new purchase of it.
        private readonly HashSet<string> held = new();
        private ConnectionState state;

        /// <param name="find">The product with a store id, once the store returned the products.</param>
        public IapFakeStore(IapSettings settings, Func<string, Product> find = null) {
            this.settings = settings;
            this.find     = find;
        }

        Store IStoreWrapper.instance => this;
        string IStoreWrapper.name => Name;
        public ConnectionState GetStoreConnectionState() => state;

        /// <summary>The price as the stores show it in the US, such as "$0.99".</summary>
        public static string PriceText(decimal price) => "$" + price.ToString("0.00", CultureInfo.InvariantCulture);

        public override void Connect() {
            state = ConnectionState.Connected;
            ConnectCallback?.OnStoreConnectionSucceeded();
        }

        public override void FetchProducts(IReadOnlyCollection<ProductDefinition> products) {
            ProductsCallback?.OnProductsFetched(products.Select(definition => new ProductDescription(definition.storeSpecificId, Metadata(this, definition))).ToList());

            static ProductMetadata Metadata(IapFakeStore context, ProductDefinition definition) {
                foreach (var entry in context.settings.Products) {
                    if (context.settings.StoreId(entry.Id) == definition.storeSpecificId) return new ProductMetadata(PriceText(entry.Price), entry.Title, entry.Description, Currency, entry.Price);
                }

                return new ProductMetadata(PriceText(0), definition.id, "", Currency, 0);
            }
        }

        public override void FetchPurchases() {
            var orders = new List<Order>();
            foreach (var id in IapFakeAccount.Owned) {
                if (find?.Invoke(id) is { } product) orders.Add(new ConfirmedOrder(new Cart(new CartItem(product)), new Info("fake-" + id)));
            }
            PurchaseFetchCallback?.OnAllPurchasesRetrieved(orders);
        }

        public override void Purchase(ICart cart) {
            var product = cart.Items().First().Product;
            if (held.Contains(product.definition.storeSpecificId)) {
                PurchaseCallback?.OnPurchaseFailed(new FailedOrder(cart, PurchaseFailureReason.ExistingPurchasePending, "A held purchase of this product is not answered yet on the fake store"));
                return;
            }

            if (IapFakeAccount.Owns(product.definition.storeSpecificId)) {
                PurchaseCallback?.OnPurchaseFailed(new FailedOrder(cart, PurchaseFailureReason.DuplicateTransaction, "Already owned on the fake store"));
                return;
            }

            IapFakeStoreSheet.Show(product.metadata, Type(product.definition), settings.fakeStoreSortingOrder, answer => {
                var info = new Info(Guid.NewGuid().ToString());
                switch (answer) {
                    case IapFakeStoreSheet.Answer.Buy:
                        PurchaseCallback?.OnPurchaseSucceeded(new PendingOrder(cart, info));
                        break;
                    case IapFakeStoreSheet.Answer.ApproveLater:
                    case IapFakeStoreSheet.Answer.DeclineLater:
                        held.Add(product.definition.storeSpecificId);
                        PurchaseCallback?.OnPurchaseDeferred(new DeferredOrder(cart, info));
                        AnswerHeldAsync(this, cart, info, answer is IapFakeStoreSheet.Answer.ApproveLater).Forget();
                        break;
                    case IapFakeStoreSheet.Answer.Decline:
                        PurchaseCallback?.OnPurchaseFailed(new FailedOrder(cart, PurchaseFailureReason.PaymentDeclined, "Declined on the fake store"));
                        break;
                    default:
                        PurchaseCallback?.OnPurchaseFailed(new FailedOrder(cart, PurchaseFailureReason.UserCancelled, "Canceled on the fake store"));
                        break;
                }
            });

            static async UniTaskVoid AnswerHeldAsync(IapFakeStore context, ICart cart, Info info, bool approved) {
                await UniTask.Delay(TimeSpan.FromSeconds(HeldSeconds), DelayType.Realtime);
                context.held.Remove(cart.Items().First().Product.definition.storeSpecificId);
                if (approved) {
                    context.PurchaseCallback?.OnPurchaseSucceeded(new PendingOrder(cart, info));
                } else {
                    context.PurchaseCallback?.OnPurchaseFailed(new FailedOrder(cart, PurchaseFailureReason.PaymentDeclined, "The held purchase was declined on the fake store"));
                }
            }

            static IapProductType Type(ProductDefinition definition) {
                return definition.type switch {
                    ProductType.NonConsumable => IapProductType.NonConsumable
                  , ProductType.Subscription  => IapProductType.Subscription
                  , _                         => IapProductType.Consumable
                };
            }
        }

        public override void FinishTransaction(PendingOrder order) {
            var transaction = order.Info.TransactionID;
            var definition  = order.CartOrdered.Items().First().Product.definition;
            if (definition.type is not ProductType.Consumable) IapFakeAccount.Set(definition.storeSpecificId, true);

            ConfirmCallback?.OnConfirmOrderSucceeded(transaction);
        }

        public override void CheckEntitlement(ProductDefinition product) {
            EntitlementCallback?.OnCheckEntitlement(product, IapFakeAccount.Owns(product.storeSpecificId) ? EntitlementStatus.FullyEntitled : EntitlementStatus.NotEntitled);
        }

        // Unity IAP's own order info is internal; a fake order has no store's details.
        private sealed class Info : IOrderInfo {
            public Info(string transaction) => TransactionID = transaction;

            public IAppleOrderInfo Apple => null;
            public IGoogleOrderInfo Google => null;
            public IPaymentProvidersOrderInfo PaymentProviders => null;
            public List<IPurchasedProductInfo> PurchasedProductInfo { get; set; } = new();
            public string Receipt => FakeReceipt;
            public string TransactionID { get; }
        }
    }
}