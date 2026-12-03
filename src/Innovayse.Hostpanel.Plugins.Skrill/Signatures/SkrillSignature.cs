using System.Security.Cryptography;
using System.Text;
using Innovayse.Hostpanel.Plugins.Skrill.Enums;

namespace Innovayse.Hostpanel.Plugins.Skrill.Signatures;

/// <summary>
/// Recomputes the signature of a Skrill status notification and compares it in constant time.
/// </summary>
/// <remarks>
/// Appendix D of the Quick Checkout guide (https://docs.paysafe.com/docs/digital-wallets/quick-checkout/md5) defines
/// <c>md5sig</c> as the upper-case hex MD5 of <c>merchant_id + transaction_id + UPPER(MD5(secret word)) + mb_amount +
/// mb_currency + status</c>, with the values exactly as posted and no separator. Appendix E says <c>sha2sig</c> is
/// "constructed in the same way" with SHA-256; the plugin therefore keeps the inner MD5 of the secret word for it, which
/// is not spelled out by the vendor and is listed as unverified in the README.
/// </remarks>
internal static class SkrillSignature
{
    /// <summary>Computes the expected signature of a notification as upper-case hex.</summary>
    /// <param name="kind">The signature to compute.</param>
    /// <param name="secretWord">The merchant's secret word.</param>
    /// <param name="fields">The signed fields, exactly as Skrill posted them.</param>
    /// <returns>The upper-case hex digest.</returns>
    public static string Compute(SkrillSignatureKind kind, string secretWord, SkrillSignedFields fields)
    {
        ArgumentNullException.ThrowIfNull(secretWord);
        ArgumentNullException.ThrowIfNull(fields);

        var secretHash = Convert.ToHexString(MD5.HashData(Encoding.ASCII.GetBytes(secretWord)));
        var text = string.Concat(
            fields.MerchantId,
            fields.TransactionId,
            secretHash,
            fields.MbAmount,
            fields.MbCurrency,
            fields.Status);
        var bytes = Encoding.UTF8.GetBytes(text);
        var digest = kind switch
        {
            SkrillSignatureKind.Md5 => MD5.HashData(bytes),
            SkrillSignatureKind.Sha256 => SHA256.HashData(bytes),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The signature kind is not defined."),
        };

        return Convert.ToHexString(digest);
    }

    /// <summary>Checks a posted signature against the expected one in constant time, ignoring the case of the hex.</summary>
    /// <param name="kind">The signature to check.</param>
    /// <param name="secretWord">The merchant's secret word.</param>
    /// <param name="fields">The signed fields, exactly as Skrill posted them.</param>
    /// <param name="posted">The posted <c>md5sig</c> or <c>sha2sig</c>.</param>
    /// <returns><see langword="true"/> only when the posted signature matches.</returns>
    public static bool Verify(SkrillSignatureKind kind, string secretWord, SkrillSignedFields fields, string? posted)
    {
        if (string.IsNullOrEmpty(posted))
        {
            return false;
        }

        var expected = Encoding.ASCII.GetBytes(Compute(kind, secretWord, fields));
        var actual = Encoding.ASCII.GetBytes(posted.ToUpperInvariant());

        // FixedTimeEquals returns false for different lengths without comparing content.
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}
