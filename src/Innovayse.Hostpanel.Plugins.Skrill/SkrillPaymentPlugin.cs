using System.Globalization;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Skrill.Api;
using Innovayse.Hostpanel.Plugins.Skrill.Callbacks;
using Innovayse.Hostpanel.Plugins.Skrill.Configuration;
using Innovayse.Hostpanel.Plugins.Skrill.Enums;
using Innovayse.Hostpanel.Plugins.Skrill.Ledger;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Skrill;

/// <summary>
/// Skrill payment gateway: Quick Checkout with a secure redirect (<c>prepare_only</c> session), status through the
/// Merchant Query Interface, full and partial refunds, and the signed <c>status_url</c> notification as a hint for the
/// host to read the order. When Skrill cannot be reached or an answer cannot be verified, a payment reads as not paid.
/// </summary>
public sealed class SkrillPaymentPlugin : IPaymentPlugin, IPluginEndpoints
{
    /// <summary>The longest order number Skrill accepts as <c>transaction_id</c>.</summary>
    private const int MaxTransactionIdLength = 100;

    /// <summary>The longest <c>return_url</c> and <c>cancel_url</c> Skrill accepts.</summary>
    private const int MaxReturnUrlLength = 240;

    /// <summary>The longest <c>status_url</c> Skrill accepts.</summary>
    private const int MaxStatusUrlLength = 400;

    /// <summary>The longest <c>pay_from_email</c> Skrill accepts.</summary>
    private const int MaxPayerEmailLength = 100;

    /// <summary>The longest <c>detail1_text</c> Skrill accepts.</summary>
    private const int MaxDetailTextLength = 240;

    /// <summary>The account settings.</summary>
    private readonly SkrillSettings _settings;

    /// <summary>The Skrill API client.</summary>
    private readonly SkrillClient _client;

    /// <summary>The plugin's records in the host's plugin-wide store.</summary>
    private readonly SkrillLedger _ledger;

    /// <summary>The host's logger; never given a secret, a payer detail or a response body.</summary>
    private readonly ILogger<SkrillPaymentPlugin> _logger;

    /// <summary>Initializes a new instance of the <see cref="SkrillPaymentPlugin"/> class. The host calls this one.</summary>
    /// <param name="configuration">This plugin's settings, decrypted by the host.</param>
    /// <param name="httpClientFactory">The host's factory; the client named after the plugin id never follows redirects.</param>
    /// <param name="store">The host's plugin-wide store.</param>
    /// <param name="logger">The host's logger.</param>
    public SkrillPaymentPlugin(
        IConfiguration configuration,
        IHttpClientFactory httpClientFactory,
        IPluginStore store,
        ILogger<SkrillPaymentPlugin> logger)
        : this(configuration, httpClientFactory, store, logger, SkrillEndpoints.Production, TimeProvider.System)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SkrillPaymentPlugin"/> class with explicit addresses and clock.</summary>
    /// <param name="configuration">This plugin's settings.</param>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    /// <param name="store">The plugin-wide store.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="endpoints">The Skrill addresses.</param>
    /// <param name="timeProvider">The clock of the HTTP deadlines.</param>
    internal SkrillPaymentPlugin(
        IConfiguration configuration,
        IHttpClientFactory httpClientFactory,
        IPluginStore store,
        ILogger<SkrillPaymentPlugin> logger,
        SkrillEndpoints endpoints,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(logger);
        _settings = SkrillSettingsReader.Read(configuration);
        _client = new SkrillClient(
            httpClientFactory.CreateClient(SkrillSettingKeys.PluginId), new PluginHttp(timeProvider), endpoints, _settings);
        _ledger = new SkrillLedger(store);
        _logger = logger;
    }

    /// <inheritdoc />
    public string CurrencyCode => _settings.CurrencyNumeric;

