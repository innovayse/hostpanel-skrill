namespace Innovayse.Hostpanel.Plugins.Skrill.Enums;

/// <summary>What the ledger knows about a refund id when a refund call starts.</summary>
internal enum SkrillRefundClaimState
{
    /// <summary>The id is new and this call now owns it: send the refund.</summary>
    Claimed = 1,

    /// <summary>A refund with this id already completed: answer its reference, send nothing.</summary>
    Completed = 2,

    /// <summary>An earlier attempt reached Skrill with an unknown outcome: send nothing until an operator reconciles.</summary>
    Unresolved = 3,
}
