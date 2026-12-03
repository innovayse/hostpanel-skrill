using System.Net;
using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Host;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.Skrill.Api;
using Innovayse.Hostpanel.Plugins.Skrill.Configuration;
using Innovayse.Hostpanel.Plugins.Skrill.Enums;
using Innovayse.Hostpanel.Plugins.Skrill.Ledger;
using Innovayse.Hostpanel.Plugins.Skrill.Signatures;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Skrill.Callbacks;

/// <summary>
/// Handles Skrill's POST to the <c>status_url</c>. The notification is a hint, never proof: after it verifies (signature,
/// merchant, a known order, amount and currency) the plugin asks the host to read the order, and the host settles only
/// from <see cref="IPaymentPlugin.GetStatusAsync"/>, which asks Skrill's Merchant Query Interface itself.
/// </summary>
internal sealed class SkrillStatusNotificationHandler
{
    /// <summary>The declared callback route.</summary>
    public const string Route = "/status";

    /// <summary>The largest body read; a real notification is well under 2 KB.</summary>
    private const int MaxBodyBytes = 16 * 1024;

    /// <summary>The longest <c>transaction_id</c> Skrill accepts.</summary>
    private const int MaxTransactionIdLength = 100;

    /// <summary>The body Skrill expects with HTTP 200 to stop retrying.</summary>
    private static readonly ReadOnlyMemory<byte> OkBody = Encoding.ASCII.GetBytes("OK");

    /// <summary>The account settings.</summary>
    private readonly SkrillSettings _settings;

    /// <summary>The plugin's records.</summary>
    private readonly SkrillLedger _ledger;

    /// <summary>The host's logger; never given a field value from the request.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="SkrillStatusNotificationHandler"/> class.</summary>
    /// <param name="settings">The account settings.</param>
    /// <param name="ledger">The plugin's records.</param>
    /// <param name="logger">The host's logger.</param>
    public SkrillStatusNotificationHandler(SkrillSettings settings, SkrillLedger ledger, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(logger);
        _settings = settings;
        _ledger = ledger;
        _logger = logger;
    }

    /// <summary>Verifies a notification and, when it holds, asks the host to read the order.</summary>
    /// <param name="call">The callback call.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><c>200 OK</c> for a verified notification (new or repeated), a problem otherwise.</returns>
    public async Task<PluginReply> HandleAsync(PluginCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);
        if (call.Area != PluginArea.Callback
            || call.Method != PluginRouteMethod.Post
            || !string.Equals(call.Route, Route, StringComparison.Ordinal))
        {
            return PluginReply.Problem((int)HttpStatusCode.NotFound, SkrillNotificationCodes.RouteUnknown);
        }

        if (call.Body.Length is 0 or > MaxBodyBytes
            || !TryDecode(call.Body, out var text)
            || !SkrillForm.TryParse(text, out var fields)
            || !TryReadSigned(fields, out var signed))
        {
            _logger.LogWarning("Skrill notification refused: the body is not a readable notification.");
            return Problem(SkrillNotificationCodes.Malformed);
        }

        var signatureField = _settings.Signature == SkrillSignatureKind.Sha256 ? "sha2sig" : "md5sig";
        fields.TryGetValue(signatureField, out var posted);
        if (!SkrillSignature.Verify(_settings.Signature, _settings.SecretWord, signed, posted))
        {
            _logger.LogWarning("Skrill notification refused: the signature does not verify.");
            return PluginReply.Problem((int)HttpStatusCode.Forbidden, SkrillNotificationCodes.SignatureInvalid);
        }

        if (!IsOwnMerchant(fields, signed))
        {
            _logger.LogWarning("Skrill notification refused: it names another merchant account.");
            return PluginReply.Problem((int)HttpStatusCode.Forbidden, SkrillNotificationCodes.MerchantMismatch);
        }

        var expected = await _ledger.FindOrderAsync(signed.TransactionId, ct);
        if (expected is null)
        {
            _logger.LogWarning("Skrill notification refused: it names an order this plugin did not create.");
            return Problem(SkrillNotificationCodes.OrderUnknown);
        }

        if (!MatchesExpected(fields, expected))
        {
            _logger.LogWarning("Skrill notification refused: the amount or currency differs from the order.");
            return Problem(SkrillNotificationCodes.AmountMismatch);
        }

        // Keyed by the signed order reference and status only: mb_transaction_id is not covered by the signature.
        if (!await _ledger.MarkNotificationAsync(signed.TransactionId, signed.Status, ct))
        {
            // A repeat of a notification already handled: Skrill gets its OK again and nothing else happens.
            return Ok();
        }

