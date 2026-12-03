namespace Innovayse.Hostpanel.Plugins.Skrill.Enums;

/// <summary>The signature of a status notification the plugin verifies.</summary>
internal enum SkrillSignatureKind
{
    /// <summary>The <c>md5sig</c> field, which Skrill always sends.</summary>
    Md5 = 1,

    /// <summary>The <c>sha2sig</c> field, sent only once Skrill merchant services enabled it.</summary>
    Sha256 = 2,
}
