using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Skrill.Tests.Support;

/// <summary>
/// A real Kestrel server on a random loopback port that replays scripted replies in order and records every request,
/// following the host repository's StubHttpServer fixture. Once the queue is empty the last reply keeps being served.
/// </summary>
public sealed class StubHttpServer : IAsyncDisposable
{
    /// <summary>The running application.</summary>
    private readonly WebApplication _app;

    /// <summary>The replies still to serve.</summary>
    private readonly ConcurrentQueue<StubReply> _replies = new();

    /// <summary>The requests received.</summary>
    private readonly ConcurrentQueue<RecordedCall> _requests = new();

    /// <summary>The reply served when the queue is empty.</summary>
    private StubReply _lastReply = new(HttpStatusCode.NotFound, string.Empty);

    /// <summary>Initializes a new instance of the <see cref="StubHttpServer"/> class.</summary>
    /// <param name="app">The started application.</param>
    /// <param name="baseAddress">The address it listens on.</param>
    private StubHttpServer(WebApplication app, Uri baseAddress)
    {
        _app = app;
        BaseAddress = baseAddress;
    }

    /// <summary>Gets the address the server listens on, with a trailing slash.</summary>
    public Uri BaseAddress { get; }

    /// <summary>Gets the requests received so far, in order.</summary>
    public IReadOnlyList<RecordedCall> Requests => [.. _requests];

    /// <summary>Starts a server on a free loopback port.</summary>
    /// <returns>The running server.</returns>
    public static async Task<StubHttpServer> StartAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        StubHttpServer? server = null;
        app.Run(context => server!.ServeAsync(context));
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        server = new StubHttpServer(app, new Uri(address.TrimEnd('/') + "/"));
        return server;
    }

    /// <summary>Queues a 200 reply.</summary>
    /// <param name="body">The body.</param>
    /// <param name="contentType">The media type.</param>
    public void Enqueue(string body, string contentType = "text/plain")
    {
        _replies.Enqueue(new StubReply(HttpStatusCode.OK, body, contentType));
    }

    /// <summary>Queues a reply.</summary>
    /// <param name="reply">The reply.</param>
    public void Enqueue(StubReply reply)
    {
        _replies.Enqueue(reply);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    /// <summary>Records a request and writes the next reply.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when the reply is written.</returns>
    private async Task ServeAsync(HttpContext context)
    {
        using var reader = new StreamReader(context.Request.Body);
        var body = await reader.ReadToEndAsync();
        _requests.Enqueue(new RecordedCall(
            context.Request.Method, context.Request.Path + context.Request.QueryString.Value, body));

        if (_replies.TryDequeue(out var next))
        {
            _lastReply = next;
        }

        context.Response.StatusCode = (int)_lastReply.Status;
        context.Response.ContentType = _lastReply.ContentType;
        await context.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(_lastReply.Body));
    }
}
