using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Skrill.Api;
using Innovayse.Hostpanel.Plugins.Skrill.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Skrill.Tests;

public sealed class SkrillPaymentSessionTests : IAsyncLifetime
{
    private StubHttpServer _server = null!;

    public async Task InitializeAsync() => _server = await StubHttpServer.StartAsync();

    public async Task DisposeAsync() => await _server.DisposeAsync();

    [Fact]
    public async Task Creates_a_quick_checkout_session_and_redirects_to_it()
    {
        _server.Enqueue("d831e9072e8b89c57a3654ddf5fcb907");
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var session = await plugin.CreatePaymentAsync(SkrillFixtures.Instruction(), CancellationToken.None);

        session.GatewayOrderId.Should().Be(SkrillFixtures.OrderNumber);
        session.Kind.Should().Be(PaymentSessionKind.Redirect);
        session.RedirectUrl.Should().EndWith("pay/?sid=d831e9072e8b89c57a3654ddf5fcb907");

        var form = WebUtility.UrlDecode(_server.Requests.Single().Body);
        form.Should().Contain("prepare_only=1")
            .And.Contain("pay_to_email=" + SkrillFixtures.MerchantEmail)
            .And.Contain("transaction_id=" + SkrillFixtures.OrderNumber)
            .And.Contain("amount=17&")
            .And.Contain("currency=EUR")
            .And.Contain("status_url=https://portal.example.com/api/plugins/skrill/callback/status")
            .And.Contain("language=EN");
        form.Should().NotContain("testword").And.NotContain("test-api-password");
    }

    [Fact]
    public async Task A_retried_session_uses_the_same_order_reference()
    {
        _server.Enqueue("aaaa1111");
        _server.Enqueue("bbbb2222");
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var first = await plugin.CreatePaymentAsync(SkrillFixtures.Instruction(), CancellationToken.None);
        var second = await plugin.CreatePaymentAsync(SkrillFixtures.Instruction(), CancellationToken.None);

        first.GatewayOrderId.Should().Be(second.GatewayOrderId);
        _server.Requests.Should().AllSatisfy(call =>
            WebUtility.UrlDecode(call.Body).Should().Contain("transaction_id=" + SkrillFixtures.OrderNumber));
    }

    [Fact]
    public async Task An_answer_that_is_not_a_session_id_fails_the_session()
    {
        _server.Enqueue(new StubReply(HttpStatusCode.BadRequest, "{\"code\":\"BAD_REQUEST\",\"message\":\"x\"}"));
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var act = () => plugin.CreatePaymentAsync(SkrillFixtures.Instruction(), CancellationToken.None);

        (await act.Should().ThrowAsync<SkrillApiException>()).Which.Message.Should().NotContain("BAD_REQUEST");
    }

    [Theory]
    [InlineData("978", true)]
    [InlineData("840", false)]
    [InlineData("051", false)]
    public void Accepts_only_the_configured_supported_currency(string numeric, bool accepted)
    {
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        plugin.AcceptsCurrency(numeric).Should().Be(accepted);
        plugin.CurrencyCode.Should().Be(SkrillFixtures.EuroNumeric);
    }

    [Fact]
    public async Task A_payment_in_another_currency_is_refused_before_skrill_is_called()
    {
        var plugin = SkrillFixtures.CreatePlugin(_server, new InMemoryPluginStore());

        var create = () => plugin.CreatePaymentAsync(SkrillFixtures.Instruction() with { Currency = "840" }, CancellationToken.None);

        await create.Should().ThrowAsync<ArgumentException>();
        _server.Requests.Should().BeEmpty();
    }
}
