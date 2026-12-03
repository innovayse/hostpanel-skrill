using Hostpanel.Sdk.Plugins.Diagnostics;
using Innovayse.Hostpanel.Plugins.Skrill.Enums;

namespace Innovayse.Hostpanel.Plugins.Skrill.Configuration;

/// <summary>The validated settings of one configured Skrill account. Secrets print as <c>***</c>.</summary>
/// <param name="MerchantEmail">The merchant account e-mail (<c>pay_to_email</c>).</param>
/// <param name="SecretWord">The secret word that signs status notifications.</param>
/// <param name="ApiPassword">The API/MQI password for status queries and refunds.</param>
/// <param name="CurrencyAlpha">The account currency as an upper-case ISO 4217 alphabetic code.</param>
/// <param name="CurrencyNumeric">The account currency as an ISO 4217 numeric code.</param>
/// <param name="MerchantId">The merchant id a notification must carry, or <see langword="null"/> to skip that check.</param>
/// <param name="Signature">The notification signature to verify.</param>
internal sealed partial record SkrillSettings(
    [property: SecretMember] string MerchantEmail,
    [property: SecretMember] string SecretWord,
    [property: SecretMember] string ApiPassword,
    string CurrencyAlpha,
    string CurrencyNumeric,
    string? MerchantId,
    SkrillSignatureKind Signature);
