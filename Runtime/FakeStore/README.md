[← README](../../README.md)

## Fake Store

The pack's Fake Store runs through `IapSdk.Boot` in the Editor and in Android or
iOS development builds with **Fake Store** enabled. It uses the product Title,
Description, and Price from IAP settings and never charges an account.

The payment sheet uses UI Toolkit and sorting order `32000` by default. Keep game
UI below `10000`; change **Fake Store Order** under **Project Settings > RiseOn >
IAP > Stores** only when another panel needs a different order. The pack does not
create or repair a scene EventSystem.

Google Play mode provides cards that always approve, always decline, approve after
a delay, or decline after a delay. App Store mode provides Buy, Decline, and Ask to
Buy choices. Delayed answers use realtime and can arrive after `PurchaseAsync`
returns `Deferred`; consumables then raise `IapSdk.Granted`, and ownership changes
raise `IapSdk.OwnershipChanged`.

Cancel by tapping outside the sheet or pressing its X button. The sheet follows
the Editor or platform light/dark theme and keeps its selection while the theme
changes. Its feedback audio and haptics simulate store semantics; real store
authentication, billing, and device behavior still require store test accounts.
