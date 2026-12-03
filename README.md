# Skrill payment plugin for Hostpanel

A `Payment` plugin (issue innovayse/hostpanel#1087) built on the public `Hostpanel.Sdk` 3.19.0. It lives in its own
repository and is not added to the host.

- `IPaymentPlugin`: Quick Checkout session with a secure redirect, status through the Merchant Query Interface (MQI),
  full and partial refunds through `RefundAsync(RefundInstruction)`.
- `IPluginEndpoints` with the `endpoints` capability: the public callback `POST /status` receives Skrill's
  `status_url` notification, verifies it, and asks the host to read the order (`IPluginHostPaymentApi`).
- Not implemented: `IPaymentCancelPlugin` (Skrill documents no way to cancel an open Quick Checkout session; an unpaid
  session simply expires) and `IStoredCredentialPlugin` (saved methods need Skrill 1-Tap, which this plugin does not use).

Operator documentation: [`docs/payments/skrill.md`](docs/payments/skrill.md).

## Layout

| Path | What |
|---|---|
| `src/Innovayse.Hostpanel.Plugins.Skrill/SkrillPaymentPlugin.cs` | The entry point the host creates. |
| `src/.../Api` | HTTP calls to Skrill (`SkrillClient`), form and XML readers, status mapping. |
| `src/.../Callbacks` | The `status_url` handler. |
| `src/.../Signatures` | `md5sig` / `sha2sig` recomputation and constant-time comparison. |
| `src/.../Ledger` | Records in the host's plugin-wide store: expected amount per order, refund ids, handled notifications. |
| `src/.../Configuration` | Settings, validation and the supported currency list. |
| `tests/...` | xUnit tests against a local `StubHttpServer` with bodies from Skrill's documentation. |

## Vendor sources

- Quick Checkout guide: https://docs.paysafe.com/docs/digital-wallets/quick-checkout/introduction
- MD5 signature: https://docs.paysafe.com/docs/digital-wallets/quick-checkout/md5
- SHA-256 signature: https://docs.paysafe.com/docs/digital-wallets/quick-checkout/sha-256
- Currencies: https://docs.paysafe.com/docs/digital-wallets/quick-checkout/currencies
- Merchant Query Interface: https://docs.paysafe.com/docs/digital-wallets/api-mqi/mqi
- Refunds: https://docs.paysafe.com/docs/digital-wallets/api-mqi/refunds

## Unverified against the vendor (check on a test account)

These points are not stated precisely in the documentation and were not confirmed against Skrill's servers:

1. **`prepare_only` answer.** The guide says the session id is read "from the response body". The plugin takes a body of
   1 to 32 ASCII letters and digits as the session id and treats anything else (including Skrill's error answer, whose
   exact shape is not documented) as a failed session.
2. **MQI request method.** The guide says the MQI is reached by "posting an HTTPS query" but its examples use GET. The
   plugin POSTs a form so the password hash never appears in a URL.
3. **MQI answer layout.** Documented as `200 OK` (or `200\tOK`) on the first line and the form on the next. The plugin
   accepts either and also a body that is only the form. A first line of `403` is taken as "transaction not found"
   (documented only for `repost`) and reads as pending.
4. **`sha2sig` construction.** Documented as "constructed in the same way" as `md5sig` with SHA-256. The plugin keeps
   the upper-case MD5 of the secret word inside the string. `md5sig` is the default; switch only after testing.
5. **Signed fields.** The signature covers `mb_amount`/`mb_currency` (the merchant account's currency), not
   `amount`/`currency`. The callback compares the unsigned `amount`/`currency` with the order as a sanity check; the
   authoritative check is the MQI read the host performs, which is authenticated by the API/MQI password over TLS.
6. **Refund amount currency.** The refund `amount` is sent in the account currency, the same one the payment used.
7. **Duplicate `transaction_id`.** Skrill requires a unique `transaction_id`; the plugin reuses the invoice number on a
   retried session so only one payment can match it. How Skrill treats a second session with the same id before the
   first is paid is not documented.
8. **Pending refunds.** A refund answered with status `0` is reported to the host with Skrill's refund id; a later
   `-2` from Skrill is not tracked because the plugin sets no `refund_status_url`.

## Credentials

The issue lists the merchant e-mail and the secret word. Reading a payment status (MQI) and refunds also need the
API/MQI password, so the plugin has a third required secret setting. Without the status read, the plugin could not
confirm a payment from Skrill itself.

## Limits

- The ledger uses the host's plugin-wide store (1000 keys, 30 day expiry). With the basic store (no
  `IPluginStoreAdvanced`) claims are a read then a write, so two processes retrying one refund id at the same instant
  could both send it; the advanced store makes the claim atomic.
- A notification for an order whose ledger record expired (older than 30 days) is refused; the host still reads
  pending orders on its own schedule.

## Host requirement

The plugin needs Hostpanel **0.12.0** or later (`minHostVersion`), the first host release that ships
`Hostpanel.Sdk` 3.19.0 according to the SDK's `PluginSdkHostReleases` table. The SDK is pinned to exactly 3.19.0 in
`Directory.Packages.props`; moving the pin means moving `minHostVersion` with it.

## Settings

Configured on the Integrations page after installing the plugin. The full operator guide is
[docs/payments/skrill.md](docs/payments/skrill.md).

| Key | Type | Required | Meaning |
|---|---|---|---|
| `merchantEmail` | text | yes | The e-mail address of the Skrill merchant account that receives the payments. |
| `secretWord` | secret | yes | The secret word from Developer Settings; it signs the status notifications. |
| `apiPassword` | secret | yes | The API/MQI password; it reads payment status and sends refunds. |
| `currency` | select | yes | The one currency this gateway charges in, from the Quick Checkout list. |
| `merchantId` | text | no | When set, a status notification from another merchant id is refused. |
| `signature` | select: `md5`, `sha256` | no | Notification signature; use `sha256` only after Skrill enabled it; default `md5`. |

## Testing status

Tested against vendor test environment: not yet.

The unit tests run the plugin against a local stub of the Skrill API. Before the first live use, run through the
assumptions listed above and in the operator guide on a Skrill test account.

## Marketplace listing

The cover and three screenshots are in `screenshots/` (1600 by 1000, WebP) and ship in the package; their editable SVG
sources are in `design/`. They are mockups of this plugin's own screens with generic example data only.

## Brand assets

The plugin icon, the cover and the screenshots show the official Skrill logo, unaltered: the file that www.skrill.com, the website of Skrill (Paysafe), serves as its own logo
(`https://www.skrill.com/_assets/0bfb7ad8267082dcb2400efed24b8f0d/images/icons/Skrill_Logo_With_Tagline.svg`). The logo was taken from that file. The logo is drawn for a dark background, so the icon and the design sources place it on a plain dark panel; the logo itself is untouched. The icon is that file with only `role="img"`, a `<title>` and the background panel added to the root. The design
sources in `design/` use its path data character for character inside a group whose `transform` only sets position
and size, and the cover and the screenshots are rendered from them at 1600 by 1000. `BrandAssetsTests` pins the path
data. The Skrill name and logo belong to Skrill (Paysafe) and are used here only to identify the service this plugin connects
to; they are not licensed under this repository's license.

## Development

Rules for changing this repository are in [rules/](rules/README.md). Build and test in a container with the
repository's `.editorconfig`; warnings are errors:

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```

CI (`.github/workflows/ci.yml`) builds, tests and stages the unsigned package on every pull request. Releases are made
only by a maintainer by pushing a `vX.Y.Z` tag: `.github/workflows/release.yml` builds, tests, packs, signs the package
with the `PLUGIN_SIGNING_KEY` secret of the protected `release` environment, attaches the zip to the GitHub release
and uploads it to the marketplace, as described in [rules/plugin.md](rules/plugin.md).

License: proprietary, all rights reserved by Innovayse (see `LICENSE`).
