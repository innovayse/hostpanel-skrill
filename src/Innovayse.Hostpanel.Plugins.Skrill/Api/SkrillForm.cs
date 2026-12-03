using System.Net;

namespace Innovayse.Hostpanel.Plugins.Skrill.Api;

/// <summary>
/// Parses an <c>application/x-www-form-urlencoded</c> text from Skrill (a status notification body or a Merchant Query
/// Interface answer) under fixed limits. A name that appears twice makes the whole form unreadable, because which value
/// counts would otherwise depend on the reader.
/// </summary>
internal static class SkrillForm
{
    /// <summary>The most fields a form may carry.</summary>
    public const int MaxFields = 64;

    /// <summary>The longest field name accepted.</summary>
    public const int MaxNameLength = 64;

    /// <summary>The longest decoded field value accepted.</summary>
    public const int MaxValueLength = 1024;

    /// <summary>Parses a form.</summary>
    /// <param name="text">The encoded form.</param>
    /// <param name="fields">The decoded fields, names compared ordinally.</param>
    /// <returns><see langword="true"/> when the text is a well formed form within the limits.</returns>
    public static bool TryParse(string text, out IReadOnlyDictionary<string, string> fields)
    {
        ArgumentNullException.ThrowIfNull(text);
        var parsed = new Dictionary<string, string>(StringComparer.Ordinal);
        fields = parsed;

        foreach (var pair in text.Trim().Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            if (parsed.Count == MaxFields)
            {
                return false;
            }

            var equals = pair.IndexOf('=');
            var name = WebUtility.UrlDecode(equals < 0 ? pair : pair[..equals]);
            var value = equals < 0 ? string.Empty : WebUtility.UrlDecode(pair[(equals + 1)..]);
            if (name.Length is 0 or > MaxNameLength
                || value.Length > MaxValueLength
                || name.Any(char.IsControl)
                || value.Any(char.IsControl)
                || !parsed.TryAdd(name, value))
            {
                return false;
            }
        }

        return true;
    }
}
