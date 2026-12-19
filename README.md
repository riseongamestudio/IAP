# RiseOn.Iap

In-app purchases through Unity IAP 5 and `IapSdk`. Games define their catalog in
**Project Settings > RiseOn > IAP**, choose an `IIapGranter` for each consumable,
and read non-consumable or subscription ownership through `Owns` and
`OwnershipChanged`. The namespace is `RiseOn.Iap`; the package is
`com.riseon.iap`.

## Contents

- [Requirements](#requirements)
- [Installation](#installation)
- [Overview](#overview)
- [Quick start](#quick-start)
- [Components](#components)
- [Change log](#change-log)
- [License](#license)

## Requirements

| Dependency | How it is installed | Used for |
|---|---|---|
| `com.riseon.bootstrap` 6.0.11 | Package Manager from `package.json` | Boot configuration and status |
| Unity 6000.7 | Unity Editor | Development and tests |
| [Odin Inspector](https://odininspector.com) | Install the licensed SDK from the Asset Store | IAP settings UI |
| `com.unity.purchasing` 5.4.3 | Package Manager from `package.json` | Unity IAP 5 |
| `com.unity.modules.uielements` 1.0.0 | Unity built-in module | Fake Store UI Toolkit sheet |
| `com.riseon.core` 8.0.19 | RiseOn registry from `package.json` | Shared settings and test helpers |
| `com.cysharp.unitask` 2.5.11 | OpenUPM from `package.json` | Async APIs |

Odin is licensed software and must be installed in the project before opening the
settings page. The other dependencies are resolved by Package Manager.

## Installation

**RiseOn registry** (recommended): add the RiseOn registry with the `com.riseon`
scope and OpenUPM with the `com.cysharp` scope to `Packages/manifest.json`, then
add the package:

<!-- riseon:self-install -->
```json
{
  "scopedRegistries": [
    {
      "name": "RiseOn",
      "url": "https://upm.riseongamestudio.com",
      "scopes": ["com.riseon"]
    },
    {
      "name": "OpenUPM",
      "url": "https://package.openupm.com",
      "scopes": ["com.cysharp"]
    }
  ],
  "dependencies": {
    "com.riseon.iap": "8.0.14"
  }
}
```
<!-- /riseon:self-install -->

**Git URL:** dependencies still resolve from their registries. Add OpenUPM and
install `com.riseon.core` as shown above, then use **Package Manager > + > Add
package from git URL** with:

```
https://github.com/riseongamestudio/IAP.git
```

    "com.riseon.iap": "8.0.14"

## Overview

The Bootstrap runs `IapSdk.Boot` in the background. The step connects the store;
product and ownership fetches continue in the background. Wait for
`IapSdk.Boot.WhenReady()` and `IapSdk.WaitUntilReadyAsync()` before buying or
restoring. Desktop and WebGL return `Unsupported` without starting a mobile SDK;
the Editor uses the Fake Store through the same boot step.

Consumables are delivered by their granter and saved before confirmation. A
successful `PurchaseAsync` means the content or ownership was saved and
confirmation was sent. `IapSdk.Purchased` reports the store confirmation callback.

After the catalog loads, use `IapSdk.Product(id).Description` for the localized
store description. Unavailable metadata yields an empty string.

Subscribe to `IapSdk.Deferred` before starting a purchase. It reports the
matching request before `PurchaseAsync` returns `IapResult.Deferred`. Keep a
nonempty `order.TransactionId` privately for attribution if the store supplied
one. Match it against `IapPurchase.TransactionId` on `IapSdk.Purchased`, even
after restarting the app. Google Play's `OrderId` is a separate reporting ID.
Keep transaction tokens out of analytics and logs. Never grant ownership,
confirm a payment or report revenue on deferral.
Unsubscribe when the listener is disposed.

## Quick start

1. Open **RiseOn > IAP**, add products, enter the Google Play key and Apple prefix,
   and select a granter for every consumable.
2. Click **Apply product names** to write the catalog. Use **Preview product usages**
   and **Refactor usages + names** when changing generated enum names.
3. Wait for boot and the catalog, then buy a product:

```csharp
var product = IapSdk.Product(IapProductId.Gems);
if (product.Available) {
    var result = await IapSdk.PurchaseAsync(IapProductId.Gems);
}
```

Read [the granter guide](Runtime/Purchases/README.md), test with the
[Fake Store](Runtime/FakeStore/README.md), and call `IapSdk.RestoreAsync()` from
the App Store Restore button.

## Components

| Component | Read when you need to |
|---|---|
| [Catalog](Runtime/Catalog/README.md) | Define products and apply or revert generated names |
| [Purchases and granters](Runtime/Purchases/README.md) | Save consumables exactly once and handle purchase events |
| [SDK](Runtime/Sdk/README.md) | Understand startup, receipts, readiness, and errors |
| [Fake Store](Runtime/FakeStore/README.md) | Test purchases, delayed approval, and ownership without charging |

The Fake Store uses UI Toolkit and does not create or repair a scene EventSystem.
The default Fake Store sorting order is `32000`.

## Change log

See [CHANGELOG.md](CHANGELOG.md) for API changes and migration notes.

## License

[MIT](LICENSE.md).


Git URL: https://github.com/riseongamestudio/IAP.git.
Local directory: ile:D:/path/to/IAP.



Git URL: https://github.com/riseongamestudio/IAP.git.
Local directory: ile:D:/path/to/IAP.



Git URL: https://github.com/riseongamestudio/IAP.git.
Local directory: ile:D:/path/to/IAP.

Git URL: https://github.com/riseongamestudio/IAP.git
Local directory: file:D:/path/to/IAP
