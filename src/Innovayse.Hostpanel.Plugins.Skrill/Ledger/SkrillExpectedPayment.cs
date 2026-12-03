namespace Innovayse.Hostpanel.Plugins.Skrill.Ledger;

/// <summary>What the plugin asked Skrill to collect for one order, recorded when the session was created.</summary>
/// <param name="AmountMinor">The invoice amount in minor units.</param>
/// <param name="CurrencyAlpha">The upper-case ISO 4217 alphabetic code.</param>
internal sealed record SkrillExpectedPayment(long AmountMinor, string CurrencyAlpha);
