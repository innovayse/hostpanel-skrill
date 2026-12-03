namespace Innovayse.Hostpanel.Plugins.Skrill.Callbacks;

/// <summary>The problem codes the status callback answers. None of them echoes anything from the request.</summary>
internal static class SkrillNotificationCodes
{
    /// <summary>The route or method is not the declared status callback.</summary>
    public const string RouteUnknown = "SKRILL_ROUTE_UNKNOWN";

    /// <summary>The body is not a readable form or misses a required field.</summary>
    public const string Malformed = "SKRILL_NOTIFICATION_MALFORMED";

    /// <summary>The signature does not verify with the configured secret word.</summary>
    public const string SignatureInvalid = "SKRILL_SIGNATURE_INVALID";

    /// <summary>The notification names another merchant account.</summary>
    public const string MerchantMismatch = "SKRILL_MERCHANT_MISMATCH";

    /// <summary>The notification names an order this plugin did not create.</summary>
    public const string OrderUnknown = "SKRILL_ORDER_UNKNOWN";

    /// <summary>The amount or currency differs from what the order should collect.</summary>
    public const string AmountMismatch = "SKRILL_AMOUNT_MISMATCH";
}
