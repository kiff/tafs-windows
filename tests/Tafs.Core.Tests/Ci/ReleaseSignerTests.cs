using Tafs.Core.Ci;
using Xunit;

namespace Tafs.Core.Tests.Ci;

/// <summary>
/// release.json for kiff.dev's download page, read from the setups' own signatures. The signature is v1.2.15's x64 setup's
/// own certificate table (release-signature-1.2.15-x64.b64), put in a PE file made here, so no setup is kept in git.
/// </summary>
[Part("ci")]
public class ReleaseSignerTests
{
    static byte[] Signature => Convert.FromBase64String(RepoFiles.Read("tests/Tafs.Core.Tests/Ci/release-signature-1.2.15-x64.b64"));

    /// <summary>The smallest PE file the reader takes: MZ, the PE header, a PE32+ optional header with its 16 data
    /// directories, and, when given, a WIN_CERTIFICATE after them that the security directory points to.</summary>
    static byte[] Pe(byte[]? signature, ushort magic = 0x20B, ushort type = 2)
    {
        const int header = 0x40, optional = header + 24, directories = optional + 112, end = directories + 16 * 8;
        var table = signature is null ? 0 : 8 + signature.Length;
        var pe = new byte[end + table];
        pe[0] = (byte)'M';
        pe[1] = (byte)'Z';
        BitConverter.GetBytes(header).CopyTo(pe, 0x3C);
        BitConverter.GetBytes(0x00004550u).CopyTo(pe, header);
        BitConverter.GetBytes(magic).CopyTo(pe, optional);
        if (signature is null) return pe;
        BitConverter.GetBytes(end).CopyTo(pe, directories + 4 * 8);
        BitConverter.GetBytes(table).CopyTo(pe, directories + 4 * 8 + 4);
        BitConverter.GetBytes(table).CopyTo(pe, end);
        BitConverter.GetBytes((ushort)0x200).CopyTo(pe, end + 4);
        BitConverter.GetBytes(type).CopyTo(pe, end + 6);
        signature.CopyTo(pe, end + 8);
        return pe;
    }

    [Fact]
    public void A_signed_setup_names_its_signer_as_Windows_shows_it()
    {
        Assert.Equal("Kiff Agents OÜ", ReleaseSigner.SignerOf(Pe(Signature)));
    }

    [Fact]
    public void A_setup_with_no_signature_names_no_signer()
    {
        Assert.Null(ReleaseSigner.SignerOf(Pe(null)));
    }

    [Fact]
    public void A_signature_that_cant_be_read_fails_rather_than_says_unsigned()
    {
        var cut = Signature[..^4000];
        Assert.Throws<InvalidDataException>(() => ReleaseSigner.SignerOf(Pe(cut)));
        Assert.Throws<InvalidDataException>(() => ReleaseSigner.SignerOf(Pe(Signature, type: 1)));
        Assert.Throws<InvalidDataException>(() => ReleaseSigner.SignerOf(Pe(Signature, magic: 0x107)));
        Assert.Throws<InvalidDataException>(() => ReleaseSigner.SignerOf(new byte[] { (byte)'M', (byte)'Z', 0, 0 }));
    }

    [Fact]
    public void The_signer_is_the_certificate_the_signature_names_not_any_beside_it()
    {
        // The signature also carries Microsoft's chain and timestamp certificates: a reader that took the first one, or the
        // last, would name Microsoft.
        var signer = ReleaseSigner.SignerOf(Pe(Signature));
        Assert.DoesNotContain("Microsoft", signer);
    }

    [Fact]
    public void Release_json_says_signed_only_when_every_setup_has_the_same_signer()
    {
        Assert.Equal("{\"signed\":true,\"signer\":\"Kiff Agents O\\u00DC\"}\n", ReleaseSigner.Json(["Kiff Agents OÜ", "Kiff Agents OÜ"]));
        Assert.Equal("{\"signed\":false,\"signer\":null}\n", ReleaseSigner.Json(["Kiff Agents OÜ", null]));
        Assert.Equal("{\"signed\":false,\"signer\":null}\n", ReleaseSigner.Json(["Kiff Agents OÜ", "Someone Else"]));
        Assert.Equal("{\"signed\":false,\"signer\":null}\n", ReleaseSigner.Json([null, null]));
        Assert.Equal("{\"signed\":false,\"signer\":null}\n", ReleaseSigner.Json([]));
    }
}
