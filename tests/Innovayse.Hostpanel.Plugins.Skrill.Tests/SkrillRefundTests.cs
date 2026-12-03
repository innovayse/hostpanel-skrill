using System.Net;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Skrill.Api;
using Innovayse.Hostpanel.Plugins.Skrill.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Skrill.Tests;

public sealed class SkrillRefundTests : IAsyncLifetime
{
    private StubHttpServer _server = null!;

    public async Task InitializeAsync() => _server = await StubHttpServer.StartAsync();

    public async Task DisposeAsync() => await _server.DisposeAsync();

    private static RefundInstruction Partial(string refundId = "refund-1") =>
        new(SkrillFixtures.OrderNumber, 500, refundId, 0);

    [Fact]
    public async Task A_partial_refund_prepares_then_executes_and_answers_skrills_id()
    {
        _server.Enqueue(SkrillFixtures.PrepareAnswer, "text/xml");
        _server.Enqueue(SkrillFixtures.RefundAnswer("2"), "text/xml");
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var reference = await plugin.RefundAsync(Partial(), CancellationToken.None);

        reference.Should().Be("381526883");
        var prepare = WebUtility.UrlDecode(_server.Requests[0].Body);
        prepare.Should().Contain("action=prepare").And.EndWith("amount=5");
        prepare.Should().Contain("transaction_id=" + SkrillFixtures.OrderNumber).And.NotContain("test-api-password");
        WebUtility.UrlDecode(_server.Requests[1].Body).Should().Contain("action=refund")
            .And.Contain("sid=d831e9072e8b89c57a3654ddf5fcb907");
    }

    [Fact]
    public async Task A_retried_refund_id_is_not_sent_twice()
    {
        _server.Enqueue(SkrillFixtures.PrepareAnswer, "text/xml");
        _server.Enqueue(SkrillFixtures.RefundAnswer("2"), "text/xml");
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var first = await plugin.RefundAsync(Partial(), CancellationToken.None);
        var second = await plugin.RefundAsync(Partial(), CancellationToken.None);

        second.Should().Be(first);
        _server.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_refund_whose_outcome_is_unknown_is_not_sent_again()
    {
        _server.Enqueue(SkrillFixtures.PrepareAnswer, "text/xml");
        _server.Enqueue(new StubReply(HttpStatusCode.BadGateway, "<html>bad gateway</html>"));
        var store = new InMemoryPluginStore();
        var plugin = SkrillFixtures.CreatePlugin(_server, store);

        var first = () => plugin.RefundAsync(Partial(), CancellationToken.None);
        await first.Should().ThrowAsync<SkrillApiException>();
        var retry = () => plugin.RefundAsync(Partial(), CancellationToken.None);

        await retry.Should().ThrowAsync<InvalidOperationException>();
        _server.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_refused_prepare_moves_no_money_and_may_be_retried()
    {
        _server.Enqueue(SkrillFixtures.ErrorAnswer("CANNOT_LOGIN"), "text/xml");
        _server.Enqueue(SkrillFixtures.PrepareAnswer, "text/xml");
        _server.Enqueue(SkrillFixtures.RefundAnswer("2"), "text/xml");
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var first = () => plugin.RefundAsync(Partial(), CancellationToken.None);
        (await first.Should().ThrowAsync<SkrillApiException>()).Which.Message.Should().Contain("CANNOT_LOGIN");

        var reference = await plugin.RefundAsync(Partial(), CancellationToken.None);
        reference.Should().Be("381526883");
    }

    [Fact]
    public async Task A_declined_refund_throws_with_the_documented_code_only()
    {
        _server.Enqueue(SkrillFixtures.PrepareAnswer, "text/xml");
        _server.Enqueue(
            "<response><status>-2</status><error><error_msg>BALANCE_NOT_ENOUGH</error_msg></error></response>",
            "text/xml");
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var act = () => plugin.RefundAsync(Partial(), CancellationToken.None);

        (await act.Should().ThrowAsync<SkrillApiException>()).Which.Message.Should().Contain("BALANCE_NOT_ENOUGH");
    }

    [Fact]
    public async Task An_xml_answer_with_a_dtd_is_refused()
    {
        _server.Enqueue("<!DOCTYPE r [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><response><sid>&x;</sid></response>", "text/xml");
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var act = () => plugin.RefundAsync(Partial(), CancellationToken.None);

        await act.Should().ThrowAsync<SkrillApiException>();
    }

    [Fact]
    public async Task A_cancelled_prepare_releases_the_claim_so_a_retry_may_send()
    {
        _server.Enqueue(SkrillFixtures.PrepareAnswer, "text/xml");
        _server.Enqueue(SkrillFixtures.RefundAnswer("2"), "text/xml");
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var first = () => plugin.RefundAsync(Partial(), cancelled.Token);
        await first.Should().ThrowAsync<OperationCanceledException>();
        var reference = await plugin.RefundAsync(Partial(), CancellationToken.None);

        reference.Should().Be("381526883");
    }

    [Fact]
    public async Task A_refund_amount_with_cents_is_sent_as_decimal_text()
    {
        _server.Enqueue(SkrillFixtures.PrepareAnswer, "text/xml");
        _server.Enqueue(SkrillFixtures.RefundAnswer("2"), "text/xml");
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        await plugin.RefundAsync(new RefundInstruction(SkrillFixtures.OrderNumber, 1250, "refund-2", 0), CancellationToken.None);

        WebUtility.UrlDecode(_server.Requests[0].Body).Should().EndWith("amount=12.50");
    }

    [Fact]
    public async Task A_refund_in_another_currency_is_refused_before_skrill_is_called()
    {
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var refund = () => plugin.RefundAsync(Partial() with { Currency = "840" }, CancellationToken.None);

        await refund.Should().ThrowAsync<ArgumentException>();
        _server.Requests.Should().BeEmpty();
    }
}