    /// <inheritdoc />
    public bool AcceptsCurrency(string currencyNumeric)
    {
        return string.Equals(currencyNumeric, _settings.CurrencyNumeric, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public async Task<PaymentSession> CreatePaymentAsync(PaymentInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        EnsureAccountCurrency(instruction.Currency, nameof(instruction.Currency));
        ValidateOrderNumber(instruction.OrderNumber);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(instruction.AmountMinor);
        var returnUrl = RequireAddress(instruction.ReturnUrl, MaxReturnUrlLength, nameof(instruction.ReturnUrl));

        var fields = new List<KeyValuePair<string, string>>
        {
            new("pay_to_email", _settings.MerchantEmail),
            new("transaction_id", instruction.OrderNumber),
            new("amount", AmountText(instruction.AmountMinor)),
            new("currency", _settings.CurrencyAlpha),
            new("return_url", returnUrl),
            new("cancel_url", returnUrl),
        };

        if (instruction.CallbackBaseUrl is { Length: > 0 } callbackBase)
        {
            var statusUrl = RequireAddress(
                callbackBase + SkrillStatusNotificationHandler.Route, MaxStatusUrlLength, nameof(instruction.CallbackBaseUrl));
            fields.Add(new("status_url", statusUrl));
        }
        else
        {
            _logger.LogWarning("The host gave no callback address; Skrill payments are confirmed by status reads only.");
        }

        if (Language(instruction.Language) is { } language)
        {
            fields.Add(new("language", language));
        }

        if (instruction.PayerEmail is { Length: > 0 and <= MaxPayerEmailLength } payerEmail)
        {
            fields.Add(new("pay_from_email", payerEmail));
        }

        fields.Add(new("detail1_description", "Invoice"));
        fields.Add(new("detail1_text", Truncate(instruction.Description ?? instruction.OrderNumber, MaxDetailTextLength)));

        // Recorded before Skrill is called, so a notification that arrives first still finds its order.
        await _ledger.RecordOrderAsync(
            instruction.OrderNumber, new SkrillExpectedPayment(instruction.AmountMinor, _settings.CurrencyAlpha), ct);

        var sessionId = await _client.PrepareSessionAsync(fields, ct);
        return new PaymentSession(instruction.OrderNumber, _client.RedirectAddress(sessionId));
    }

    /// <inheritdoc />
    public async Task<GatewayPaymentStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct)
    {
        ValidateOrderNumber(gatewayOrderId);

        IReadOnlyDictionary<string, string>? fields;
        try
        {
            fields = await _client.QueryStatusAsync(gatewayOrderId, ct);
        }
        catch (PluginHttpException exception)
        {
            _logger.LogWarning("Skrill status query failed ({Fault}); the payment stays pending.", exception.Fault);
            return Pending(null);
        }
        catch (SkrillApiException exception)
        {
            _logger.LogWarning("Skrill status query failed: {Reason} The payment stays pending.", exception.Message);
            return Pending(null);
        }

        if (fields is null)
        {
            return Pending(null);
        }

        fields.TryGetValue("status", out var rawStatus);
        if (!fields.TryGetValue("transaction_id", out var transactionId)
            || !string.Equals(transactionId, gatewayOrderId, StringComparison.Ordinal))
        {
            _logger.LogWarning("Skrill status answer names another order; the payment stays pending.");
            return Pending(rawStatus);
        }

        if (fields.TryGetValue("pay_to_email", out var payTo)
            && !string.Equals(payTo.Trim(), _settings.MerchantEmail, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Skrill status answer names another merchant account; the payment stays pending.");
            return Pending(rawStatus);
        }

        var state = SkrillStatusCodes.ToState(SkrillStatusCodes.Parse(rawStatus));
        fields.TryGetValue("mb_transaction_id", out var skrillId);
        if (state != GatewayPaymentState.Paid)
        {
            return new GatewayPaymentStatus(state, skrillId, rawStatus);
        }

        return await ConfirmPaidAsync(gatewayOrderId, fields, skrillId, rawStatus, ct);
    }

    /// <inheritdoc />
    public async Task<string> RefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        EnsureAccountCurrency(instruction.Currency, nameof(instruction.Currency));
        ValidateOrderNumber(instruction.GatewayOrderId);
        ArgumentException.ThrowIfNullOrWhiteSpace(instruction.RefundId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(instruction.AmountMinor);
        ArgumentOutOfRangeException.ThrowIfNegative(instruction.AlreadyRefundedMinor);

        var claim = await _ledger.ClaimRefundAsync(instruction.RefundId, ct);
        switch (claim.State)
        {
            case SkrillRefundClaimState.Completed when claim.Reference is not null:
                return claim.Reference;
            case SkrillRefundClaimState.Claimed:
                break;
            default:
                throw new InvalidOperationException(
                    "An earlier attempt of this refund reached Skrill with an unknown outcome. Check the refund in the "
                    + "Skrill account before retrying; it is not sent again so it cannot be paid twice.");
        }

        string sessionId;
        try
        {
            sessionId = await _client.PrepareRefundAsync(instruction.GatewayOrderId, AmountText(instruction.AmountMinor), ct);
        }
        catch
        {
            // Preparing moves no money, whatever the failure (refusal, timeout, cancellation), so the claim is
            // released and a retry may prepare again.
            await _ledger.ReleaseRefundAsync(instruction.RefundId, CancellationToken.None);
            throw;
        }

        var answer = await _client.ExecuteRefundAsync(sessionId, ct);
        var status = SkrillStatusCodes.Parse(answer.Status);
        if ((status is SkrillTransactionStatus.Processed or SkrillTransactionStatus.Pending)
            && answer.MbTransactionId is { Length: > 0 } reference)
        {
            await _ledger.CompleteRefundAsync(instruction.RefundId, reference, ct);
            return reference;
        }

        if (status == SkrillTransactionStatus.Failed)
        {
            await _ledger.ReleaseRefundAsync(instruction.RefundId, ct);
            throw new SkrillApiException($"Skrill declined the refund ({answer.Error ?? "no error code"}).");
        }

        // The claim stays: the answer does not say whether money moved, so a retry must not send it again.
        throw new SkrillApiException($"Skrill answered the refund without a usable result ({answer.Error ?? "no error code"}).");
    }

    /// <inheritdoc />
    public Task<PluginReply> HandleAsync(PluginCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);
        var handler = new SkrillStatusNotificationHandler(_settings, _ledger, _logger);
        return handler.HandleAsync(call, ct);
    }

    /// <summary>
    /// Confirms a processed payment before it is reported paid: the amount must parse in the account currency and, when
    /// the order is recorded, equal what it should collect. Anything else stays pending.
    /// </summary>
    /// <param name="gatewayOrderId">The order number.</param>
    /// <param name="fields">The status answer.</param>
    /// <param name="skrillId">Skrill's transaction id.</param>
    /// <param name="rawStatus">Skrill's status code.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Paid with amount and currency, or pending.</returns>
    private async Task<GatewayPaymentStatus> ConfirmPaidAsync(
        string gatewayOrderId,
        IReadOnlyDictionary<string, string> fields,
        string? skrillId,
        string? rawStatus,
        CancellationToken ct)
    {
        var currency = fields.TryGetValue("currency", out var answered) ? answered : null;
        if (!string.Equals(currency, _settings.CurrencyAlpha, StringComparison.Ordinal)
            || !fields.TryGetValue("amount", out var amountText)
            || !TryMinorUnits(amountText, out var amountMinor))
        {
            _logger.LogWarning("Skrill reports a processed payment whose amount or currency cannot be read; it stays pending.");
            return Pending(rawStatus);
        }

        var expected = await _ledger.FindOrderAsync(gatewayOrderId, ct);
        if (expected is not null && (expected.AmountMinor != amountMinor || expected.CurrencyAlpha != currency))
        {
            _logger.LogWarning("Skrill reports a processed payment for another amount than the order; it stays pending.");
            return Pending(rawStatus);
        }

        return new GatewayPaymentStatus(GatewayPaymentState.Paid, skrillId, rawStatus, amountMinor, _settings.CurrencyNumeric);
    }

    /// <summary>A pending status, the safe answer whenever the payment cannot be confirmed.</summary>
    /// <param name="rawStatus">Skrill's status code, when one was read.</param>
    /// <returns>The status.</returns>
    private static GatewayPaymentStatus Pending(string? rawStatus)
    {
        return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, rawStatus);
    }

