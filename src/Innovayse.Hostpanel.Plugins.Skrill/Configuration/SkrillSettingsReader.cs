using Innovayse.Hostpanel.Plugins.Skrill.Enums;
using Microsoft.Extensions.Configuration;

namespace Innovayse.Hostpanel.Plugins.Skrill.Configuration;

/// <summary>Reads and validates this plugin's settings from the configuration the host composed for it.</summary>
internal static class SkrillSettingsReader
{
    /// <summary>The longest merchant e-mail Skrill accepts in <c>pay_to_email</c>.</summary>
    private const int MaxMerchantEmailLength = 50;

    /// <summary>The longest merchant id the plugin accepts; Skrill ids are short decimal numbers.</summary>
    private const int MaxMerchantIdLength = 20;

    /// <summary>The setting value that selects the SHA-256 signature.</summary>
    private const string Sha256Value = "sha256";

    /// <summary>The setting value that selects the MD5 signature.</summary>
    private const string Md5Value = "md5";

    /// <summary>Reads the settings. Error messages name the setting key, never its value.</summary>
    /// <param name="configuration">The plugin's configuration (<c>integration:skrill:{key}</c>).</param>
    /// <returns>The validated settings.</returns>
    /// <exception cref="InvalidOperationException">Thrown when a setting is missing or malformed.</exception>
    public static SkrillSettings Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var email = Require(configuration, SkrillSettingKeys.MerchantEmail).Trim();
        if (email.Length > MaxMerchantEmailLength || !LooksLikeEmail(email))
        {
            throw Invalid(SkrillSettingKeys.MerchantEmail);
        }

        var secretWord = Require(configuration, SkrillSettingKeys.SecretWord);
        var apiPassword = Require(configuration, SkrillSettingKeys.ApiPassword);

        var currency = Require(configuration, SkrillSettingKeys.Currency).Trim().ToUpperInvariant();
        if (!SkrillCurrencies.TryGetNumeric(currency, out var numeric))
        {
            throw Invalid(SkrillSettingKeys.Currency);
        }

        var merchantId = Optional(configuration, SkrillSettingKeys.MerchantId);
        if (merchantId is not null && (merchantId.Length > MaxMerchantIdLength || !merchantId.All(char.IsAsciiDigit)))
        {
            throw Invalid(SkrillSettingKeys.MerchantId);
        }

        var signature = Optional(configuration, SkrillSettingKeys.Signature) switch
        {
            null or Md5Value => SkrillSignatureKind.Md5,
            Sha256Value => SkrillSignatureKind.Sha256,
            _ => throw Invalid(SkrillSettingKeys.Signature),
        };

        return new SkrillSettings(email, secretWord, apiPassword, currency, numeric, merchantId, signature);
    }

    /// <summary>Reads a required setting.</summary>
    /// <param name="configuration">The plugin's configuration.</param>
    /// <param name="key">The setting key.</param>
    /// <returns>The value, never blank.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the setting is missing or blank.</exception>
    private static string Require(IConfiguration configuration, string key)
    {
        return Optional(configuration, key) ?? throw new InvalidOperationException($"The Skrill setting '{key}' is required.");
    }

    /// <summary>Reads an optional setting.</summary>
    /// <param name="configuration">The plugin's configuration.</param>
    /// <param name="key">The setting key.</param>
    /// <returns>The trimmed value, or <see langword="null"/> when it is missing or blank.</returns>
    private static string? Optional(IConfiguration configuration, string key)
    {
        var value = configuration[$"integration:{SkrillSettingKeys.PluginId}:{key}"];
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>Builds the error for a malformed setting, naming only its key.</summary>
    /// <param name="key">The setting key.</param>
    /// <returns>The exception to throw.</returns>
    private static InvalidOperationException Invalid(string key)
    {
        return new InvalidOperationException($"The Skrill setting '{key}' is not valid.");
    }

    /// <summary>A shape check of an e-mail address: one <c>@</c> with text on both sides and no white space or control.</summary>
    /// <param name="value">The address.</param>
    /// <returns><see langword="true"/> when the address has that shape.</returns>
    private static bool LooksLikeEmail(string value)
    {
        var at = value.IndexOf('@');
        return at > 0
            && at == value.LastIndexOf('@')
            && at < value.Length - 1
            && !value.Any(character => char.IsWhiteSpace(character) || char.IsControl(character));
    }
}
