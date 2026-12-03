# Skrill

The Skrill plugin takes invoice payments through Skrill Quick Checkout. The payer is sent to Skrill's hosted page with
a secure redirect, pays there, and comes back to the client portal. The invoice is marked paid only after the plugin
has read the payment from Skrill itself.

> **Testing status:** this plugin has **not** been tested against Skrill's test environment yet. Its unit tests run
> against a local stub server with reply bodies taken from Skrill's documentation. Run the checks under
> "Before going live" on a test account before you take real payments.

## What you need from Skrill

In your Skrill merchant account, under **Settings > Developer Settings**:

| Plugin setting | Where it comes from |
|---|---|
| Merchant account e-mail | The e-mail address of the merchant account that receives the money (`pay_to_email`). |
| Secret word | **Secret word**. Skrill requires lower case, at most 10 characters, no special characters. It signs the status notifications. |
| API/MQI password | **API/MQI password**. Enable the Merchant Query Interface and refunds for the account. The plugin uses it to read a payment's status and to send refunds. |
| Account currency | The one currency this gateway charges in. Only the currencies Skrill Quick Checkout lists are offered. |
| Merchant id (optional) | Your Skrill merchant id. When set, a notification that names another merchant id is refused. |
| Notification signature | `md5sig` (default). Choose `sha2sig` only after Skrill merchant services enabled it for your account. |

The panel stores the secret word and the API/MQI password encrypted, and the plugin never writes them to a log, an
error message or a response.

If your Skrill account restricts the Merchant Query Interface to known IP addresses, add the public addresses of your
panel servers.

## How a payment works

1. The client chooses Skrill on an invoice. The plugin asks Skrill for a Quick Checkout session (`prepare_only`) with
   the invoice number as Skrill's `transaction_id`, the amount and the currency, and sends the client to
   `https://pay.skrill.com/?sid=...`.
2. Skrill posts the result to the plugin's status address,
   `https://<your panel>/api/plugins/skrill/callback/status`. The plugin recomputes the signature from your secret word
   and compares it in constant time, checks the merchant, the invoice reference, the amount and the currency, and only
   then asks the panel to read the payment. A notification that does not verify is refused and changes nothing.
3. The panel reads the payment through Skrill's Merchant Query Interface. Only Skrill status `2` (processed) with the
   invoice amount and currency marks the invoice paid. Status `0` stays pending; `-1` (cancelled), `-2` (failed) and
   `-3` (chargeback) are declined.

If Skrill cannot be reached, or an answer cannot be read or verified, the payment stays **pending** and is read again
later. It is never reported as paid on a guess.

## Refunds

Full and partial refunds are sent from the invoice in the admin panel. The plugin uses Skrill's two step refund
(`prepare`, then `refund`). Each refund carries the panel's refund id; a retried refund with the same id is never sent
twice. If Skrill's answer to a refund is lost (a timeout after the refund was sent), the plugin does not send it again
on its own: check the refund in your Skrill account first. A refund Skrill reports as pending (`0`) is recorded with
Skrill's refund id and completes on Skrill's side.

Refunds must be enabled for your Skrill account; otherwise Skrill answers `REFUND_DENIED`.

## Before going live

On a Skrill test or low value account:

1. Pay an invoice and check that it becomes paid.
2. Cancel on the Skrill page and check that the invoice stays unpaid.
3. Send a partial refund, then the rest, and check both in the Skrill account.
4. Check the panel log for `Skrill notification refused` lines: there should be none for real payments.
