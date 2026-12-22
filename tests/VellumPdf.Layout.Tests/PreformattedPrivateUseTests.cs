// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Signing;
using VellumPdf.TestSupport;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>A private-use character in a <see cref="Preformatted"/> under PDF/A-2a, where ISO
/// 19005-2, 6.2.11.7.3 asks for an ActualText the library does not write (#785).</summary>
public sealed class PreformattedPrivateUseTests
{
    // DejaVu Sans maps U+EF00, so under 2a only the private-use clause refuses it.
    private const string Mapped = "a\uEF00b";

    private static Document NewDoc(PdfConformance claim, string text)
    {
        var doc = NewDocument(claim);
        if (claim == PdfConformance.PdfA2a)
            doc.Language = "en-US";
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        doc.Add(new Preformatted(text, new TextStyle { FontRef = font }));
        return doc;
    }

    private static string Refused(Action save) => Assert.Throws<InvalidOperationException>(save).Message;

    private static string Expected(int scalar, int index, int line) =>
        $"Preformatted element 0 holds U+{scalar:X4} at index {index} of its text (line {line}), and the document claims PDF/A-2a. "
        + "ISO 19005-2:2011, 6.2.11.7.3 requires an ActualText entry for a character in the Private Use Area, and the library writes none. "
        + "Remove the character, or set Document.Conformance to PdfA2u or None.";

    // ── The three ranges, first and last of each. DejaVu Sans has no glyph for the supplementary
    // ones, so those also show that the check runs before the glyph check. ────────────────────

    [Theory]
    [InlineData(0xE000)]
    [InlineData(0xF8FF)]
    [InlineData(0xF0000)]
    [InlineData(0xFFFFD)]
    [InlineData(0x100000)]
    [InlineData(0x10FFFD)]
    public void APrivateUseScalar_isRefusedUnderPdfA2a_beforeAnyLayout(int scalar)
    {
        using var doc = NewDoc(PdfConformance.PdfA2a, "x\n a" + char.ConvertFromUtf32(scalar));
        using var ms = new MemoryStream();
        if (scalar > 0xFFFF)
            Assert.Equal(0, PreformattedSupport.Gid(PreformattedSupport.DejaVuPath, scalar));

        Assert.Equal(Expected(scalar, 4, 2), Refused(() => doc.Save(ms)));
        Assert.Equal(0, ms.Length);
        Assert.Empty(doc.Diagnostics);
    }

    [Fact]
    public void TheRefusedDocument_savesUnderPdfA2u_andVeraPdfAcceptsIt()
    {
        using var doc = NewDoc(PdfConformance.PdfA2a, Mapped);
        using var ms = new MemoryStream();
        Assert.NotEqual(0, PreformattedSupport.Gid(PreformattedSupport.DejaVuPath, 0xEF00));
        Assert.Equal(Expected(0xEF00, 1, 1), Refused(() => doc.Save(ms)));

        doc.Conformance = PdfConformance.PdfA2u;
        var pdf = PreformattedSupport.Save(doc);

        if (!ExternalTool.TryRun("verapdf", ["--version"], out _, out _, out _, out _))
            OracleGate.Unavailable("verapdf");
        var report = VeraPdf("2u", pdf);
        Assert.Contains("isCompliant=\"true\"", report, StringComparison.Ordinal);
    }

    // ── The entry-point matrix: seven save calls under the five claim settings ──────────────

    public static TheoryData<PdfConformance, string> Matrix()
    {
        var data = new TheoryData<PdfConformance, string>();
        foreach (var claim in new[] { PdfConformance.None, PdfConformance.PdfA2b, PdfConformance.PdfA2u, PdfConformance.PdfA2a, PdfConformance.PdfUA1 })
            foreach (var path in new[] { "Save", "SaveToPath", "SaveObjectStreams", "SaveAsync", "SaveAsyncToPath", "Sign", "SignAsync" })
                data.Add(claim, path);
        return data;
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task OnlyPdfA2a_refusesIt_onEverySavePath(PdfConformance claim, string path)
    {
        using var doc = NewDoc(claim, Mapped);
        using var dir = new TempDir();
        using var ms = new MemoryStream();
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=VellumPdf Test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        var settings = new PdfSignatureSettings { Certificate = cert };
        var file = dir.Path("out.pdf");
        var cancel = TestContext.Current.CancellationToken;

        async Task Run()
        {
            switch (path)
            {
                case "Save": doc.Save(ms); break;
                case "SaveToPath": doc.Save(file); break;
                case "SaveObjectStreams": doc.UseObjectStreams = true; doc.Save(ms); break;
                case "SaveAsync": await doc.SaveAsync(ms, cancel); break;
                case "SaveAsyncToPath": await doc.SaveAsync(file, cancel); break;
                case "Sign": doc.Sign(ms, settings); break;
                case "SignAsync": await doc.SignAsync(ms, settings, cancel); break;
                default: throw new ArgumentOutOfRangeException(nameof(path), path, null);
            }
        }

        var written = () => File.Exists(file) ? new FileInfo(file).Length : ms.Length;

        if (claim != PdfConformance.PdfA2a)
        {
            await Run();
            Assert.True(written() > 0);
            return;
        }

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(Run);
        Assert.Equal(Expected(0xEF00, 1, 1), ex.Message);
        Assert.Equal(0, written());
    }
}
