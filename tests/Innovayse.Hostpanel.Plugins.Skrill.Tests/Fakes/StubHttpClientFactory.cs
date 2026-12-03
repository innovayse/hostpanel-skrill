namespace Innovayse.Hostpanel.Plugins.Skrill.Tests.Fakes;

/// <summary>Gives out clients that, like the host's, never follow redirects, and records the names asked for.</summary>
public sealed class StubHttpClientFactory : IHttpClientFactory
{
    /// <summary>The client names asked for.</summary>
    private readonly List<string> _names = [];

    /// <summary>Gets the client names asked for.</summary>
    public IReadOnlyList<string> Names => _names;

    /// <inheritdoc />
    public HttpClient CreateClient(string name)
    {
        _names.Add(name);
        return new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false });
    }
}
