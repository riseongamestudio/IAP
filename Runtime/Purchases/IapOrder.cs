using UnityEngine.Purchasing;

namespace RiseOn.Iap {
    /// <summary>
    /// An order awaiting approval or a paid consumable ready for its granter.<br/>
    /// For a paid consumable the pack confirms it to the store once the grant returns, and keeps its <see cref="TransactionId"/> until the store confirms it. The game can use this stable id in its own save ledger to make a grant exactly once when a delivery is repeated after a crash.
    /// </summary>
    public sealed class IapOrder {
        /// <summary>The catalog id; the store's own id when the catalog no longer has the product.</summary>
        public string ProductId { get; }

        /// <summary>0, no member, when the catalog no longer has the product; <see cref="ProductId"/> names it.</summary>
        public IapProductId Product { get; }

        internal IapProductType Type { get; }
        public int Quantity { get; }

        /// <summary>May be empty while deferred. The same for every delivery of one purchase: Google Play's purchase token or the App Store's transaction id. The game should save it with the granted content, and not give the content again when its ledger already holds it.</summary>
        public string TransactionId { get; }

        /// <summary>The answer to the purchase the pack is running, rather than one the store returned on its own.</summary>
        public bool Requested { get; }

        internal IapOrder(Order order, IapProductId product, string productId, IapProductType type, int quantity, bool requested) {
            Product       = product;
            ProductId     = productId;
            Type          = type;
            Quantity      = quantity;
            TransactionId = order.Info?.TransactionID ?? "";
            Requested     = requested;
        }

        public override string ToString() {
            return $"{ProductId} x{Quantity}";
        }
    }

    /// <summary>The outcome of <see cref="IapSdk.PurchaseAsync"/> and <see cref="IapSdk.RestoreAsync"/>. Purchased and Restored are successes.</summary>
    public enum IapCode {
        /// <summary>A consumable was granted and saved, or ownership was recorded, and confirmation was sent; IapSdk.Purchased reports the store's successful callback.</summary>
        Purchased

        /// <summary>The account owns it: after a restore, or when the player buys a product they already have. Nothing is charged.</summary>
      , Restored

        /// <summary>Waiting for approval (Ask to Buy, a pending payment); the grant comes when the store approves, maybe in a later session.</summary>
      , Deferred
      , Canceled
      , NotReady
      , Unsupported
      , Busy

        /// <summary>The store did not return the product.</summary>
      , NotAvailable
      , Failed
    }

    /// <summary>A purchase the store confirmed in this session, once.</summary>
    public readonly struct IapPurchase {
        public readonly string ProductId;
        public readonly int Quantity;

        /// <summary>The price the player paid for the whole quantity, in <see cref="Currency"/>.</summary>
        public readonly decimal Value;

        /// <summary>ISO 4217.</summary>
        public readonly string Currency;

        /// <summary>The id the store shows the player and its reports: Google Play's order id (GPA.…), the App Store's transaction id.</summary>
        public readonly string OrderId;

        /// <summary>Matches IapOrder.TransactionId for attribution. Treat this as private and keep it out of logs.</summary>
        public readonly string TransactionId;

        internal IapPurchase(string productId, int quantity, decimal value, string currency, string orderId, string transactionId) {
            ProductId     = productId;
            Quantity      = quantity;
            Value         = value;
            Currency      = currency;
            OrderId       = orderId;
            TransactionId = transactionId ?? "";
        }

        public override string ToString() {
            return $"{ProductId} x{Quantity}: {Value} {Currency}";
        }
    }
}