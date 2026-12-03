using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.Skrill.Configuration;

namespace Innovayse.Hostpanel.Plugins.Skrill.Api;

/// <summary>
/// Talks to Skrill: Quick Checkout's <c>prepare_only</c> session, the Merchant Query Interface (<c>status_trn</c>) and
/// the two step refund interface. Every call goes through <see cref="PluginHttp"/> (deadline, final host check, bounded
/// read). Credentials travel only in the form body of a POST to the documented Skrill host, never in a query string,
/// and never appear in an exception message.
/// </summary>
internal sealed class SkrillClient
{
    /// <summary>The deadline of one request and of reading its answer.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(15);

    /// <summary>The largest answer body read.</summary>
    private const int MaxAnswerBytes = 64 * 1024;

    /// <summary>The longest session id Skrill documents (<c>sid</c>, 32 characters).</summary>
    private const int MaxSessionIdLength = 32;

    /// <summary>The HTTP status Skrill uses for an unknown transaction on the Merchant Query Interface.</summary>
    private const int TransactionNotFoundStatus = (int)HttpStatusCode.Forbidden;

    /// <summary>The HTTP client the host gave the plugin; it never follows redirects.</summary>
    private readonly HttpClient _client;

    /// <summary>The bounded HTTP helper.</summary>
    private readonly PluginHttp _http;

    /// <summary>The Skrill addresses.</summary>
    private readonly SkrillEndpoints _endpoints;

    /// <summary>The account settings.</summary>
    private readonly SkrillSettings _settings;