    /// <summary>Converts Skrill's amount text in the account currency to minor units.</summary>
    /// <param name="text">The amount text.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <returns><see langword="true"/> when the text is an exact amount.</returns>
    private bool TryMinorUnits(string text, out long amountMinor)
    {
        try
        {
            amountMinor = PluginMoney.ToMinorUnits(text, _settings.CurrencyAlpha);
            return true;
        }
        catch (Exception exception) when (exception is FormatException or OverflowException)
        {
            amountMinor = 0;
            return false;
        }
    }

    /// <summary>
    /// Writes an amount the way Skrill asks: decimal text with a dot, and no trailing zeroes on a whole number
    /// (<c>39</c>, not <c>39.00</c>).
    /// </summary>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <returns>The text.</returns>
    private string AmountText(long amountMinor)
    {
        var text = PluginMoney.ToDecimalText(amountMinor, _settings.CurrencyAlpha);
        var dot = text.IndexOf('.');
        return dot >= 0 && text.AsSpan(dot + 1).IndexOfAnyExcept('0') < 0 ? text[..dot] : text;
    }

    /// <summary>
    /// Checks that the currency the host names, when it names one (host 3.19.0 and later), is the account currency: this
    /// plugin charges and refunds in no other, so an amount in another currency's minor units never reaches Skrill.
    /// </summary>
    /// <param name="currencyNumeric">The ISO 4217 numeric code the host sent, or <see langword="null"/> from an older host.</param>
    /// <param name="parameterName">The parameter named in the failure.</param>
    /// <exception cref="ArgumentException">The currency is not the account currency.</exception>
    private void EnsureAccountCurrency(string? currencyNumeric, string parameterName)
    {
        if (currencyNumeric is not null && !AcceptsCurrency(currencyNumeric))
        {
            throw new ArgumentException("The currency is not the one this Skrill account charges.", parameterName);
        }
    }

