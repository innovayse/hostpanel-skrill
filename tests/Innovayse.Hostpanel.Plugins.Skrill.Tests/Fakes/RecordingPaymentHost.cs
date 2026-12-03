using Hostpanel.Sdk.Plugins.Host;

namespace Innovayse.Hostpanel.Plugins.Skrill.Tests.Fakes;

/// <summary>A host API that records the order reads a callback requests and supports nothing else.</summary>
public class RecordingPaymentHost : IPluginHostPaymentApi
{
    /// <summary>The order ids whose read was requested.</summary>
    private readonly List<string> _reads = [];

    /// <summary>Gets the order ids whose read was requested.</summary>
    public IReadOnlyList<string> Reads => _reads;

    /// <inheritdoc />
    public virtual Task RequestOrderReadAsync(string gatewayOrderId, CancellationToken ct)
    {
        _reads.Add(gatewayOrderId);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<PluginClientProfile?> GetProfileAsync(CancellationToken ct) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<IReadOnlyList<PluginClientService>> ListServicesAsync(CancellationToken ct) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<IReadOnlyList<PluginClientInvoice>> ListInvoicesAsync(CancellationToken ct) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<PluginSshAccess> IssueSshAccessAsync(int serviceId, string label, CancellationToken ct) =>
        throw new NotSupportedException();

    /// <inheritdoc />
    public Task RevokeSshAccessAsync(int serviceId, Guid keyId, CancellationToken ct) => throw new NotSupportedException();
}
