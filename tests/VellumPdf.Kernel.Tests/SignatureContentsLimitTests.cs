// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Signing;
using static VellumPdf.Kernel.Tests.SignatureTestHelpers;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// #795: ISO 19005-2, 6.1.13 allows no string over 32767 bytes and names no exemption for a
/// signature /Contents, so a PDF/A-2 file must not carry one. Every length here is the decoded byte
/// count of a <c>/Contents &lt;hex&gt;</c> read back from the saved file (a hex string of 2n digits
/// is n bytes, ISO 32000-1, 7.3.4.3), and the expected values come from the rule, not from output.
/// </summary>
public sealed partial class SignatureContentsLimitTests
{
    private const int StringLimit = 32767;

    private static readonly DateTimeOffset s_pinned = new(2026, 1, 15, 10, 30, 0, TimeSpan.Zero);
    private static readonly byte[] s_cannedOcsp = [0x30, 0x03, 0x0A, 0x01, 0x00];
    private static readonly byte[] s_cannedCrl = [0x30, 0x04, 0x02, 0x01, 0x2A];

    private static readonly Lazy<X509Certificate2> s_cert = new(() =>
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=VellumPdf #795", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return req.CreateSelfSigned(s_pinned.AddDays(-1), s_pinned.AddYears(1));
    });

    public static TheoryData<PdfConformance> PdfA2Claims => [PdfConformance.PdfA2b, PdfConformance.PdfA2u, PdfConformance.PdfA2a];

    public static TheoryData<PdfConformance, PadesLevel> PdfA2ClaimsAndTimestampedLevels
    {
        get
        {
            var data = new TheoryData<PdfConformance, PadesLevel>();
            foreach (var claim in new[] { PdfConformance.PdfA2b, PdfConformance.PdfA2u, PdfConformance.PdfA2a })
                foreach (var level in new[] { PadesLevel.B_T, PadesLevel.B_LT, PadesLevel.B_LTA })
                    data.Add(claim, level);
            return data;
        }
    }

    [GeneratedRegex("/Contents <([0-9A-Fa-f]*)>")]
    private static partial Regex ContentsHex();

    /// <summary>The decoded byte count of every signature /Contents in the file, in file order.</summary>
    private static int[] ContentsLengths(byte[] pdf)
        => [.. ContentsHex().Matches(Encoding.Latin1.GetString(pdf)).Select(m => m.Groups[1].Length / 2)];

    private static PdfDocument NewDocument(PdfConformance claim)
    {
        var doc = new PdfDocument { Conformance = claim, Timestamp = s_pinned };
        doc.Info.Title = "Signature contents limit";
        doc.AddPage();
        return doc;
    }

    private static PdfSignatureSettings Settings(PadesLevel level, int size = 8192)
        => new()
        {
            Certificate = s_cert.Value,
            SigningTime = s_pinned,
            Level = level,
            EstimatedSignatureSizeBytes = size,
            TimestampClient = level >= PadesLevel.B_T ? new TestTimestampClient(s_pinned) : null,
            RevocationClient = level >= PadesLevel.B_LT ? new CannedRevocationClient() : null,
        };

    private static byte[] Sign(PdfConformance claim, PdfSignatureSettings settings)
    {
        using var doc = NewDocument(claim);
        using var ms = new MemoryStream();
        doc.Sign(ms, settings);
        return ms.ToArray();
    }

    // ── Defaults under a PDF/A-2 claim ────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(PdfA2ClaimsAndTimestampedLevels))]
    public void PdfA2_default_reserve_keeps_every_contents_at_or_under_the_string_limit(PdfConformance claim, PadesLevel level)
    {
        var pdf = Sign(claim, Settings(level));

        // B-LTA carries the signature and the document timestamp; B-T and B-LT carry one.
        var expectedCount = level == PadesLevel.B_LTA ? 2 : 1;
        var lengths = ContentsLengths(pdf);
        Assert.Equal(expectedCount, lengths.Length);

        // The patcher pads the placeholder to its full length, so each length is the reserve itself,
        // and the timestamped default under the claim is the limit, not the limit plus one.
        Assert.All(lengths, n => Assert.Equal(StringLimit, n));
        if (level == PadesLevel.B_T)
            VerifySignatureOrThrow(pdf);
    }

    [Fact]
    public async Task PdfA2_default_reserve_holds_on_the_async_path()
    {
        using var doc = NewDocument(PdfConformance.PdfA2b);
        using var ms = new MemoryStream();
        await doc.SignAsync(ms, Settings(PadesLevel.B_LTA), TestContext.Current.CancellationToken);

        Assert.Equal([StringLimit, StringLimit], ContentsLengths(ms.ToArray()));
    }

    [Fact]
    public void PdfA2_without_a_timestamp_keeps_the_8192_default()
    {
        var pdf = Sign(PdfConformance.PdfA2b, Settings(PadesLevel.B_B));

        Assert.Equal([8192], ContentsLengths(pdf));
    }

    // ── An explicit size, at and over the limit ───────────────────────────────────

    [Theory]
    [MemberData(nameof(PdfA2Claims))]
    public void PdfA2_explicit_reserve_of_32767_saves(PdfConformance claim)
    {
        var pdf = Sign(claim, Settings(PadesLevel.B_T, StringLimit));

        Assert.Equal([StringLimit], ContentsLengths(pdf));
        VerifySignatureOrThrow(pdf);
    }

    [Theory]
    [MemberData(nameof(PdfA2Claims))]
    public void PdfA2_explicit_reserve_of_32768_is_refused_before_anything_is_written(PdfConformance claim)
    {
        using var doc = NewDocument(claim);
        using var ms = new MemoryStream();

        var ex = Assert.Throws<ArgumentOutOfRangeException>(
            () => doc.Sign(ms, Settings(PadesLevel.B_T, StringLimit + 1)));

        Assert.Equal("options", ex.ParamName);
        Assert.Contains("6.1.13", ex.Message);
        Assert.Contains("32767", ex.Message);
        Assert.Equal(0, ms.Length);
    }

    [Fact]
    public void PdfA2_refusal_leaves_the_document_usable_at_a_legal_size()
    {
        using var doc = NewDocument(PdfConformance.PdfA2b);
        using var refused = new MemoryStream();
        Assert.Throws<ArgumentOutOfRangeException>(
            () => doc.Sign(refused, Settings(PadesLevel.B_B, StringLimit + 1)));

        using var ms = new MemoryStream();
        doc.Sign(ms, Settings(PadesLevel.B_B, StringLimit));

        Assert.Equal([StringLimit], ContentsLengths(ms.ToArray()));
    }

    [Fact]
    public void PdfA2_B_B_with_an_explicit_reserve_above_the_limit_is_refused()
    {
        using var doc = NewDocument(PdfConformance.PdfA2u);
        using var ms = new MemoryStream();

        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Sign(ms, Settings(PadesLevel.B_B, 40000)));
    }

    [Fact]
    public void Layout_document_under_a_PdfA2_claim_refuses_32768()
    {
        using var doc = new VellumPdf.Layout.Document { Conformance = PdfConformance.PdfA2b };
        doc.Add(new VellumPdf.Layout.Elements.Paragraph("Body.", new VellumPdf.Layout.Core.TextStyle()));
        using var ms = new MemoryStream();

        var ex = Assert.Throws<ArgumentOutOfRangeException>(
            () => doc.Sign(ms, Settings(PadesLevel.B_T, StringLimit + 1)));

        Assert.Equal("options", ex.ParamName);
        Assert.Contains("6.1.13", ex.Message);
        Assert.Equal(0, ms.Length);
    }

    [Fact]
    public async Task Layout_document_signed_async_under_a_PdfA2_claim_keeps_the_default_reserve_at_32767()
    {
        using var doc = new VellumPdf.Layout.Document { Conformance = PdfConformance.PdfA2b, Timestamp = s_pinned };
        doc.Info.Title = "Signature contents limit";
        var font = doc.UseTrueTypeFont(EmbeddedFontFixtures.Load("DejaVuSans.ttf"));
        doc.Add(new VellumPdf.Layout.Elements.Paragraph(
            "Body.", new VellumPdf.Layout.Core.TextStyle { FontRef = font, FontSize = 12 }));
        using var ms = new MemoryStream();

        await doc.SignAsync(ms, Settings(PadesLevel.B_LTA), TestContext.Current.CancellationToken);

        Assert.Equal([StringLimit, StringLimit], ContentsLengths(ms.ToArray()));
    }

    // ── Without a PDF/A-2 claim nothing changes ───────────────────────────────────

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfUA1)]
    public void Without_a_PdfA2_claim_the_defaults_stay_8192_and_32768(PdfConformance claim)
    {
        Assert.Equal([8192], ContentsLengths(Sign(claim, Settings(PadesLevel.B_B))));
        Assert.Equal([32768], ContentsLengths(Sign(claim, Settings(PadesLevel.B_T))));
        Assert.Equal([32768], ContentsLengths(Sign(claim, Settings(PadesLevel.B_LT))));
        Assert.Equal([32768, 32768], ContentsLengths(Sign(claim, Settings(PadesLevel.B_LTA))));
    }

    [Theory]
    [InlineData(32768)]
    [InlineData(40000)]
    public void Without_a_PdfA2_claim_an_explicit_reserve_above_the_limit_is_written_as_given(int size)
    {
        var pdf = Sign(PdfConformance.None, Settings(PadesLevel.B_T, size));

        Assert.Equal([size], ContentsLengths(pdf));
    }

    // ── The archive timestamp path ────────────────────────────────────────────────

    private static byte[] BuildBLt(PdfConformance claim) => DssBuilder.AddLongTermValidation(
        Sign(claim, Settings(PadesLevel.B_T)), new CannedRevocationClient());

    [Fact]
    public void Archive_timestamp_reserve_of_32767_saves_under_a_PdfA2_claim()
    {
        var blt = BuildBLt(PdfConformance.PdfA2b);

        var blta = ArchiveTimestampBuilder.AddArchiveTimestamp(
            blt, new TestTimestampClient(s_pinned), StringLimit, pdfA2Claim: true);

        Assert.Equal([StringLimit, StringLimit], ContentsLengths(blta));
    }

    [Fact]
    public void Archive_timestamp_reserve_of_32768_is_refused_under_a_PdfA2_claim()
    {
        var blt = BuildBLt(PdfConformance.PdfA2b);

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveTimestampBuilder.AddArchiveTimestamp(
            blt, new TestTimestampClient(s_pinned), StringLimit + 1, pdfA2Claim: true));

        Assert.Contains("6.1.13", ex.Message);
        Assert.Contains("32767", ex.Message);
    }

    [Fact]
    public async Task Archive_timestamp_async_pair_matches_the_sync_one()
    {
        var blt = BuildBLt(PdfConformance.PdfA2b);
        var tsa = new TestTimestampClient(s_pinned);
        var ct = TestContext.Current.CancellationToken;

        var blta = await ArchiveTimestampBuilder.AddArchiveTimestampAsync(blt, tsa, ct, StringLimit, pdfA2Claim: true);
        Assert.Equal([StringLimit, StringLimit], ContentsLengths(blta));

        var ex = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            ArchiveTimestampBuilder.AddArchiveTimestampAsync(blt, tsa, ct, StringLimit + 1, pdfA2Claim: true));
        Assert.Contains("6.1.13", ex.Message);
    }

    [Fact]
    public void Archive_timestamp_without_a_claim_keeps_32768_and_accepts_more()
    {
        var blt = BuildBLt(PdfConformance.None);
        var tsa = new TestTimestampClient(s_pinned);

        Assert.Equal([32768, 32768], ContentsLengths(ArchiveTimestampBuilder.AddArchiveTimestamp(blt, tsa)));
        Assert.Equal([32768, 40000], ContentsLengths(ArchiveTimestampBuilder.AddArchiveTimestamp(blt, tsa, 40000)));
    }

    // ── The overflow message ──────────────────────────────────────────────────────

    [Fact]
    public void Overflow_at_the_limit_under_a_PdfA2_claim_says_the_reserve_cannot_be_raised()
    {
        var bytes = new byte[StringLimit * 2 + 2];
        var payload = new byte[StringLimit + 1];

        var ex = Assert.Throws<InvalidOperationException>(() => SignaturePlaceholderPatcher.PatchContents(
            bytes, 0, StringLimit * 2, payload, "CMS signature", pdfA2Claim: true));

        Assert.Contains("6.1.13", ex.Message);
        Assert.Contains("cannot be raised", ex.Message);
        Assert.DoesNotContain("Increase the estimatedTokenSizeBytes", ex.Message);
    }

    [Fact]
    public void Overflow_below_the_limit_under_a_PdfA2_claim_names_the_limit_as_the_ceiling()
    {
        var bytes = new byte[202];
        var ex = Assert.Throws<InvalidOperationException>(() => SignaturePlaceholderPatcher.PatchContents(
            bytes, 0, 200, new byte[101], "CMS signature", pdfA2Claim: true));

        Assert.Contains("at most 32767", ex.Message);
    }

    [Fact]
    public void Overflow_without_a_claim_keeps_the_original_advice()
    {
        var bytes = new byte[202];
        var ex = Assert.Throws<InvalidOperationException>(() => SignaturePlaceholderPatcher.PatchContents(
            bytes, 0, 200, new byte[101], "CMS signature"));

        Assert.Contains("Increase the estimatedTokenSizeBytes parameter.", ex.Message);
    }

    // ── The overflow message reaches the caller from each production path ────────

    /// <summary>A signing certificate whose DER is longer than 32767 bytes, so any CMS that embeds it overflows.</summary>
    private static X509Certificate2 OversizedSigner()
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=VellumPdf #795 oversized", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509Extension(
            new Oid(TestTimestampClient.PaddingExtensionOid), TestTimestampClient.PaddingExtensionValue(33000), critical: false));
        return req.CreateSelfSigned(s_pinned.AddDays(-1), s_pinned.AddYears(1));
    }

    private static void AssertCannotBeRaised(InvalidOperationException ex)
    {
        Assert.Contains("exceeds the reserved /Contents space (32767 bytes)", ex.Message);
        Assert.Contains("6.1.13", ex.Message);
        Assert.Contains("cannot be raised", ex.Message);
    }

    [Fact]
    public void CMS_signature_over_a_32767_byte_reserve_under_a_PdfA2_claim_says_the_reserve_cannot_be_raised()
    {
        using var cert = OversizedSigner();
        using var doc = NewDocument(PdfConformance.PdfA2b);
        using var ms = new MemoryStream();

        var ex = Assert.Throws<InvalidOperationException>(() => doc.Sign(ms, new PdfSignatureSettings
        {
            Certificate = cert,
            SigningTime = s_pinned,
            EstimatedSignatureSizeBytes = StringLimit,
        }));

        AssertCannotBeRaised(ex);
        Assert.Contains("CMS signature", ex.Message);
    }

    [Fact]
    public async Task CMS_signature_async_over_a_32767_byte_reserve_under_a_PdfA2_claim_says_the_reserve_cannot_be_raised()
    {
        using var cert = OversizedSigner();
        using var doc = NewDocument(PdfConformance.PdfA2b);
        using var ms = new MemoryStream();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => doc.SignAsync(ms, new PdfSignatureSettings
        {
            Certificate = cert,
            SigningTime = s_pinned,
            EstimatedSignatureSizeBytes = StringLimit,
        }, TestContext.Current.CancellationToken));

        AssertCannotBeRaised(ex);
    }

    [Fact]
    public void Archive_timestamp_token_over_a_32767_byte_reserve_under_a_PdfA2_claim_says_the_reserve_cannot_be_raised()
    {
        var blt = BuildBLt(PdfConformance.PdfA2b);

        var ex = Assert.Throws<InvalidOperationException>(() => ArchiveTimestampBuilder.AddArchiveTimestamp(
            blt, new TestTimestampClient(s_pinned, 33000), StringLimit, pdfA2Claim: true));

        AssertCannotBeRaised(ex);
        Assert.Contains("RFC 3161 timestamp token", ex.Message);
    }

    [Fact]
    public async Task Archive_timestamp_token_async_over_a_32767_byte_reserve_under_a_PdfA2_claim_says_the_reserve_cannot_be_raised()
    {
        var blt = BuildBLt(PdfConformance.PdfA2b);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ArchiveTimestampBuilder.AddArchiveTimestampAsync(
            blt, new TestTimestampClient(s_pinned, 33000), TestContext.Current.CancellationToken, StringLimit, pdfA2Claim: true));

        AssertCannotBeRaised(ex);
    }

    private sealed class CannedRevocationClient : IRevocationClient
    {
        public RevocationData GetRevocationData(X509Certificate2 certificate, X509Certificate2 issuer)
            => new() { Ocsp = s_cannedOcsp, Crl = s_cannedCrl };
    }
}
