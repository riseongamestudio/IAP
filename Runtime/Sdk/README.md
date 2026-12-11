[← README](../../README.md)

## Pack flow

1. Bootstrapper runs `IapSdk.Boot`. The step connects the store; product and
   account purchase fetches continue in the background. Retryable connection and
   product failures use Unity IAP's backoff policy.
2. `IapSdk.IsReady` and `WaitUntilReadyAsync()` become ready after the product and
   purchase answer is available. Use `Changed` to refresh product data and
   `OwnershipChanged` for non-consumables and subscriptions.
3. Google receipts are validated before a grant. A Consumable goes to its
   `IIapGranter`; the pack then records and confirms it. A Non-Consumable or
   Subscription is confirmed and reported as owned.
4. After store confirmation, `IapSdk.Purchased` reports the purchase and the pack
   removes its pending confirmation record for a Consumable.

The stable `IapOrder.TransactionId` is the store purchase token or transaction id.
Games should save it with consumable content in the same checkpoint; see the
[granter guide](../Purchases/README.md) for the exactly-once recipe.

## Errors

| Situation | Pack behavior |
|---|---|
| Store connection fails | Retry retryable errors; report terminal errors and expose Bootstrapper Retry. |
| Products are unavailable | Keep the product unavailable and retry according to Unity IAP. |
| A purchase is unverified | Log the failure, do not grant, and leave it unconfirmed. |
| A Consumable has no granter | Log the configuration error and leave the purchase pending. |
| A granter throws | Log the exception, do not record or confirm, and receive it again next launch. |
| Store confirmation fails | Keep the pack record so a later delivery does not grant twice. |

Desktop and WebGL builds are supported by the package but do not start a mobile
store; `PurchaseAsync` returns `Unsupported` there.