        if (call.Host is IPluginHostPaymentApi payments)
        {
            try
            {
                await payments.RequestOrderReadAsync(signed.TransactionId, ct);
            }
            catch
            {
                // The host did not take the request: forget the notification so Skrill's retry is handled, not dropped.
                await _ledger.UnmarkNotificationAsync(signed.TransactionId, signed.Status, CancellationToken.None);
                throw;
            }
        }

        return Ok();
    }

    /// <summary>The answer that stops Skrill from retrying.</summary>
    /// <returns><c>200</c> with <c>OK</c> as plain text.</returns>
    private static PluginReply Ok()
    {
        return PluginReply.Raw((int)HttpStatusCode.OK, OkBody, "text/plain");
    }

    /// <summary>A <c>400</c> problem with a fixed code.</summary>
    /// <param name="code">The problem code.</param>
    /// <returns>The reply.</returns>
    private static PluginReply Problem(string code)
    {
        return PluginReply.Problem((int)HttpStatusCode.BadRequest, code);
    }

    /// <summary>Decodes the body as strict UTF-8 (the form itself is ASCII with percent escapes).</summary>
    /// <param name="body">The body bytes.</param>
    /// <param name="text">The decoded text.</param>
    /// <returns><see langword="true"/> when the bytes are valid UTF-8.</returns>
    private static bool TryDecode(ReadOnlyMemory<byte> body, out string text)
    {
        try
        {
            text = new UTF8Encoding(false, true).GetString(body.Span);
            return true;
        }
        catch (DecoderFallbackException)
        {
            text = string.Empty;
            return false;
        }
    }

    /// <summary>Reads the signed fields; each must be present and the order reference within Skrill's limit.</summary>
    /// <param name="fields">The posted fields.</param>
    /// <param name="signed">The signed fields.</param>
    /// <returns><see langword="true"/> when all are present.</returns>
    private static bool TryReadSigned(IReadOnlyDictionary<string, string> fields, out SkrillSignedFields signed)
    {
        signed = new SkrillSignedFields(string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
        if (!fields.TryGetValue("merchant_id", out var merchantId)
            || !fields.TryGetValue("transaction_id", out var transactionId)
            || !fields.TryGetValue("mb_amount", out var mbAmount)
            || !fields.TryGetValue("mb_currency", out var mbCurrency)
            || !fields.TryGetValue("status", out var status)
            || transactionId.Length is 0 or > MaxTransactionIdLength
            || merchantId.Length == 0
            || status.Length == 0)
        {
            return false;
        }

        signed = new SkrillSignedFields(merchantId, transactionId, mbAmount, mbCurrency, status);
        return true;
    }

    /// <summary>
    /// Checks the notification is for this account: the signed <c>merchant_id</c> equals the configured one when set, and
    /// <c>pay_to_email</c>, when posted, is the configured merchant e-mail.
    /// </summary>
    /// <param name="fields">The posted fields.</param>
    /// <param name="signed">The signed fields.</param>
    /// <returns><see langword="true"/> when nothing names another account.</returns>
    private bool IsOwnMerchant(IReadOnlyDictionary<string, string> fields, SkrillSignedFields signed)
    {
        if (_settings.MerchantId is not null && !string.Equals(signed.MerchantId, _settings.MerchantId, StringComparison.Ordinal))
        {
            return false;
        }

        return !fields.TryGetValue("pay_to_email", out var payTo)
            || string.Equals(payTo.Trim(), _settings.MerchantEmail, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Compares the posted payment amount and currency (<c>amount</c>, <c>currency</c>: what the plugin sent) with the
    /// order's record. An amount that does not parse is a mismatch.
    /// </summary>
    /// <param name="fields">The posted fields.</param>
    /// <param name="expected">The order's record.</param>
    /// <returns><see langword="true"/> when both match exactly.</returns>
    private static bool MatchesExpected(IReadOnlyDictionary<string, string> fields, SkrillExpectedPayment expected)
    {
        if (!fields.TryGetValue("amount", out var amount)
            || !fields.TryGetValue("currency", out var currency)
            || !string.Equals(currency, expected.CurrencyAlpha, StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            return PluginMoney.ToMinorUnits(amount, expected.CurrencyAlpha) == expected.AmountMinor;
        }
        catch (FormatException)
        {
            return false;
        }
        catch (OverflowException)
        {
            return false;
        }
    }
}
