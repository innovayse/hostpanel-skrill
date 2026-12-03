namespace Innovayse.Hostpanel.Plugins.Skrill.Enums;

/// <summary>The transaction status codes Skrill documents for Quick Checkout and the Merchant Query Interface.</summary>
internal enum SkrillTransactionStatus
{
    /// <summary>A status code that is missing or not documented.</summary>
    Unknown = 0,

    /// <summary><c>2</c>: processed, the funds were received.</summary>
    Processed = 1,

    /// <summary><c>0</c>: pending, for example an offline bank transfer.</summary>
    Pending = 2,

    /// <summary><c>-1</c>: cancelled by the payer or automatically after 14 days.</summary>
    Cancelled = 3,

    /// <summary><c>-2</c>: failed, declined by the provider or by Skrill's fraud checks.</summary>
    Failed = 4,

    /// <summary><c>-3</c>: a chargeback of an earlier processed payment.</summary>
    Chargeback = 5,
}
