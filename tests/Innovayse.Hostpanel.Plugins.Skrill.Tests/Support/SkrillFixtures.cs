using System.Net;
using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Host;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Skrill.Api;
using Innovayse.Hostpanel.Plugins.Skrill.Enums;
using Innovayse.Hostpanel.Plugins.Skrill.Signatures;
using Innovayse.Hostpanel.Plugins.Skrill.Tests.Fakes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Innovayse.Hostpanel.Plugins.Skrill.Tests.Support;

/// <summary>
/// Settings, plugin construction and reply bodies. The bodies follow the shapes in Skrill's documentation:
/// status_trn "Example 2" (https://docs.paysafe.com/docs/digital-wallets/api-mqi/mqi), the refund XML
/// (https://docs.paysafe.com/docs/digital-wallets/api-mqi/refunds) and the status_url fields
/// (https://docs.paysafe.com/docs/digital-wallets/quick-checkout/introduction), with this test account's values.
/// </summary>
public static class SkrillFixtures
{
    /// <summary>The test merchant e-mail.</summary>
    public const string MerchantEmail = "merchant@host.com";

    /// <summary>A test secret word (not a real credential).</summary>
    public const string SecretWord = "testword";

    /// <summary>The merchant id the documentation's example uses.</summary>
    public const string MerchantId = "9999981";

    /// <summary>The order number of the tests.</summary>
    public const string OrderNumber = "INV-2026-0042";

    /// <summary>The invoice amount: EUR 17.00.</summary>
    public const long AmountMinor = 1700;

    /// <summary>The ISO 4217 numeric code of EUR.</summary>
    public const string EuroNumeric = "978";

    /// <summary>Builds a plugin against a stub server.</summary>
    /// <param name="server">The stub Skrill.</param>
    /// <param name="store">The plugin-wide store.</param>
    /// <param name="signature">The configured signature.</param>
    /// <returns>The plugin.</returns>
    internal static SkrillPaymentPlugin CreatePlugin(
        StubHttpServer server,
        IPluginStore store,
        SkrillSignatureKind signature = SkrillSignatureKind.Md5)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["integration:skrill:merchantEmail"] = MerchantEmail,
                ["integration:skrill:secretWord"] = SecretWord,
                ["integration:skrill:apiPassword"] = "test-api-password",
                ["integration:skrill:currency"] = "EUR",
                ["integration:skrill:merchantId"] = MerchantId,
                ["integration:skrill:signature"] = signature == SkrillSignatureKind.Sha256 ? "sha256" : "md5",
            })
            .Build();

        var endpoints = new SkrillEndpoints(
            new Uri(server.BaseAddress, "pay/"),
            new Uri(server.BaseAddress, "app/query.pl"),
            new Uri(server.BaseAddress, "app/refund.pl"));

        return new SkrillPaymentPlugin(
            configuration,
            new StubHttpClientFactory(),
            store,
            NullLogger<SkrillPaymentPlugin>.Instance,
            endpoints,
            TimeProvider.System);
    }

    /// <summary>A payment instruction for the test order.</summary>
    /// <returns>The instruction.</returns>
    public static PaymentInstruction Instruction()
    {
        return new PaymentInstruction(OrderNumber, AmountMinor, "https://portal.example.com/pay/return", "Invoice 42", "en")
        {
            CallbackBaseUrl = "https://portal.example.com/api/plugins/skrill/callback",
        };
    }

    /// <summary>A status_trn answer shaped like the documentation's Example 2.</summary>
    /// <param name="status">The Skrill status code.</param>
    /// <param name="amount">The payment amount text.</param>
    /// <param name="transactionId">The order reference.</param>
    /// <returns>The body.</returns>
    public static string StatusAnswer(string status, string amount = "17", string transactionId = OrderNumber)
    {
        return "200\tOK\n"
            + $"status={status}&Field1=TR234567&md5sig=6AB68D3465F57492B7412ED0EB013621&merchant_id={MerchantId}"
            + $"&pay_to_email={WebUtility.UrlEncode(MerchantEmail)}&mb_amount=17&mb_transaction_id=101149910"
            + $"&currency=EUR&amount={amount}&transaction_id={WebUtility.UrlEncode(transactionId)}"
            + "&pay_from_email=payeremail%40host.bg&mb_currency=EUR&confirmed_by_provider=True";
    }

    /// <summary>The refund prepare answer from the documentation.</summary>
    public const string PrepareAnswer = "<response><sid>d831e9072e8b89c57a3654ddf5fcb907</sid></response>";

    /// <summary>A refund answer shaped like the documentation's example.</summary>
    /// <param name="status">The refund status.</param>
    /// <param name="amount">The refunded amount.</param>
    /// <returns>The body.</returns>
    public static string RefundAnswer(string status, string amount = "5")
    {
        return $"<response><mb_amount>{amount}</mb_amount><mb_currency>EUR</mb_currency>"
            + $"<mb_transaction_id>381526883</mb_transaction_id><status>{status}</status><transaction_id/></response>";
    }

    /// <summary>A refund error answer from the documentation.</summary>
    /// <param name="code">The error code.</param>
    /// <returns>The body.</returns>
    public static string ErrorAnswer(string code)
    {
        return $"<response><error><error_msg>{code}</error_msg></error></response>";
    }

    /// <summary>Builds a signed status_url notification body.</summary>
    /// <param name="status">The status code.</param>
    /// <param name="amount">The payment amount text.</param>
    /// <param name="transactionId">The order reference.</param>
    /// <param name="secretWord">The secret word used to sign (a wrong one makes a forged body).</param>
    /// <param name="kind">The signature to add.</param>
    /// <returns>The body bytes.</returns>
    internal static byte[] Notification(
        string status = "2",
        string amount = "17",
        string transactionId = OrderNumber,
        string secretWord = SecretWord,
        SkrillSignatureKind kind = SkrillSignatureKind.Md5)
    {
        var signed = new SkrillSignedFields(MerchantId, transactionId, "17", "EUR", status);
        var signature = SkrillSignature.Compute(kind, secretWord, signed);
        var name = kind == SkrillSignatureKind.Sha256 ? "sha2sig" : "md5sig";
        var body = $"pay_to_email={WebUtility.UrlEncode(MerchantEmail)}&pay_from_email=payer%40example.com"
            + $"&merchant_id={MerchantId}&customer_id=123&transaction_id={WebUtility.UrlEncode(transactionId)}"
            + $"&mb_transaction_id=101149910&mb_amount=17&mb_currency=EUR&status={status}"
            + $"&{name}={signature}&amount={amount}&currency=EUR&payment_type=WLT";
        return Encoding.ASCII.GetBytes(body);
    }

    /// <summary>Builds the callback call the host makes for a notification.</summary>
    /// <param name="body">The posted body.</param>
    /// <param name="host">The host API.</param>
    /// <param name="store">The plugin-wide store.</param>
    /// <returns>The call.</returns>
    public static PluginCall Callback(byte[] body, IPluginHostApi host, IPluginStore store)
    {
        return new PluginCall
        {
            Area = PluginArea.Callback,
            Method = PluginRouteMethod.Post,
            Route = "/status",
            Language = "en",
            Caller = new PluginCaller { UserRef = "callback" },
            Host = host,
            Store = store,
            Body = body,
            ContentType = "application/x-www-form-urlencoded",
        };
    }
}
