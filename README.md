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

| Dependency | Installation | Purpose |
|---|---|---|
| Unity 6000.7.0f1 or newer | Unity Hub | Editor and builds |
| [Odin Inspector](https://odininspector.com) 4.1 | By hand from the Asset Store, before this package | Editor controls; every RiseOn package requires it |
| `com.unity.purchasing` | Automatic, Unity registry | Unity IAP |
| `com.riseon.core` | Automatic, RiseOn registry | Editor controls |
| `com.cysharp.unitask` | Automatic, OpenUPM registry | Async API |
| `com.unity.modules.uielements` | Automatic, built into Unity | Fake store dialog |
| `com.riseon.bootstrap` | Automatic, RiseOn registry | Boot steps and startup order |

The `ODIN_INSPECTOR_4_1` scripting symbol must be defined.

## Installation

Install Odin Inspector first. Then add this to `Packages/manifest.json`. Keep the registries and packages the project already has.

<!-- riseon:self-install -->
```json
{
  "scopedRegistries": [
    { "name": "RiseOn", "url": "https://upm.riseongamestudio.com", "scopes": ["com.riseon"] },
    { "name": "OpenUPM", "url": "https://package.openupm.com", "scopes": ["com.cysharp", "com.annulusgames"] }
  ],
  "dependencies": {
    "com.riseon.iap": "10.1.4"
  }
}
```
<!-- /riseon:self-install -->

Git: in Package Manager, choose **Add package from git URL** and enter `https://github.com/riseongamestudio/IAP.git`. Keep the registries above: the dependencies come from them.

Local: set the dependency to a `file:` path, `"com.riseon.iap": "file:D:/path/to/IAP"`. Keep the registries above: the dependencies come from them.

## Headless Core actions

The package registers typed Core actions for project-owned IAP authoring. They never contact a store, call `IapSdk`, purchase anything or open a modal:

- `iap.settings.create` creates `Assets/RiseOn/IAP/Resources/RiseOnIapSettings.asset` when absent and refuses occupied paths.
- `iap.catalog.preview` validates the authored catalog and returns the generated catalog/checkpoint diff without writing.
- `iap.catalog.apply` rechecks revision, authoring state and outputs before invoking the official catalog writer. Current outputs return `noOp`; product renames/removals fail closed and require the Project Settings refactor workflow.

## Overview

`IapSdk.Boot` connects the store and loads the catalog. Desktop and WebGL return `Unsupported` without native store calls. Consumables are delivered by their granter before confirmation. `IapPurchase.TransactionId` is the private correlation value for deferred purchases.

## Quick start

```csharp
using Cysharp.Threading.Tasks;
using RiseOn.Iap;
using UnityEngine;

public sealed class Shop  {
    public static async UniTask BuyGemsAsync() {
        var result = await IapSdk.PurchaseAsync(IapProductId.Gems);   // product "Gems" of your IAP catalog
        if (!result.IsSuccess && result.Code is not IapCode.Canceled) Debug.LogWarning(result);
    }
}
```

Buying and restoring wait for Boot and the store's first answer by themselves. Read `IapSdk.Product` and `IapSdk.Owns` only after `await IapSdk.Boot.WhenReady()`; `IapSdk.IsReady` says the store has answered. Use `IapSdk.RestoreAsync()` from the App Store restore action.

## Errors

| Code | Meaning | What to do |
|---|---|---|
| Purchased | Bought now | Nothing; the granter and `OwnershipChanged` already ran |
| Restored | The account owns it: after `RestoreAsync`, or when the player buys a product they already have | Nothing; `Owns` is up to date and no new charge was made |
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
- Fake Store for Editor tests without real charges. **Fake store account** on the settings page ends a subscription, refunds a purchase, or adds one bought on another device.

## Change log

See [CHANGELOG.md](CHANGELOG.md).

## License

MIT. See [LICENSE.md](LICENSE.md).
The fake store drawing follows [Google's purchase flow](https://developer.android.com/google/play/billing/integrate) and [Apple's payment sheet](https://developer.apple.com/documentation/advancedcommerceapi/creating-your-purchases). Test-only outcome controls stay labeled Fake Store; no real account or payment is used.
