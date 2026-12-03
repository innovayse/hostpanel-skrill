using System.Text;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Skrill.Enums;
using Innovayse.Hostpanel.Plugins.Skrill.Tests.Fakes;
using Innovayse.Hostpanel.Plugins.Skrill.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Skrill.Tests;

public sealed class SkrillStatusCallbackTests : IAsyncLifetime
{
    private StubHttpServer _server = null!;

    private readonly InMemoryPluginStore _store = new();

    private readonly RecordingPaymentHost _host = new();

    public async Task InitializeAsync()
    {
        _server = await StubHttpServer.StartAsync();
        _server.Enqueue("d831e9072e8b89c57a3654ddf5fcb907");
    }

    public async Task DisposeAsync() => await _server.DisposeAsync();

    private async Task<SkrillPaymentPlugin> PluginWithOrderAsync(SkrillSignatureKind kind = SkrillSignatureKind.Md5)
    {
        var plugin = SkrillFixtures.CreatePlugin(_server, _store, kind);
        await plugin.CreatePaymentAsync(SkrillFixtures.Instruction(), CancellationToken.None);
        return plugin;
    }

    [Fact]
    public async Task A_verified_notification_asks_the_host_to_read_the_order()
    {
        var plugin = await PluginWithOrderAsync();

        var reply = await plugin.HandleAsync(
            SkrillFixtures.Callback(SkrillFixtures.Notification(), _host, _store), CancellationToken.None);

        reply.Kind.Should().Be(PluginReplyKind.Raw);
        reply.Status.Should().Be(200);
        Encoding.ASCII.GetString(reply.RawBody.Span).Should().Be("OK");
        _host.Reads.Should().Equal(SkrillFixtures.OrderNumber);
    }

    [Fact]
    public async Task A_sha2_signed_notification_verifies_when_configured()
    {
        var plugin = await PluginWithOrderAsync(SkrillSignatureKind.Sha256);

        var reply = await plugin.HandleAsync(
            SkrillFixtures.Callback(SkrillFixtures.Notification(kind: SkrillSignatureKind.Sha256), _host, _store),
            CancellationToken.None);

        reply.Status.Should().Be(200);
        _host.Reads.Should().ContainSingle();
    }

    [Fact]
    public async Task A_repeated_notification_is_answered_but_handled_once()
    {
        var plugin = await PluginWithOrderAsync();
        var body = SkrillFixtures.Notification();

        var first = await plugin.HandleAsync(SkrillFixtures.Callback(body, _host, _store), CancellationToken.None);
        var second = await plugin.HandleAsync(SkrillFixtures.Callback(body, _host, _store), CancellationToken.None);

        first.Status.Should().Be(200);
        second.Status.Should().Be(200);
        _host.Reads.Should().ContainSingle();
    }

    [Fact]
    public async Task A_replay_with_another_unsigned_transaction_id_is_still_handled_once()
    {
        var plugin = await PluginWithOrderAsync();
        var body = Encoding.ASCII.GetString(SkrillFixtures.Notification());

        await plugin.HandleAsync(SkrillFixtures.Callback(Encoding.ASCII.GetBytes(body), _host, _store), CancellationToken.None);
        await plugin.HandleAsync(
            SkrillFixtures.Callback(
                Encoding.ASCII.GetBytes(body.Replace("mb_transaction_id=101149910", "mb_transaction_id=999", StringComparison.Ordinal)),
                _host,
                _store),
            CancellationToken.None);

        _host.Reads.Should().ContainSingle();
    }

    [Fact]
    public async Task A_failed_host_read_does_not_swallow_the_retry()
    {
        var plugin = await PluginWithOrderAsync();
        var failing = new FailingOnceHost();
        var body = SkrillFixtures.Notification();

        var first = () => plugin.HandleAsync(SkrillFixtures.Callback(body, failing, _store), CancellationToken.None);
        await first.Should().ThrowAsync<InvalidOperationException>();
        var retry = await plugin.HandleAsync(SkrillFixtures.Callback(body, failing, _store), CancellationToken.None);

        retry.Status.Should().Be(200);
        failing.ReadAttempts.Should().Be(2);
    }

    [Fact]
    public async Task A_notification_for_another_merchant_id_is_refused()
    {
        var plugin = await PluginWithOrderAsync();
        var body = Encoding.ASCII.GetString(SkrillFixtures.Notification()).Replace(
            "merchant_id=" + SkrillFixtures.MerchantId, "merchant_id=1", StringComparison.Ordinal);

        var reply = await plugin.HandleAsync(
            SkrillFixtures.Callback(Encoding.ASCII.GetBytes(body), _host, _store), CancellationToken.None);

        reply.Status.Should().Be(403);
        _host.Reads.Should().BeEmpty();
    }

    /// <summary>A host whose first order read fails and later ones succeed.</summary>
    private sealed class FailingOnceHost : RecordingPaymentHost
    {
        /// <summary>Gets how many reads were requested.</summary>
        public int ReadAttempts { get; private set; }

        /// <inheritdoc />
        public override Task RequestOrderReadAsync(string gatewayOrderId, CancellationToken ct)
        {
            ReadAttempts++;
            return ReadAttempts == 1 ? throw new InvalidOperationException("host down") : Task.CompletedTask;
        }
    }

    [Fact]
    public async Task A_notification_with_a_wrong_signature_is_refused()
    {
        var plugin = await PluginWithOrderAsync();

        var reply = await plugin.HandleAsync(
            SkrillFixtures.Callback(SkrillFixtures.Notification(secretWord: "forged"), _host, _store),
            CancellationToken.None);

        reply.Kind.Should().Be(PluginReplyKind.Problem);
        reply.Status.Should().Be(403);
        reply.Detail.Should().BeNull();
        _host.Reads.Should().BeEmpty();
    }

    [Fact]
    public async Task A_notification_for_an_unknown_reference_is_refused()
    {
        var plugin = await PluginWithOrderAsync();

        var reply = await plugin.HandleAsync(
            SkrillFixtures.Callback(SkrillFixtures.Notification(transactionId: "INV-NOT-OURS"), _host, _store),
            CancellationToken.None);

        reply.Status.Should().Be(400);
        reply.Code.Should().Be("SKRILL_ORDER_UNKNOWN");
        _host.Reads.Should().BeEmpty();
    }

    [Fact]
    public async Task A_notification_for_another_amount_is_refused()
    {
        var plugin = await PluginWithOrderAsync();

        var reply = await plugin.HandleAsync(
            SkrillFixtures.Callback(SkrillFixtures.Notification(amount: "1"), _host, _store), CancellationToken.None);

        reply.Code.Should().Be("SKRILL_AMOUNT_MISMATCH");
        _host.Reads.Should().BeEmpty();
    }

    [Fact]
    public async Task A_body_with_a_repeated_field_is_refused()
    {
        var plugin = await PluginWithOrderAsync();
        var body = Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(SkrillFixtures.Notification()) + "&status=2");

        var reply = await plugin.HandleAsync(SkrillFixtures.Callback(body, _host, _store), CancellationToken.None);

        reply.Code.Should().Be("SKRILL_NOTIFICATION_MALFORMED");
        _host.Reads.Should().BeEmpty();
    }
}
