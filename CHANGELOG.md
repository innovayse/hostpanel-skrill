# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.0]

The first release; the version in `plugin.json` and the project is 1.0.0, and the release tag is `v1.0.0`.

### Added

- Skrill Quick Checkout with a secure redirect, status query through the Merchant Query Interface, full and partial
  refunds, and signed status notifications on `POST /status`.
- Built on `Hostpanel.Sdk` 3.19.0, manifest version 2, for host 0.12.0 or later. Not yet tested against the vendor's test environment.
- A payment or refund whose instruction names a currency other than the account currency is refused before Skrill is
  called (`PaymentInstruction.Currency` and `RefundInstruction.Currency`, SDK 3.19.0).
- A status notification whose read request to the host fails releases its handled mark, so Skrill's retry is handled again,
  and the mark is keyed by the signed order reference and status only.
- A refund whose prepare step fails for any reason, a cancellation included, releases its claim so a retry may send it.
