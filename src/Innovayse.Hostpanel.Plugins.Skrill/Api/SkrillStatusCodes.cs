using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Skrill.Enums;

namespace Innovayse.Hostpanel.Plugins.Skrill.Api;

/// <summary>Reads Skrill's status codes and maps them to the host's payment state.</summary>
internal static class SkrillStatusCodes
{
    /// <summary>Reads the <c>status</c> field Skrill sends.</summary>
    /// <param name="value">The field value.</param>
    /// <returns>The status, <see cref="SkrillTransactionStatus.Unknown"/> for anything not documented.</returns>
    public static SkrillTransactionStatus Parse(string? value)
    {
        return value switch
        {
            "2" => SkrillTransactionStatus.Processed,
            "0" => SkrillTransactionStatus.Pending,
            "-1" => SkrillTransactionStatus.Cancelled,
            "-2" => SkrillTransactionStatus.Failed,
            "-3" => SkrillTransactionStatus.Chargeback,
            _ => SkrillTransactionStatus.Unknown,
        };
    }

    /// <summary>
    /// Maps a Skrill status to the host's state. Only <see cref="SkrillTransactionStatus.Processed"/> is paid; an unknown
    /// code stays pending so it is never taken as paid. A chargeback reverses the funds, so it is not paid either.
    /// </summary>
    /// <param name="status">The Skrill status.</param>
    /// <returns>The host's payment state.</returns>
    public static GatewayPaymentState ToState(SkrillTransactionStatus status)
    {
        return status switch
        {
            SkrillTransactionStatus.Processed => GatewayPaymentState.Paid,
            SkrillTransactionStatus.Cancelled or SkrillTransactionStatus.Failed or SkrillTransactionStatus.Chargeback
                => GatewayPaymentState.Declined,
            _ => GatewayPaymentState.Pending,
        };
    }
}
