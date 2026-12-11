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
using Cysharp.Threading.Tasks;
using RiseOn.Iap;
using Sirenix.OdinInspector;
using UnityEngine;

[Serializable]
public sealed class GemsGranter : IIapGranter {
    [SerializeField, MinValue(1)]
    private int gems = 100;

    async UniTask IIapGranter.GrantAsync(IapOrder order) {
        await Save.WaitUntilLoadedAsync();
        if (Save.GrantedTransactions.Contains(order.TransactionId)) return;

        Save.Gems += gems * order.Quantity;
        Save.GrantedTransactions.Add(order.TransactionId);
        await Save.WriteAsync();
    }
}
```

The game owns `GrantedTransactions` and must save the content and
`order.TransactionId` in **one save checkpoint**. On a later delivery, wait for
that save to load; if the ledger already contains the id, return without giving
the content. If it does not, update both the content and ledger, then return only
after the one save completes. The transaction id is stable for every delivery of
one purchase: it is the Google Play purchase token or the App Store transaction id.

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
var result = await IapSdk.PurchaseAsync(IapProductId.Gems);
var price = IapSdk.Product(IapProductId.Gems).Price;
var ownsNoAds = IapSdk.Owns(IapProductId.NoAds);
```

`IapProductId` is generated from the catalog. `PurchaseAsync` returns
`Purchased`, `Canceled`, `Deferred`, `Failed`, or `Unsupported`. The pack raises
`IapSdk.Granted` after a granter saves and `IapSdk.Purchased` after the store
confirms the transaction.

App Store integrations should expose a Restore button that calls
`IapSdk.RestoreAsync()`.
