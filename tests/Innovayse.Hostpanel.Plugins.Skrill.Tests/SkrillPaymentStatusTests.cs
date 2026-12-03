using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Skrill.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Skrill.Tests;

public sealed class SkrillPaymentStatusTests : IAsyncLifetime
{
    private StubHttpServer _server = null!;

    public async Task InitializeAsync() => _server = await StubHttpServer.StartAsync();

    public async Task DisposeAsync() => await _server.DisposeAsync();

    [Fact]
    public async Task A_processed_payment_is_paid_with_its_amount_and_currency()
    {
        _server.Enqueue(SkrillFixtures.StatusAnswer("2"));
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var status = await plugin.GetStatusAsync(SkrillFixtures.OrderNumber, CancellationToken.None);

        status.State.Should().Be(GatewayPaymentState.Paid);
        status.TransactionId.Should().Be("101149910");
        status.AmountMinor.Should().Be(SkrillFixtures.AmountMinor);
        status.Currency.Should().Be(SkrillFixtures.EuroNumeric);
        WebUtility.UrlDecode(_server.Requests.Single().Body).Should().Contain("action=status_trn")
            .And.NotContain("test-api-password");
    }

    [Theory]
    [InlineData("-2", GatewayPaymentState.Declined)]
    [InlineData("-1", GatewayPaymentState.Declined)]
    [InlineData("-3", GatewayPaymentState.Declined)]
    [InlineData("0", GatewayPaymentState.Pending)]
    [InlineData("7", GatewayPaymentState.Pending)]
    public async Task Maps_failed_cancelled_chargeback_pending_and_unknown(string code, GatewayPaymentState expected)
    {
        _server.Enqueue(SkrillFixtures.StatusAnswer(code));
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var status = await plugin.GetStatusAsync(SkrillFixtures.OrderNumber, CancellationToken.None);

        status.State.Should().Be(expected);
        status.RawStatus.Should().Be(code);
    }

    [Fact]
    public async Task An_unknown_transaction_is_pending()
    {
        _server.Enqueue(new StubReply(HttpStatusCode.Forbidden, "403\tTransaction not found: INV-2026-0042"));
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var status = await plugin.GetStatusAsync(SkrillFixtures.OrderNumber, CancellationToken.None);

        status.State.Should().Be(GatewayPaymentState.Pending);
    }

    [Fact]
    public async Task Unreachable_skrill_is_never_paid()
    {
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());
        await _server.DisposeAsync();
        _server = await StubHttpServer.StartAsync();

        var status = await plugin.GetStatusAsync(SkrillFixtures.OrderNumber, CancellationToken.None);

        status.State.Should().Be(GatewayPaymentState.Pending);
    }

    [Fact]
    public async Task A_refused_query_is_never_paid()
    {
        _server.Enqueue(new StubReply(HttpStatusCode.Unauthorized, "401\tCannot login"));
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var status = await plugin.GetStatusAsync(SkrillFixtures.OrderNumber, CancellationToken.None);

        status.State.Should().Be(GatewayPaymentState.Pending);
    }

    [Fact]
    public async Task A_processed_answer_for_another_order_is_not_paid()
    {
        _server.Enqueue(SkrillFixtures.StatusAnswer("2", transactionId: "INV-OTHER"));
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var status = await plugin.GetStatusAsync(SkrillFixtures.OrderNumber, CancellationToken.None);

        status.State.Should().Be(GatewayPaymentState.Pending);
    }

    [Fact]
    public async Task A_processed_answer_for_another_amount_than_the_order_is_not_paid()
    {
        _server.Enqueue("d831e9072e8b89c57a3654ddf5fcb907");
        _server.Enqueue(SkrillFixtures.StatusAnswer("2", amount: "1.70"));
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());
        await plugin.CreatePaymentAsync(SkrillFixtures.Instruction(), CancellationToken.None);

        var status = await plugin.GetStatusAsync(SkrillFixtures.OrderNumber, CancellationToken.None);

        status.State.Should().Be(GatewayPaymentState.Pending);
    }

    [Fact]
    public async Task A_processed_answer_with_an_unreadable_amount_is_not_paid()
    {
        _server.Enqueue(SkrillFixtures.StatusAnswer("2", amount: "2.346996"));
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var status = await plugin.GetStatusAsync(SkrillFixtures.OrderNumber, CancellationToken.None);

        status.State.Should().Be(GatewayPaymentState.Pending);
    }
}
