using System.Xml;

namespace Innovayse.Hostpanel.Plugins.Skrill.Api;

/// <summary>
/// Reads the small XML documents the refund interface answers (<c>&lt;response&gt;</c> with flat children, or
/// <c>&lt;response&gt;&lt;error&gt;&lt;error_msg&gt;</c>). DTDs and external entities are refused.
/// </summary>
internal static class SkrillXml
{
    /// <summary>The name of the error wrapper element.</summary>
    private const string ErrorElement = "error";

    /// <summary>The name of the element that holds the error code.</summary>
    private const string ErrorMessageElement = "error_msg";

    /// <summary>The largest document read, in characters.</summary>
    private const long MaxCharacters = 64 * 1024;

    /// <summary>Reads the flat child elements of the root and the error code, if any.</summary>
    /// <param name="xml">The document.</param>
    /// <returns>The element values by name (first one wins) and the error code, or <see langword="null"/> without one.</returns>
    /// <exception cref="SkrillApiException">Thrown when the document is not well formed.</exception>
    public static (IReadOnlyDictionary<string, string> Values, string? Error) Read(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxCharacters,
            IgnoreComments = true,
            IgnoreWhitespace = true,
        };

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        string? error = null;
        try
        {
            using var text = new StringReader(xml);
            using var reader = XmlReader.Create(text, settings);
            reader.MoveToContent();
            var rootDepth = reader.Depth;
            reader.Read();
            while (!reader.EOF)
            {
                // ReadElementContentAsString moves past the element it reads, so only the other branch calls Read.
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == ErrorMessageElement)
                {
                    var code = reader.ReadElementContentAsString().Trim();
                    error ??= code;
                }
                else if (reader.NodeType == XmlNodeType.Element
                    && reader.Depth == rootDepth + 1
                    && reader.LocalName != ErrorElement)
                {
                    var name = reader.LocalName;
                    var value = reader.ReadElementContentAsString().Trim();
                    values.TryAdd(name, value);
                }
                else
                {
                    reader.Read();
                }
            }
        }
        catch (XmlException)
        {
            throw new SkrillApiException("Skrill answered with a document that is not well formed XML.");
        }

        return (values, error);
    }
}
