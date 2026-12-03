using Innovayse.Hostpanel.Plugins.Skrill.Enums;

namespace Innovayse.Hostpanel.Plugins.Skrill.Ledger;

/// <summary>The ledger's answer when a refund call claims its refund id.</summary>
/// <param name="State">Whether the call may send the refund.</param>
/// <param name="Reference">Skrill's refund id when <see cref="SkrillRefundClaimState.Completed"/>, otherwise <see langword="null"/>.</param>
internal sealed record SkrillRefundClaim(SkrillRefundClaimState State, string? Reference);
