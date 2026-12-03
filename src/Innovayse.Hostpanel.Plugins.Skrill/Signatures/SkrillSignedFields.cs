namespace Innovayse.Hostpanel.Plugins.Skrill.Signatures;

/// <summary>The fields of a status notification that its signature covers, exactly as Skrill posted them.</summary>
/// <param name="MerchantId">The <c>merchant_id</c> field.</param>
/// <param name="TransactionId">The <c>transaction_id</c> field: the plugin's order reference.</param>
/// <param name="MbAmount">The <c>mb_amount</c> field.</param>
/// <param name="MbCurrency">The <c>mb_currency</c> field.</param>
/// <param name="Status">The <c>status</c> field.</param>
internal sealed record SkrillSignedFields(
    string MerchantId,
    string TransactionId,
    string MbAmount,
    string MbCurrency,
    string Status);
