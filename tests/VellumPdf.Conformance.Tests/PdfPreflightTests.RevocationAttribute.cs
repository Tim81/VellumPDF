// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using VellumPdf.Conformance.Rules.Signature;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Kernel.Tests;
using VellumPdf.Reader;
using VellumPdf.Signing;

namespace VellumPdf.Conformance.Tests;

/// <summary>ISO 19005-2, Annex B.1: a CMS holds revocation data signed (#796).</summary>
public sealed partial class PdfPreflightTests
{
    private const string RevocationRuleId = "ISO19005-2:B.1-revocation";
    private const string RevocationInfoArchival = "1.2.840.113583.1.1.8";

    [Theory]
    [InlineData(false, true, true)]  // unsigned only
    [InlineData(true, false, false)] // signed only
    [InlineData(true, true, true)]   // both
    public void Validate_RevocationInfoAttribute_IsReportedWhenItIsUnsigned(bool signed, bool unsigned, bool reported)
    {
        using var cert = CreateSigningCertificate();
        var pdf = WithCms(SignMinimalPdf(cert), cert, signed, unsigned, out var cms);

        // The fixture holds the construct where it says, before the verdict is trusted.
        var decoded = new SignedCms();
        decoded.Decode(cms);
        var signer = Assert.Single(decoded.SignerInfos.Cast<SignerInfo>());
        Assert.Equal(signed, signer.SignedAttributes.Cast<CryptographicAttributeObject>().Any(a => a.Oid.Value == RevocationInfoArchival));
        Assert.Equal(unsigned, signer.UnsignedAttributes.Cast<CryptographicAttributeObject>().Any(a => a.Oid.Value == RevocationInfoArchival));

        var result = PdfPreflight.Validate(pdf, PdfConformance.PdfA2B);

        Assert.Equal(reported, result.Assertions.Any(a => a.RuleId == RevocationRuleId));
        Assert.DoesNotContain(result.Assertions, a => a.RuleId.StartsWith("ISO19005-2:6.4.3", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2B, true)]
    [InlineData(PdfConformance.PdfA2U, true)]
    [InlineData(PdfConformance.PdfA2A, true)]
    [InlineData(PdfConformance.PdfUA1, false)]
    public void Validate_UnsignedRevocationInfo_IsAnErrorUnderThePdfAProfiles(PdfConformance profile, bool reported)
    {
        using var cert = CreateSigningCertificate();
        var pdf = WithCms(SignMinimalPdf(cert), cert, signed: false, unsigned: true, out _);

        var found = PdfPreflight.Validate(pdf, profile).Assertions.Where(a => a.RuleId == RevocationRuleId).ToList();

        Assert.Equal(reported ? 1 : 0, found.Count);
        Assert.All(found, a =>
        {
            Assert.Equal(PreflightSeverity.Error, a.Severity);
            Assert.Equal("ISO 19005-2:2011, Annex B.1", a.Clause);
        });
    }

    /// <summary>The disagreement recorded in <c>docs/conformance-divergences.md</c>.</summary>
    [Fact]
    public void Validate_UnsignedRevocationInfo_IsReportedWhereVeraPdfPassesTheFile()
    {
        VeraPdf.EnsureAvailable();
        using var cert = CreateSigningCertificate();
        var pdf = WithCms(SignMinimalPdf(cert), cert, signed: false, unsigned: true, out _);
        var path = Path.Combine(Path.GetTempPath(), $"vellum-revocation-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, pdf);
        try
        {
            Assert.True(VeraPdf.Validate(path, "2b"));
        }
        finally
        {
            File.Delete(path);
        }

        Assert.Contains(PdfPreflight.Validate(pdf, PdfConformance.PdfA2B).Assertions, a => a.RuleId == RevocationRuleId);
    }

    [Fact]
    public void Validate_BLtWithItsRevocationDataInTheDss_IsNotReported()
    {
        using var cert = CreateSigningCertificate();
        using var doc = new PdfDocument { Conformance = VellumPdf.Document.PdfConformance.PdfA2b };
        doc.AddPage();
        using var ms = new MemoryStream();
        doc.Sign(ms, new PdfSignatureSettings
        {
            Certificate = cert,
            Level = PadesLevel.B_LT,
            TimestampClient = new TestTimestampClient(DateTimeOffset.UtcNow),
            RevocationClient = new CannedRevocation(),
        });
        var pdf = ms.ToArray();

        using (var reader = PdfReader.Open(pdf))
            Assert.NotNull(reader.Catalog.Get(new PdfName("DSS")));

        var result = PdfPreflight.Validate(pdf, PdfConformance.PdfA2B);

        Assert.DoesNotContain(result.Assertions, a => a.RuleId == RevocationRuleId);
    }

    [Fact]
    public void Asn1Reader_TruncatedOrChangedCms_DoesNotThrow_AndATruncatedOneReportsNothing()
    {
        using var cert = CreateSigningCertificate();
        _ = WithCms(SignMinimalPdf(cert), cert, signed: false, unsigned: true, out var cms);
        Assert.True(Parse(cms).Reported);

        for (var length = 0; length < cms.Length; length++)
            Assert.False(Parse(cms.AsSpan(0, length)).Reported, $"truncated to {length}");

        var changed = (byte[])cms.Clone();
        for (var offset = 0; offset < cms.Length; offset++)
        {
            for (var delta = 1; delta < 256; delta++)
            {
                changed[offset] = (byte)(cms[offset] + delta);
                _ = Parse(changed);
            }

            changed[offset] = cms[offset];
        }

        // A change inside the attribute's identifier leaves nothing to report.
        var oid = cms.AsSpan().IndexOf(new byte[] { 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x2F, 0x01, 0x01, 0x08 });
        Assert.True(oid > 0);
        changed[oid + 8] = 0x09;
        Assert.False(Parse(changed).Reported);
    }

    [Theory]
    [InlineData("plain", true)]
    [InlineData("second signer", true)]
    [InlineData("inside another attribute's value", false)]
    [InlineData("a later attribute overruns", false)]
    [InlineData("a member that is not a sequence", false)]
    [InlineData("indefinite length", false)]
    [InlineData("signature that is no octet string", false)]
    public void Asn1Reader_HandBuiltSignerInfos(string shape, bool reported)
    {
        var revocation = Attribute(RevocationInfoArchival, [0x30, 0x00]);
        var other = Attribute("1.2.840.113549.1.9.16.2.14", revocation);
        byte[][] signers = shape switch
        {
            "plain" or "indefinite length" => [Signer(revocation)],
            "second signer" => [Signer(other), Signer(revocation)],
            "inside another attribute's value" => [Signer(other)],
            "a later attribute overruns" => [Signer(revocation, [0x30, 0x7F, 0x00])],
            "a member that is not a sequence" => [Signer(revocation, [0x04, 0x00])],
            "signature that is no octet string" =>
            [
                WrapSequence([0x02, 0x01, 0x01, 0x30, 0x00, 0x30, 0x00, 0x30, 0x00, 0x05, 0x00, .. Tlv(0xA1, revocation)]),
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, null),
        };
        var signedData = WrapSequence(
        [
            0x02, 0x01, 0x01, // version
            0x31, 0x00,       // digestAlgorithms
            0x30, 0x00,       // encapContentInfo
            .. Tlv(0x31, [.. signers.SelectMany(s => s)]),
        ]);
        var cms = WrapSequence(
        [
            0x06, 0x09, 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x07, 0x02,
            .. Tlv(0xA0, signedData),
        ]);
        if (shape == "indefinite length")
            cms = [0x30, 0x80, .. cms.AsSpan(cms[1] < 0x80 ? 2 : 2 + (cms[1] & 0x7F)), 0x00, 0x00];

        Assert.Equal(reported, Parse(cms).Reported);
    }

    private static (bool Parsed, bool Reported) Parse(ReadOnlySpan<byte> cms)
    {
        var parsed = Asn1Reader.TryParse(cms, out _, out _, out var reported);
        return (parsed, reported);
    }

    private static byte[] Tlv(byte tag, byte[] value)
    {
        var sequence = WrapSequence(value);
        sequence[0] = tag;
        return sequence;
    }

    private static byte[] Attribute(string oid, byte[] value)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteObjectIdentifier(oid);
        return WrapSequence([.. writer.Encode(), .. Tlv(0x31, value)]);
    }

    // version, issuer and serial, digest algorithm, signature algorithm,
    // signature, unsigned attributes.
    private static byte[] Signer(params byte[][] unsigned) => WrapSequence(
    [
        0x02, 0x01, 0x01,
        0x30, 0x00,
        0x30, 0x00,
        0x30, 0x00,
        0x04, 0x01, 0x00,
        .. Tlv(0xA1, [.. unsigned.SelectMany(a => a)]),
    ]);

    /// <summary>
    /// Replaces the CMS of a signed file with one that holds the revocation attribute as asked,
    /// computed over the same /ByteRange.
    /// </summary>
    private static byte[] WithCms(byte[] signedPdf, X509Certificate2 cert, bool signed, bool unsigned, out byte[] cms)
    {
        long[] range;
        using (var reader = PdfReader.Open(signedPdf))
            range = Assert.Single(reader.Signatures).ByteRange.ToArray();

        byte[] content = [.. signedPdf.AsSpan(0, (int)range[1]), .. signedPdf.AsSpan((int)range[2], (int)range[3])];
        var value = new AsnEncodedData(new Oid(RevocationInfoArchival), RevocationValue());
        var signer = new CmsSigner(cert) { IncludeOption = X509IncludeOption.EndCertOnly };
        if (signed)
            signer.SignedAttributes.Add(value);
        var signedCms = new SignedCms(new ContentInfo(content), detached: true);
        signedCms.ComputeSignature(signer);
        if (unsigned)
            signedCms.SignerInfos[0].AddUnsignedAttribute(value);
        cms = signedCms.Encode();

        var hex = Convert.ToHexString(cms);
        var room = (int)(range[2] - range[1]) - 2;
        Assert.True(hex.Length <= room, "the CMS does not fit the reserved /Contents");
        var pdf = (byte[])signedPdf.Clone();
        Encoding.ASCII.GetBytes(hex.PadRight(room, '0'), pdf.AsSpan((int)range[1] + 1));
        return pdf;
    }

    // RevocationInfoArchival ::= SEQUENCE { crl [0] EXPLICIT SEQUENCE of CRLs OPTIONAL, ... }
    private static byte[] RevocationValue()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=VellumPdf Test CA", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        using var issuer = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        var crl = new CertificateRevocationListBuilder().Build(
            issuer, 1, DateTimeOffset.UtcNow.AddDays(7), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
        using (writer.PushSequence())
            writer.WriteEncodedValue(crl);
        return writer.Encode();
    }

    private sealed class CannedRevocation : IRevocationClient
    {
        public RevocationData GetRevocationData(X509Certificate2 certificate, X509Certificate2 issuer)
            => new() { Ocsp = new byte[] { 0x30, 0x03, 0x0A, 0x01, 0x00 } };
    }
}
