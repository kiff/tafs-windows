using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace Tafs.Core.Ci;

/// <summary>
/// A release's <c>release.json</c>, the file kiff.dev's download page reads to say whether this release is signed, and by
/// whom: read from the setups themselves, never from a switch set by hand. Each setup's Authenticode signature is in its
/// certificate table (the PE's security directory); the signer is the common name of the certificate its SignerInfo names.
/// The release run only reaches this after its <c>sign</c> job checked each signature Valid and by the expected subject
/// (ci/check-signatures.ps1), so this reads who signed, not whether the signature holds.
/// </summary>
public static class ReleaseSigner
{
    /// <summary>The common name of the certificate that signed this PE file, or null when it carries no signature.
    /// A certificate table that can't be read throws <see cref="InvalidDataException"/>, so a broken file fails the run.</summary>
    public static string? SignerOf(byte[] pe)
    {
        var table = CertificateTable(pe);
        return table is null ? null : SignerOfSignedData(table);
    }

    /// <summary>The release's release.json: signed, with the signer, only when every setup was signed by the same one.</summary>
    public static string Json(IReadOnlyList<string?> signers)
    {
        var signer = signers.Count > 0 && signers.All(s => s is not null && s == signers[0]) ? signers[0] : null;
        return JsonSerializer.Serialize(new { signed = signer is not null, signer }) + "\n";
    }

    /// <summary>The DER PKCS #7 SignedData in the PE's certificate table, or null when there's no table.</summary>
    internal static byte[]? CertificateTable(byte[] pe)
    {
        try
        {
            if (pe.Length < 0x40 || pe[0] != (byte)'M' || pe[1] != (byte)'Z') throw new InvalidDataException("not a PE file");
            var header = BitConverter.ToInt32(pe, 0x3C);
            if (BitConverter.ToUInt32(pe, header) != 0x00004550) throw new InvalidDataException("no PE header");
            var optional = header + 24;
            // PE32 (0x10B) has its data directories at 96 bytes into the optional header; PE32+ (0x20B) at 112.
            var directories = BitConverter.ToUInt16(pe, optional) switch
            {
                0x10B => optional + 96,
                0x20B => optional + 112,
                var m => throw new InvalidDataException($"an optional header of kind 0x{m:X}"),
            };
            // The security directory is the fifth; its "address" is a file offset, not a virtual address.
            var offset = BitConverter.ToInt32(pe, directories + 4 * 8);
            var size = BitConverter.ToInt32(pe, directories + 4 * 8 + 4);
            if (offset == 0 || size == 0) return null;
            if (offset < 0 || size < 8 || (long)offset + size > pe.Length) throw new InvalidDataException("a certificate table outside the file");
            // WIN_CERTIFICATE: its length (header included), revision 0x200, type 2 (PKCS #7 SignedData), then the data.
            var length = BitConverter.ToInt32(pe, offset);
            var type = BitConverter.ToUInt16(pe, offset + 6);
            if (type != 2 || length < 8 || length > size) throw new InvalidDataException("a certificate table that isn't one PKCS #7 signature");
            return pe.AsSpan(offset + 8, length - 8).ToArray();
        }
        catch (ArgumentException)
        {
            throw new InvalidDataException("a PE header cut short");
        }
    }

    /// <summary>The signer's common name in a DER ContentInfo holding SignedData: its first SignerInfo's issuer and serial
    /// number, matched to one of the certificates beside it.</summary>
    internal static string SignerOfSignedData(byte[] der)
    {
        try
        {
            var info = new AsnReader(der, AsnEncodingRules.BER).ReadSequence();
            if (info.ReadObjectIdentifier() != "1.2.840.113549.1.7.2") throw new InvalidDataException("not SignedData");
            var signed = info.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence();
            signed.ReadInteger();       // version
            signed.ReadSetOf();         // digestAlgorithms
            signed.ReadSequence();      // encapContentInfo (Authenticode's SpcIndirectDataContent)
            var certificates = new List<X509Certificate2>();
            if (signed.PeekTag().HasSameClassAndValue(new Asn1Tag(TagClass.ContextSpecific, 0)))
            {
                var set = signed.ReadSetOf(new Asn1Tag(TagClass.ContextSpecific, 0));
                while (set.HasData) certificates.Add(new X509Certificate2(set.ReadEncodedValue().ToArray()));
            }
            if (signed.PeekTag().HasSameClassAndValue(new Asn1Tag(TagClass.ContextSpecific, 1)))
                signed.ReadSetOf(new Asn1Tag(TagClass.ContextSpecific, 1));   // crls
            var signerInfos = signed.ReadSetOf();
            var signer = signerInfos.ReadSequence();
            signer.ReadInteger();       // version 1: issuerAndSerialNumber
            var sid = signer.ReadSequence();
            var issuer = new X500DistinguishedName(sid.ReadEncodedValue().ToArray());
            var serial = sid.ReadInteger();
            var match = certificates.FirstOrDefault(c =>
                new BigInteger(c.SerialNumberBytes.Span, isUnsigned: false, isBigEndian: true) == serial
                && c.IssuerName.RawData.AsSpan().SequenceEqual(issuer.RawData));
            if (match is null) throw new InvalidDataException("no certificate beside the signature is its signer's");
            var name = match.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
            return string.IsNullOrWhiteSpace(name) ? throw new InvalidDataException("a signer with no name") : name;
        }
        catch (Exception e) when (e is AsnContentException or System.Security.Cryptography.CryptographicException)
        {
            throw new InvalidDataException($"a signature that can't be read: {e.Message}");
        }
    }
}
