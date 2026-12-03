namespace Innovayse.Hostpanel.Plugins.Skrill.Api;

/// <summary>Skrill's answer to <c>action=refund</c>.</summary>
/// <param name="Status">The <c>status</c> element: <c>2</c> processed, <c>0</c> pending, <c>-2</c> failed.</param>
/// <param name="MbTransactionId">The <c>mb_transaction_id</c> element: Skrill's id of the refund.</param>
/// <param name="Error">The documented error code, or <see langword="null"/> when none was given.</param>
internal sealed record SkrillRefundAnswer(string? Status, string? MbTransactionId, string? Error);
