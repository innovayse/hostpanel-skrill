namespace Innovayse.Hostpanel.Plugins.Skrill.Configuration;

/// <summary>The setting keys this plugin declares in <c>plugin.json</c>.</summary>
internal static class SkrillSettingKeys
{
    /// <summary>The plugin id, which also names the host's configuration section and HTTP client.</summary>
    public const string PluginId = "skrill";

    /// <summary>The merchant account e-mail (<c>pay_to_email</c>).</summary>
    public const string MerchantEmail = "merchantEmail";

    /// <summary>The secret word that signs status notifications.</summary>
    public const string SecretWord = "secretWord";

    /// <summary>The API/MQI password used for status queries and refunds.</summary>
    public const string ApiPassword = "apiPassword";

    /// <summary>The ISO 4217 alphabetic code of the account currency.</summary>
    public const string Currency = "currency";

    /// <summary>The optional Skrill merchant id a notification must carry.</summary>
    public const string MerchantId = "merchantId";

    /// <summary>The notification signature to verify: <c>md5</c> or <c>sha256</c>.</summary>
    public const string Signature = "signature";
}
