using System.Collections.Frozen;

namespace Innovayse.Hostpanel.Plugins.Skrill.Configuration;

/// <summary>
/// The currencies Skrill Quick Checkout accepts, as listed in "Appendix A: ISO 4217 Currencies" of the Quick Checkout
/// guide (https://docs.paysafe.com/docs/digital-wallets/quick-checkout/currencies), with their ISO 4217 numeric codes.
/// </summary>
internal static class SkrillCurrencies
{
    /// <summary>The supported alphabetic codes mapped to their ISO 4217 numeric codes.</summary>
    public static readonly FrozenDictionary<string, string> NumericByAlpha = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["AED"] = "784", ["AUD"] = "036", ["BHD"] = "048", ["BRL"] = "986", ["CAD"] = "124", ["CHF"] = "756",
        ["COP"] = "170", ["CZK"] = "203", ["DKK"] = "208", ["EUR"] = "978", ["GBP"] = "826", ["HKD"] = "344",
        ["HUF"] = "348", ["ILS"] = "376", ["INR"] = "356", ["ISK"] = "352", ["JOD"] = "400", ["JPY"] = "392",
        ["KES"] = "404", ["KRW"] = "410", ["KWD"] = "414", ["MAD"] = "504", ["MXN"] = "484", ["MYR"] = "458",
        ["NOK"] = "578", ["NZD"] = "554", ["OMR"] = "512", ["PEN"] = "604", ["PHP"] = "608", ["PLN"] = "985",
        ["QAR"] = "634", ["RON"] = "946", ["RSD"] = "941", ["RUB"] = "643", ["SAR"] = "682", ["SEK"] = "752",
        ["SGD"] = "702", ["THB"] = "764", ["TND"] = "788", ["TRY"] = "949", ["TWD"] = "901", ["USD"] = "840",
        ["ZAR"] = "710",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Finds the numeric code of a supported currency.</summary>
    /// <param name="alpha">The alphabetic code, in any case.</param>
    /// <param name="numeric">The ISO 4217 numeric code when the currency is supported.</param>
    /// <returns><see langword="true"/> when Skrill supports the currency.</returns>
    public static bool TryGetNumeric(string? alpha, out string numeric)
    {
        numeric = string.Empty;
        if (alpha is null || alpha.Length != 3)
        {
            return false;
        }

        if (!NumericByAlpha.TryGetValue(alpha.ToUpperInvariant(), out var found))
        {
            return false;
        }

        numeric = found;
        return true;
    }
}
