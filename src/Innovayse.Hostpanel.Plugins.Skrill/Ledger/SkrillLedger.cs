using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Skrill.Enums;

namespace Innovayse.Hostpanel.Plugins.Skrill.Ledger;

/// <summary>
/// The plugin's own records in the host's plugin-wide store: what each order should collect, which refund ids were
/// sent, and which notifications were already handled. Keys hold a SHA-256 prefix of the identifier, so any order
/// number or refund id fits the store's key rules and no identifier is stored as a key.
/// </summary>
internal sealed class SkrillLedger
{
    /// <summary>How long a record lives; the store's maximum.</summary>
    private static readonly TimeSpan TimeToLive = PluginStoreLimits.MaxTimeToLive;

    /// <summary>The key prefix of an expected payment.</summary>
    private const string OrderPrefix = "order:";

    /// <summary>The key prefix of a refund marker.</summary>
    private const string RefundPrefix = "refund:";

    /// <summary>The key prefix of a handled notification.</summary>
    private const string NotificationPrefix = "notice:";

    /// <summary>The value of a refund marker whose refund was sent and whose outcome is not known yet.</summary>
    private const string RefundStarted = "started";

    /// <summary>The value prefix of a refund marker whose refund completed, followed by Skrill's refund id.</summary>
    private const string RefundDonePrefix = "done:";

    /// <summary>The hex characters of the hash kept in a key (128 bits).</summary>
    private const int HashHexLength = 32;

    /// <summary>The host's plugin-wide store.</summary>
    private readonly IPluginStore _store;

    /// <summary>Initializes a new instance of the <see cref="SkrillLedger"/> class.</summary>
    /// <param name="store">The host's plugin-wide store.</param>
    public SkrillLedger(IPluginStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    /// <summary>Records what an order should collect, replacing an earlier record of the same order.</summary>
    /// <param name="orderNumber">The order number (Skrill <c>transaction_id</c>).</param>
    /// <param name="expected">The amount and currency.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the record is written.</returns>
    public Task RecordOrderAsync(string orderNumber, SkrillExpectedPayment expected, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var value = string.Concat(
            expected.AmountMinor.ToString(CultureInfo.InvariantCulture), ":", expected.CurrencyAlpha);
        return SetAsync(Key(OrderPrefix, orderNumber), value, ct);
    }

    /// <summary>Reads what an order should collect.</summary>
    /// <param name="orderNumber">The order number.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The record, or <see langword="null"/> when there is none or it cannot be read.</returns>
    public async Task<SkrillExpectedPayment?> FindOrderAsync(string orderNumber, CancellationToken ct)
    {
        var value = await _store.GetAsync(Key(OrderPrefix, orderNumber), ct);
        if (value is null)
        {
            return null;
        }

        var separator = value.IndexOf(':');
        if (separator <= 0
            || !long.TryParse(value.AsSpan(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
        {
            return null;
        }

        return new SkrillExpectedPayment(amount, value[(separator + 1)..]);
    }

    /// <summary>
    /// Claims a refund id before the refund is sent. With the advanced store the claim is atomic across processes; with
    /// the basic store it is a read then a write, so two processes retrying the same id at the same instant could both
    /// pass (documented in the README).
    /// </summary>
    /// <param name="refundId">The host's stable refund id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Whether this call may send the refund.</returns>
    public async Task<SkrillRefundClaim> ClaimRefundAsync(string refundId, CancellationToken ct)
    {
        var key = Key(RefundPrefix, refundId);
        var existing = await _store.GetAsync(key, ct);
        if (existing is null)
        {
            var claimed = _store is IPluginStoreAdvanced advanced
                ? await advanced.SetIfAbsentAsync(key, RefundStarted, TimeToLive, ct)
                : await SetBasicAsync(key, RefundStarted, ct);
            if (claimed)
            {
                return new SkrillRefundClaim(SkrillRefundClaimState.Claimed, null);
            }

            existing = await _store.GetAsync(key, ct);
        }

        return existing is not null && existing.StartsWith(RefundDonePrefix, StringComparison.Ordinal)
            ? new SkrillRefundClaim(SkrillRefundClaimState.Completed, existing[RefundDonePrefix.Length..])
            : new SkrillRefundClaim(SkrillRefundClaimState.Unresolved, null);
    }

    /// <summary>Marks a claimed refund as completed with Skrill's refund id.</summary>
    /// <param name="refundId">The host's refund id.</param>
    /// <param name="reference">Skrill's refund id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the marker is written.</returns>
    public Task CompleteRefundAsync(string refundId, string reference, CancellationToken ct)
    {
        return SetAsync(Key(RefundPrefix, refundId), RefundDonePrefix + reference, ct);
    }

    /// <summary>Releases a claim whose refund certainly did not move money, so a retry may send it again.</summary>
    /// <param name="refundId">The host's refund id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the claim is removed.</returns>
    public Task ReleaseRefundAsync(string refundId, CancellationToken ct)
    {
        return _store.RemoveAsync(Key(RefundPrefix, refundId), ct);
    }

    /// <summary>Marks a verified notification as handled.</summary>
    /// <param name="orderNumber">The signed <c>transaction_id</c> of the notification.</param>
    /// <param name="status">The notified (signed) status.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> the first time this order and status are seen.</returns>
    public async Task<bool> MarkNotificationAsync(string orderNumber, string status, CancellationToken ct)
    {
        var key = Key(NotificationPrefix, orderNumber + "|" + status);
        if (_store is IPluginStoreAdvanced advanced)
        {
            return await advanced.SetIfAbsentAsync(key, "1", TimeToLive, ct);
        }

        return await SetBasicAsync(key, "1", ct);
    }

    /// <summary>Forgets a handled-notification marker so a retried notification is handled again.</summary>
    /// <param name="orderNumber">The signed <c>transaction_id</c> of the notification.</param>
    /// <param name="status">The notified status.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the marker is removed.</returns>
    public Task UnmarkNotificationAsync(string orderNumber, string status, CancellationToken ct)
    {
        return _store.RemoveAsync(Key(NotificationPrefix, orderNumber + "|" + status), ct);
    }

    /// <summary>Writes a value with the record lifetime when the store supports one.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the value is written.</returns>
    private Task SetAsync(string key, string value, CancellationToken ct)
    {
        return _store is IPluginStoreAdvanced advanced
            ? advanced.SetAsync(key, value, TimeToLive, ct)
            : _store.SetAsync(key, value, ct);
    }

    /// <summary>The basic store's read-then-write marker: not atomic across processes.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The marker value.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when the key was absent and is now written.</returns>
    private async Task<bool> SetBasicAsync(string key, string value, CancellationToken ct)
    {
        if (await _store.GetAsync(key, ct) is not null)
        {
            return false;
        }

        await _store.SetAsync(key, value, ct);
        return true;
    }

    /// <summary>Builds a store key from a prefix and the hash of an identifier.</summary>
    /// <param name="prefix">The key prefix.</param>
    /// <param name="identifier">The identifier.</param>
    /// <returns>The key.</returns>
    private static string Key(string prefix, string identifier)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identifier)));
        return prefix + hash[..HashHexLength];
    }
}