    /// <summary>Checks an order number is usable as Skrill's <c>transaction_id</c>.</summary>
    /// <param name="orderNumber">The order number.</param>
    /// <exception cref="ArgumentException">Thrown when it is blank, too long or has a control character.</exception>
    private static void ValidateOrderNumber(string orderNumber)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(orderNumber);
        if (orderNumber.Length > MaxTransactionIdLength || orderNumber.Any(char.IsControl))
        {
            throw new ArgumentException("The order number is not a valid Skrill transaction id.", nameof(orderNumber));
        }
    }

    /// <summary>Checks an address is an absolute https URL without user info within Skrill's length limit.</summary>
    /// <param name="address">The address.</param>
    /// <param name="maxLength">Skrill's limit for the field.</param>
    /// <param name="name">The parameter the address came from.</param>
    /// <returns>The address.</returns>
    /// <exception cref="ArgumentException">Thrown when the address is not acceptable.</exception>
    private static string RequireAddress(string address, int maxLength, string name)
    {
        if (string.IsNullOrWhiteSpace(address)
            || address.Length > maxLength
            || !Uri.TryCreate(address, UriKind.Absolute, out var uri)
            || uri.UserInfo.Length > 0
            || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("The address is not an absolute https URL within Skrill's length limit.", name);
        }

        return address;
    }

    /// <summary>Normalises a language to the two upper-case letters Skrill expects.</summary>
    /// <param name="language">The host's language, such as <c>en</c> or <c>en-US</c>.</param>
    /// <returns>The code, or <see langword="null"/> to let Skrill choose.</returns>
    private static string? Language(string? language)
    {
        const int CodeLength = 2;
        if (language is null || language.Length < CodeLength)
        {
            return null;
        }

        var code = language[..CodeLength];
        return code.All(char.IsAsciiLetter) ? code.ToUpper(CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Shortens a text to a limit.</summary>
    /// <param name="text">The text.</param>
    /// <param name="maxLength">The limit.</param>
    /// <returns>The text, at most <paramref name="maxLength"/> characters.</returns>
    private static string Truncate(string text, int maxLength)
    {
        return text.Length <= maxLength ? text : text[..maxLength];
    }
}
