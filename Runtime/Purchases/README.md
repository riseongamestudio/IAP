[← README](../../README.md)

## Writing a granter

Every Consumable product in **Project Settings > RiseOn > IAP** has a **Granter**
field. Select a game class that implements `IIapGranter`; its serialized fields,
such as the number of gems in a bundle, appear next to the product. The pack
creates one instance per product. Non-Consumables and Subscriptions have no
granter because the store owns those entitlements; read them with `IapSdk.Owns`.

The class is `[Serializable]`, has a parameterless constructor, and lives in a
runtime assembly. `GrantAsync` is `protected internal`, so implement it explicitly:

```csharp
using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using RiseOn.Iap;
using Sirenix.OdinInspector;
using UnityEngine;

[Serializable]
public sealed class GemsGranter : IIapGranter {
    [SerializeField, MinValue(1)]
    private int gems = 100;

    async UniTask IIapGranter.GrantAsync(IapOrder order) {
        // Save is your game's save.
        await Save.LoadAsync();
        if (!Save.GrantedTransactions.Contains(order.TransactionId)) {
            Save.Gems += gems * order.Quantity;
            Save.GrantedTransactions.Add(order.TransactionId);
        }

        // Also for an id already held: an earlier write may have failed, leaving it in memory only.
        await Save.WriteAsync();
    }

    private static class Save {
        public static int Gems;
        public static readonly HashSet<string> GrantedTransactions = new();
        public static UniTask LoadAsync() => UniTask.CompletedTask;    // replace with your storage
        public static UniTask WriteAsync() => UniTask.CompletedTask;   // replace with your storage
    }
}
```

The game owns `GrantedTransactions` and must save the content and
`order.TransactionId` in **one save checkpoint**. On a later delivery, wait for
that save to load; if the ledger already contains the id, do not give the content
again. If it does not, update both the content and ledger. In both cases return only
after a save that holds them has reached storage: when an earlier save failed, the
id is in memory but not on disk, and returning early would confirm a purchase whose
content is lost at the next launch. `WriteAsync` must throw when the write fails.
The transaction id is stable for every delivery of one purchase: it is the Google
Play purchase token or the App Store transaction id.

This game-side ledger closes the crash window between saving content and the
pack's confirmation record. The pack still owns `GrantRecord`: after the granter
returns, the pack records the id and confirms the purchase; until confirmation,
it can redeliver the same order. The game must not clear its ledger when resetting
unrelated progress.

`GrantAsync` must wait for every save or other state it reads. Throw when the
content could not be saved; the pack leaves the purchase unconfirmed for the next
launch. After the combined save succeeds, do not throw because of a secondary
event handler: an exception there could cause the content to be granted again.

## Calling from the game

```csharp
using Cysharp.Threading.Tasks;
using RiseOn.Iap;

public sealed class Shop  {
    // "Gems" and "NoAds" are products of your IAP catalog.
    public static async UniTask BuyAsync() {
        var result = await IapSdk.PurchaseAsync(IapProductId.Gems);
        var price = IapSdk.Product(IapProductId.Gems).Price;
        var ownsNoAds = IapSdk.Owns(IapProductId.NoAds);
    }
}
```

`IapProductId` is generated from the catalog. `PurchaseAsync` returns
`Result<IapCode>`, whose codes are listed in the [README errors table](../../README.md#errors). The pack raises
`IapSdk.Granted` after a granter saves and `IapSdk.Purchased` after the store
confirms the transaction.

Subscribe to `IapSdk.Deferred` before calling `PurchaseAsync`. It reports the
matching request before that call returns `Deferred`; it does not grant content,
confirm payment or report revenue. The store may supply an empty TransactionId.
When present, save the actual `IapOrder.TransactionId` privately and match it
against `IapPurchase.TransactionId` on `Purchased`, including after an app
restart. Google reporting `OrderId` is a separate value and cannot replace this
transaction identity. Unsubscribe when the listener is disposed.

A later callback carrying a known earlier deferred transaction in the same
session cannot complete a newer request for the same product. Approval of the
older transaction still follows normal grant and confirmation handling. Missing
IDs and unknown transactions from a previous session cannot be reliably assigned
to a particular purchase invocation by this session guard. Keep transaction IDs
and tokens out of logs and analytics; order and purchase formatting omit them.

App Store integrations should expose a Restore button that calls
`IapSdk.RestoreAsync()`.
