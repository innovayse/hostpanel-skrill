using System.Net;

namespace Innovayse.Hostpanel.Plugins.Skrill.Tests.Support;

/// <summary>A scripted reply of <see cref="StubHttpServer"/>.</summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="Body">The body.</param>
/// <param name="ContentType">The media type.</param>
public sealed record StubReply(HttpStatusCode Status, string Body, string ContentType = "text/plain");
