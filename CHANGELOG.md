# Changelog

All notable changes to `com.riseon.iap` are recorded here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and
[Semantic Versioning](https://semver.org/).

## [Unreleased]

### Fixed

- The granter guide writes the save again for a transaction the ledger already
  holds. The previous example returned early, so after a failed write in the same
  session the purchase was confirmed while its content existed only in memory.

## [6.1.0] - 2026-12-12

### Added

- `IapOrder.TransactionId` is a public get-only property. It is stable across
  every delivery of one purchase so a game can save it with consumable content
  and make its granter exactly once.
- The granter guide and an EditMode regression test document the game-owned
  exactly-once ledger used alongside the pack's confirmation record.

## [6.0.1] - 2026-12-09

- Shared Utils control theming across the Fake Store controls and overflow scroll
  content.

## [6.0.0] - 2026-12-08

- Configured Bootstrapper 4.0.0 startup profiles and kept IAP business settings
  owned by this package.
- Improved startup failures, catalog readiness, product refactoring, and the
  UI Toolkit Fake Store.

## [5.1.1] - 2026-12-08

- Shared Utils test helpers and rename orchestration, and tightened fade timing and
  multi-pack consumer fixtures.

## [5.1.0] - 2026-12-08

- Added Fake Store payment feedback and platform audio/haptic test support.

## [5.0.1] - 2026-12-07

- Improved Bootstrapper retry reporting and CodeRename analysis timing.

## [5.0.0] - 2026-12-06

- Moved startup to `IapSdk.Boot`, isolated store sessions, and clarified catalog
  editing, ownership, receipts, and generated product names.
- Added the UI Toolkit Fake Store and maintained the existing purchase API.

## [4.1.2] - 2026-12-05

- Kept Fake Store focus navigation inside its UI and preserved keyboard guards.

## [4.1.1] - 2026-12-05

- Installed Utils Core 4.1.0 from the RiseOn registry.

## [4.1.0] - 2026-12-05

- Loaded Fake Store themes reliably, added fading payment pages, and declared the
  UI Toolkit module dependency.

## [4.0.2] - 2026-12-05

- Added the UI Toolkit/UIDocument Fake Store without creating a scene EventSystem.

## [4.0.1] - 2026-12-04

- Positioned the Fake Store sheet in the native-style sorting range and updated the
  Utils Core dependency.

## [4.0.0] - 2026-12-03

- Pinned shared release tooling, validated Android library metadata, and made
  catalog refactoring explicit.

## [3.0.0] - 2026-11-26

- Replaced the game manager with one `IIapGranter` per consumable and kept
  non-consumable ownership in the store.

## [2.0.0] - 2026-11-20

- Standardized result spelling, raised the Unity minimum, and moved consumable
  delivery to granters.

## [1.0.1] - 2026-11-20

- Made the package compile cleanly when Odin Inspector is absent.

## [1.0.0] - 2026-11-20

- Initial release.