    /// <summary>Initializes a new instance of the <see cref="SkrillClient"/> class.</summary>
    /// <param name="client">The HTTP client the host gave the plugin.</param>
    /// <param name="http">The bounded HTTP helper.</param>
    /// <param name="endpoints">The Skrill addresses.</param>
    /// <param name="settings">The account settings.</param>
    public SkrillClient(HttpClient client, PluginHttp http, SkrillEndpoints endpoints, SkrillSettings settings)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(settings);
        _client = client;
        _http = http;
        _endpoints = endpoints;
        _settings = settings;
    }

    /// <summary>Gets the address the payer is sent to for a session.</summary>
    /// <param name="sessionId">The session id from <see cref="PrepareSessionAsync"/>.</param>
    /// <returns>The Quick Checkout address with the session id.</returns>
    public string RedirectAddress(string sessionId)
    {
        return new Uri(_endpoints.Payment, "?sid=" + Uri.EscapeDataString(sessionId)).AbsoluteUri;
    }

    /// <summary>Creates a Quick Checkout session with <c>prepare_only=1</c> and returns its session id.</summary>
    /// <param name="fields">The payment parameters, without <c>prepare_only</c>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The session id (<c>sid</c>).</returns>
    /// <exception cref="SkrillApiException">Thrown when Skrill does not answer a session id.</exception>
    /// <exception cref="PluginHttpException">Thrown when Skrill cannot be reached in time.</exception>
    public async Task<string> PrepareSessionAsync(IReadOnlyList<KeyValuePair<string, string>> fields, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var form = new List<KeyValuePair<string, string>>(fields) { new("prepare_only", "1") };
        var (status, body) = await PostAsync(_endpoints.Payment, form, ct);
        var sessionId = body.Trim();
        if (status != (int)HttpStatusCode.OK || !IsSessionId(sessionId))
        {
            throw new SkrillApiException(
                $"Skrill did not create a payment session (HTTP {status.ToString(CultureInfo.InvariantCulture)}).");
        }

        return sessionId;
    }

    /// <summary>Reads a transaction with the Merchant Query Interface (<c>action=status_trn</c>, by <c>trn_id</c>).</summary>
    /// <param name="transactionId">The plugin's transaction id (the invoice order number).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The transaction fields, or <see langword="null"/> when Skrill knows no such transaction.</returns>
    /// <exception cref="SkrillApiException">Thrown when Skrill refuses the query or answers an unreadable body.</exception>
    /// <exception cref="PluginHttpException">Thrown when Skrill cannot be reached in time.</exception>
    public async Task<IReadOnlyDictionary<string, string>?> QueryStatusAsync(string transactionId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionId);
        List<KeyValuePair<string, string>> form =
        [
            new("action", "status_trn"),
            new("email", _settings.MerchantEmail),
            new("password", PasswordHash()),
            new("trn_id", transactionId),
        ];

        var (status, body) = await PostAsync(_endpoints.Query, form, ct);
        var code = LeadingCode(body) ?? status;
        if (code == TransactionNotFoundStatus)
        {
            return null;
        }

        if (status != (int)HttpStatusCode.OK || code != (int)HttpStatusCode.OK)
        {
            throw new SkrillApiException(
                $"The Skrill status query was refused (code {code.ToString(CultureInfo.InvariantCulture)}).");
        }

        if (!SkrillForm.TryParse(FormPart(body), out var fields) || fields.Count == 0)
        {
            throw new SkrillApiException("The Skrill status query answered a body that is not a form.");
        }

        return fields;
    }

    /// <summary>Prepares a refund (<c>action=prepare</c>) and returns its session id.</summary>
    /// <param name="transactionId">The plugin's transaction id of the payment.</param>
    /// <param name="amountText">The amount to refund as decimal text in the payment currency.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The refund session id (<c>sid</c>).</returns>
    /// <exception cref="SkrillApiException">Thrown when Skrill refuses or answers without a session id.</exception>
    /// <exception cref="PluginHttpException">Thrown when Skrill cannot be reached in time.</exception>
    public async Task<string> PrepareRefundAsync(string transactionId, string amountText, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(amountText);
        List<KeyValuePair<string, string>> form =
        [
            new("action", "prepare"),
            new("email", _settings.MerchantEmail),
            new("password", PasswordHash()),
            new("transaction_id", transactionId),
            new("amount", amountText),
        ];

        var (status, body) = await PostAsync(_endpoints.Refund, form, ct);
        var (values, error) = SkrillXml.Read(body);
        if (error is not null)
        {
            throw new SkrillApiException($"Skrill refused to prepare the refund ({SafeCode(error)}).");
        }

        if (status != (int)HttpStatusCode.OK || !values.TryGetValue("sid", out var sessionId) || !IsSessionId(sessionId))
        {
            throw new SkrillApiException("Skrill did not answer a refund session.");
        }

        return sessionId;
    }

    /// <summary>Executes a prepared refund (<c>action=refund</c>).</summary>
    /// <param name="sessionId">The session id from <see cref="PrepareRefundAsync"/>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Skrill's answer.</returns>
    /// <exception cref="SkrillApiException">Thrown when the answer cannot be read.</exception>
    /// <exception cref="PluginHttpException">Thrown when Skrill cannot be reached in time.</exception>
    public async Task<SkrillRefundAnswer> ExecuteRefundAsync(string sessionId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        List<KeyValuePair<string, string>> form = [new("action", "refund"), new("sid", sessionId)];
        var (status, body) = await PostAsync(_endpoints.Refund, form, ct);
        var (values, error) = SkrillXml.Read(body);
        if (status != (int)HttpStatusCode.OK && error is null)
        {
            throw new SkrillApiException(
                $"The Skrill refund answered HTTP {status.ToString(CultureInfo.InvariantCulture)}.");
        }

        values.TryGetValue("status", out var refundStatus);
        values.TryGetValue("mb_transaction_id", out var refundId);
        return new SkrillRefundAnswer(refundStatus, refundId, error is null ? null : SafeCode(error));
    }

    /// <summary>Keeps an error code only when it has the documented shape (upper-case letters and underscores).</summary>
    /// <param name="code">The code Skrill answered.</param>
    /// <returns>The code, or a fixed placeholder for anything else.</returns>
    internal static string SafeCode(string code)
    {
        const int MaxCodeLength = 40;
        return code.Length is > 0 and <= MaxCodeLength && code.All(character => char.IsAsciiLetterUpper(character) || character == '_')
            ? code
            : "UNRECOGNISED_ERROR";
    }

    /// <summary>Posts a form and reads the answer as text under the deadlines and size limit.</summary>
    /// <param name="address">The documented Skrill address.</param>
    /// <param name="form">The form fields.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The HTTP status and the body.</returns>
    private async Task<(int Status, string Body)> PostAsync(
        Uri address,
        IEnumerable<KeyValuePair<string, string>> form,
        CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, address)
        {
            Content = new FormUrlEncodedContent(form),
        };
        using var response = await _http.SendAsync(_client, request, Deadline, ct);
        PluginHttp.EnsureFinalHost(response, address);
        var bytes = await _http.ReadBoundedAsync(response, MaxAnswerBytes, Deadline, ct);
        return ((int)response.StatusCode, Encoding.UTF8.GetString(bytes));
    }

    /// <summary>The lower-case hex MD5 of the API/MQI password, as the Merchant Query and refund interfaces require.</summary>
    /// <returns>The hash.</returns>
    private string PasswordHash()
    {
        return Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(_settings.ApiPassword))).ToLowerInvariant();
    }

    /// <summary>Whether a text has the shape of a Skrill session id: 1 to 32 ASCII letters or digits.</summary>
    /// <param name="value">The text.</param>
    /// <returns><see langword="true"/> for a session id.</returns>
    private static bool IsSessionId(string value)
    {
        return value.Length is > 0 and <= MaxSessionIdLength && value.All(char.IsAsciiLetterOrDigit);
    }

    /// <summary>
    /// Reads the status code on the first line of a Merchant Query answer (documented as <c>200 OK</c> followed by the
    /// form on the next line).
    /// </summary>
    /// <param name="body">The answer body.</param>
    /// <returns>The code, or <see langword="null"/> when the first line does not start with three digits.</returns>
    private static int? LeadingCode(string body)
    {
        var line = FirstLine(body);
        const int CodeLength = 3;
        if (line.Length < CodeLength || line.AsSpan(0, CodeLength).ContainsAnyExceptInRange('0', '9') || line.Contains('='))
        {
            return null;
        }

        return int.Parse(line.AsSpan(0, CodeLength), NumberStyles.None, CultureInfo.InvariantCulture);
    }

    /// <summary>The form part of a Merchant Query answer: everything after a leading status line.</summary>
    /// <param name="body">The answer body.</param>
    /// <returns>The form text.</returns>
    private static string FormPart(string body)
    {
        var trimmed = body.TrimStart();
        if (LeadingCode(trimmed) is null)
        {
            return trimmed.Trim();
        }

        var lineEnd = trimmed.IndexOf('\n');
        return lineEnd < 0 ? string.Empty : trimmed[(lineEnd + 1)..].Trim();
    }

    /// <summary>The first non-blank line of a text, trimmed.</summary>
    /// <param name="body">The text.</param>
    /// <returns>The line.</returns>
    private static string FirstLine(string body)
    {
        var trimmed = body.TrimStart();
        var lineEnd = trimmed.IndexOf('\n');
        return (lineEnd < 0 ? trimmed : trimmed[..lineEnd]).Trim();
    }
}
