namespace Innovayse.Hostpanel.Plugins.Skrill.Api;

/// <summary>
/// Skrill refused a request or answered in a shape the plugin cannot trust. The message is fixed text plus, at most, a
/// documented Skrill error code; it never carries a credential, an address, a payer detail or a response body.
/// </summary>
internal sealed class SkrillApiException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="SkrillApiException"/> class.</summary>
    /// <param name="message">A fixed description without secrets.</param>
    public SkrillApiException(string message)
        : base(message)
    {
    }
}
