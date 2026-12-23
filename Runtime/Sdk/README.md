[← README](../../README.md)

## Pack flow

1. Bootstrap runs `IapSdk.Boot`. The step connects the store; product and
   account purchase fetches continue in the background. Retryable connection and
   product failures use Unity IAP's backoff policy.
2. `IapSdk.IsReady` becomes true after the product and
   purchase answer is available; purchases and restores wait for it. Use `Changed` to refresh product data and
   `OwnershipChanged` for non-consumables and subscriptions.
3. Google receipts are validated before a grant. A Consumable goes to its
   `IIapGranter`; the pack then records and confirms it. A Non-Consumable or
   Subscription is confirmed and reported as owned.
4. After store confirmation, `IapSdk.Purchased` reports the purchase and the pack
   removes its pending confirmation record for a Consumable.

The stable `IapOrder.TransactionId` is the store purchase token or transaction id.
Games should save it with consumable content in the same checkpoint; see the
[granter guide](../Purchases/README.md) for the exactly-once recipe.

`IapProduct.Description` exposes localized store metadata, or an empty string
when description metadata is absent. Product availability does not erase loaded
metadata. `IapSdk.Deferred` precedes the matching `PurchaseAsync` result and is
for private attribution only. A subsequent `Purchased` event carries the actual
`IapPurchase.TransactionId`; Google reporting `OrderId` remains distinct.
The [purchase event contract](../Purchases/README.md#calling-from-the-game)
describes attribution limits and the same-session deferred callback guard.

A `DuplicateTransaction` confirmation marks that transaction terminal for the
current session and removes its pending confirmation record without emitting a
local purchase/revenue event. Repeated pending delivery in that session neither
grants nor confirms again. Terminal session sets clear on restart; the game
ledger remains responsible for durable exactly-once content delivery.

## Errors

| Situation | Pack behavior |
|---|---|
| Store connection fails | Retry retryable errors; report terminal errors. **On failure** in the step decides what follows; the default is to continue. |
| Products are unavailable | Keep the product unavailable and retry according to Unity IAP. |
| A purchase is unverified | Log the failure, do not grant, and leave it unconfirmed. |
| A Consumable has no granter | Log the configuration error and leave the purchase pending. |
| A granter throws | Log the exception, do not record or confirm, and receive it again next launch. |
| Store confirmation fails | Keep the pack record so a later delivery does not grant twice. |

Desktop and WebGL builds are supported by the package but do not start a mobile
store; `PurchaseAsync` returns `Unsupported` there.
