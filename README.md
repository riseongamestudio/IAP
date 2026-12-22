# RiseOn IAP

In-app purchases through Unity IAP and `IapSdk` for Unity 6000.7.

## Contents

- [Requirements](#requirements)
- [Installation](#installation)
- [Overview](#overview)
- [Quick start](#quick-start)
- [Components](#components)
- [Change log](#change-log)
- [License](#license)

## Requirements

- Unity 6000.7.0f1.
- Odin Inspector 4.1.0.0 with the `ODIN_INSPECTOR_4_1` symbol.
- `com.riseon.core` 8.0.19.
- `com.riseon.bootstrap` 6.0.11.
- `com.unity.purchasing` 5.4.3.
- `com.cysharp.unitask` 2.5.11.

## Installation

Add the RiseOn and OpenUPM registries to `Packages/manifest.json`, then add this package.

<!-- riseon:self-install -->
```json
{
  "scopedRegistries": [
    { "name": "RiseOn", "url": "https://upm.riseongamestudio.com", "scopes": ["com.riseon"] },
    { "name": "OpenUPM", "url": "https://package.openupm.com", "scopes": ["com.cysharp"] }
  ],
  "dependencies": {
    "com.riseon.iap": "8.0.20"
  }
}
```
<!-- /riseon:self-install -->

Use https://github.com/riseongamestudio/IAP.git for a Git installation.
Use file:D:/path/to/IAP for a local package-folder installation.

## Headless Core actions

The package registers typed Core actions for project-owned IAP authoring. They never contact a store, call `IapSdk`, purchase anything or open a modal:

- `iap.settings.create` creates `Assets/RiseOn/IAP/Resources/RiseOnIapSettings.asset` when absent and refuses occupied paths.
- `iap.catalog.preview` validates the authored catalog and returns the generated catalog/checkpoint diff without writing.
- `iap.catalog.apply` rechecks revision, authoring state and outputs before invoking the official catalog writer. Current outputs return `noOp`; product renames/removals fail closed and require the Project Settings refactor workflow.

## Overview

`IapSdk.Boot` connects the store and loads the catalog. Desktop and WebGL return `Unsupported` without native store calls. Consumables are delivered by their granter before confirmation. `IapPurchase.TransactionId` is the private correlation value for deferred purchases.

## Quick start

```csharp
var result = await IapSdk.PurchaseAsync(IapProductId.Gems);
if (!result.IsSuccess && result.Code is not IapCode.Canceled)
    Debug.LogWarning(result);
```

Buying and restoring wait for Boot and the store's first answer by themselves. Read `IapSdk.Product` and `IapSdk.Owns` only after `await IapSdk.Boot.WhenReady()`; `IapSdk.IsReady` says the store has answered. Use `IapSdk.RestoreAsync()` from the App Store restore action.

## Errors

| Code | Meaning | What to do |
|---|---|---|
| Purchased, Restored | Success | Nothing; the granter and `OwnershipChanged` already ran |
| Deferred | The purchase waits for approval | Give nothing now; the grant comes when the store approves |
| Canceled | The player closed the payment sheet | Nothing |
| NotReady | IAP did not start | Add `IapSdk.Boot` to the boot profile and check its result |
| Unsupported | Not Android or iOS | Hide the store |
| Busy | A purchase is running | Disable the buy button while `IsPurchasing` |
| NotAvailable | The store did not return the product | Check its id and status in the store console |
| Failed | The store, the receipt check or the granter failed | Read `result.Error`; let the player try again |

## Components

- Catalog settings and generated product IDs.
- Purchase granters for exactly-once consumable delivery.
- `IapSdk` startup, readiness, receipt, ownership, and deferred-purchase APIs.
- Fake Store for Editor tests without real charges.

## Change log

See [CHANGELOG.md](CHANGELOG.md).

## License

MIT. See [LICENSE.md](LICENSE.md).