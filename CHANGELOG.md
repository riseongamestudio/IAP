# Change log

## [10.1.4] - 2026-12-31

- Show the game icon on the App Store sheet of the fake store, as Google Play's already did, and hide idle scroll bars while retaining scrolling and purchase decisions.

## [10.1.3] - 2026-12-28

- In the Editor, clearing the game's data or renaming the game no longer empties the **Fake store account**, so restoring purchases after a reinstall can be tried. The store keeps purchases on a device too. It is kept for you and this project, in `UserSettings/RiseOn`. Purchases made with the fake store before this version start over.

## [10.1.2] - 2026-12-25

- A checkout that changes line endings, which Git does on Windows, no longer makes the generated products look edited or out of date.

## [10.1.1] - 2026-12-25

- The popup for a failed start, when chosen in the step's settings, has its own words instead of a general message.

## [10.1.0] - 2026-12-24

- **Fake store account** on the settings page shows what the Editor's fake account owns and changes it: end a subscription, refund a purchase, or own a product bought on another device. While the build target is iOS a running game is told of a loss at once, as the App Store does. `iap.fakeaccount.set` does the same from the CLI.
- In the Editor the fake account keeps its purchases between Play sessions, as the stores do. A build with the Fake Store still forgets them when it closes.

## [10.0.0] - 2026-12-23

- **Breaking:** needs RiseOn.Bootstrap 9. What happens when the step fails is now chosen in the step's own settings on the Bootstrap page. The default is to continue, as before.

## [9.0.1] - 2026-12-23

- Buying a product the account already owns, for example one bought on another device, returns `Restored` and updates `Owns`. It returned `Failed` until the next launch.
- The fake store refuses to sell an owned product again, as Google Play does.

## [9.0.0] - 2026-12-23

- **Breaking:** needs RiseOn.Bootstrap 7, whose boot steps return `UniTask`.
- **Breaking:** `PurchaseAsync` and `RestoreAsync` return `Result<IapCode>` (`IapResult` and the restore `bool` are gone) and take a `CancellationToken`. They wait for Boot and the store instead of throwing; a second purchase returns `Busy` and a product the store did not return is `NotAvailable`.
- **Breaking:** `WaitUntilReadyAsync` is removed: `await IapSdk.Boot.WhenReady(token)` and check `IapSdk.IsReady`.
- No App Open ad follows the payment sheet or a restore.
- `RestoreAsync` ends after the store has returned the purchases, so `Owns` is right on the next line. It fails when they could not be read.
- `IapSdk.Owns` keeps the store's last answer on this device until the store answers again, so an offline or failing store no longer takes "remove ads" and subscriptions away from paying players.
- An exception thrown by the game's granter or event handler is logged in full.
- The link to Bootstrap is the shared one, in the same place on every settings page.
- The Android library compiles with the game's own SDK version, so a fresh Unity install needs no extra Android platform.

## [8.0.20] - 2026-12-20

- Add typed headless Core actions for IAP settings creation and catalog preview/apply. Actions validate project-owned files, refuse product renames/removals without the production refactor workflow, and never call a store or purchase service.

## [8.0.19] - 2026-12-20

- Build the source generator with Unity 6000.7.0f1's DotNetSdk Roslyn compiler path.
- Remove the pre-6.7 FakeStore EntityId compatibility branch.
- Pin the reusable RiseOn tooling workflows to f1e29294282e631523e2fdf76ae2eb377dcba9ce.

## [8.0.18] - 2026-12-19

- Publish the Unity 6000.7 and Odin Inspector 4.1 package contract.

## [8.0.0] - 2026-12-18

- Breaking release. Unity 6000.7.0f1 is the minimum supported Editor version.
- The package uses `ODIN_INSPECTOR_4_1` for its Odin gate.
- No compatibility aliases or old package APIs are retained.