namespace Innovayse.Hostpanel.Plugins.Skrill.Tests.Support;

/// <summary>A request <see cref="StubHttpServer"/> received.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="PathAndQuery">The path and query string.</param>
/// <param name="Body">The body as text.</param>
public sealed record RecordedCall(string Method, string PathAndQuery, string Body);
