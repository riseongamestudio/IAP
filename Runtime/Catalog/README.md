[← README](../../README.md)

## Project settings

Open **RiseOn > IAP** or **Edit > Project Settings > RiseOn > IAP**. The page stores
settings at `Assets/RiseOn/IAP/Resources/RiseOnIapSettings.asset` and writes the
generated product enum under `Assets/RiseOn/IAP/Generated/`.

| Setting | Purpose |
|---|---|
| Apple Prefix | Prefix used by App Store product identifiers. |
| Google Play Key | Base64 RSA key from Play Console; used to validate Google receipts. |
| Fake Store | Enables the pack's free test store in development builds. The Editor always uses it. |
| Products | Product id, type, title, price, description, and a Consumable granter. |

**Apply product names** writes the catalog and assigns numbers to new products.
**Preview product usages** lists generated enum references that can be renamed.
**Refactor usages + names** applies that reviewed list. **Revert product edits**
restores the last page snapshot. If the page is left with pending edits, choose
Apply or Discard/Keep as prompted.

The settings page reports errors that would stop an Android or iOS build, such as
an invalid product id, duplicate generated number, missing Consumable granter,
missing asset location, invalid Apple Prefix, or invalid Google Play key. A Fake
Store warning is allowed for development but should be disabled before release.
