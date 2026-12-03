using System.Security.Cryptography;
using System.Text;
using Innovayse.Hostpanel.Plugins.Skrill.Enums;
using Innovayse.Hostpanel.Plugins.Skrill.Signatures;

namespace Innovayse.Hostpanel.Plugins.Skrill.Tests;

public sealed class SkrillSignatureTests
{
    private static readonly SkrillSignedFields Fields = new("9999981", "INV-1", "17", "EUR", "2");

    [Fact]
    public void Md5sig_follows_the_documented_concatenation()
    {
        var secret = Convert.ToHexString(MD5.HashData(Encoding.ASCII.GetBytes("testword")));
        var expected = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes("9999981INV-1" + secret + "17EUR2")));

        SkrillSignature.Compute(SkrillSignatureKind.Md5, "testword", Fields).Should().Be(expected);
    }

    [Fact]
    public void Verification_ignores_hex_case_and_refuses_any_other_value()
    {
        var signature = SkrillSignature.Compute(SkrillSignatureKind.Md5, "testword", Fields);

        SkrillSignature.Verify(SkrillSignatureKind.Md5, "testword", Fields, signature.ToLowerInvariant()).Should().BeTrue();
        SkrillSignature.Verify(SkrillSignatureKind.Md5, "otherword", Fields, signature).Should().BeFalse();
        SkrillSignature.Verify(SkrillSignatureKind.Md5, "testword", Fields with { Status = "0" }, signature).Should().BeFalse();
        SkrillSignature.Verify(SkrillSignatureKind.Md5, "testword", Fields, signature[..^1]).Should().BeFalse();
        SkrillSignature.Verify(SkrillSignatureKind.Md5, "testword", Fields, null).Should().BeFalse();
    }

    [Fact]
    public void Sha2sig_uses_sha256_over_the_same_concatenation()
    {
        var secret = Convert.ToHexString(MD5.HashData(Encoding.ASCII.GetBytes("testword")));
        var expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("9999981INV-1" + secret + "17EUR2")));

        SkrillSignature.Compute(SkrillSignatureKind.Sha256, "testword", Fields).Should().Be(expected);
        SkrillSignature.Verify(SkrillSignatureKind.Md5, "testword", Fields, expected).Should().BeFalse();
    }

    [Fact]
    public void Settings_print_secrets_masked()
    {
        var text = new Configuration.SkrillSettings(
            "merchant@host.com", "testword", "test-api-password", "EUR", "978", null, SkrillSignatureKind.Md5).ToString();

        text.Should().NotContain("testword").And.NotContain("test-api-password").And.NotContain("merchant@host.com");
    }
}
