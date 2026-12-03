namespace Innovayse.Hostpanel.Plugins.Skrill.Api;

/// <summary>The Skrill addresses the plugin calls. Production uses <see cref="Production"/>; tests point at a stub server.</summary>
/// <param name="Payment">Quick Checkout: <c>https://pay.skrill.com/</c> (prepare_only session and the payer's redirect).</param>
/// <param name="Query">The Merchant Query Interface: <c>https://www.skrill.com/app/query.pl</c>.</param>
/// <param name="Refund">The refund interface: <c>https://www.skrill.com/app/refund.pl</c>.</param>
internal sealed record SkrillEndpoints(Uri Payment, Uri Query, Uri Refund)
{
    /// <summary>The documented production addresses.</summary>
    public static SkrillEndpoints Production { get; } = new(
        new Uri("https://pay.skrill.com/"),
        new Uri("https://www.skrill.com/app/query.pl"),
        new Uri("https://www.skrill.com/app/refund.pl"));
}
