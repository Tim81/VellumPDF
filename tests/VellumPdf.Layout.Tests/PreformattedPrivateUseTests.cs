// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.TestSupport;
using VellumPdf.TestSupport.Matrix;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>A private-use character in a <see cref="Preformatted"/> under PDF/A-2a, where ISO
/// 19005-2, 6.2.11.7.3 asks for an ActualText a block cannot carry (#785).</summary>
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
        + "ISO 19005-2:2011, 6.2.11.7.3 requires an ActualText entry for a character in the Private Use Area, and a Preformatted block cannot give one. "
        + "Put the character in a TextRun of a Paragraph with ActualText set, remove it, or set Document.Conformance to PdfA2u or None.";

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
        Assert.Contains(
            PreformattedSupport.HexOf(PreformattedSupport.DejaVuPath, Mapped),
            Assert.Single(PreformattedSupport.PageContents(pdf)),
            StringComparison.Ordinal);

        if (!ExternalTool.TryRun("verapdf", ["--version"], out _, out _, out _, out _))
            OracleGate.Unavailable("verapdf");
        var report = VeraPdf("2u", pdf);
        Assert.Contains("isCompliant=\"true\"", report, StringComparison.Ordinal);
    }

    // ── The entry-point matrix: seven save calls under the five claim settings ──────────────

    public static TheoryData<PdfConformance, SaveCall, SaveSettings> Matrix()
    {
        (SaveCall Call, SaveSettings Settings)[] paths =
        [
            (SaveCall.Save, SaveSettings.None), (SaveCall.SaveToPath, SaveSettings.None),
            (SaveCall.Save, SaveSettings.ObjectStreams), (SaveCall.SaveAsync, SaveSettings.None),
            (SaveCall.SaveAsyncToPath, SaveSettings.None), (SaveCall.Sign, SaveSettings.None),
            (SaveCall.SignAsync, SaveSettings.None),
        ];
        var data = new TheoryData<PdfConformance, SaveCall, SaveSettings>();
        foreach (var claim in SaveMatrix.Claims)
            foreach (var (call, settings) in paths)
                data.Add(claim, call, settings);
        return data;
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public Task OnlyPdfA2a_refusesIt_onEverySavePath(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunLayout(c => NewDoc(c, Mapped), claim, call, settings, outcome =>
        {
            if (claim != PdfConformance.PdfA2a)
            {
                Assert.Null(outcome.Refusal);
                Assert.True(outcome.BytesWritten > 0);
                return;
            }

            var ex = Assert.IsType<InvalidOperationException>(outcome.Refusal);
            Assert.Equal(Expected(0xEF00, 1, 1), ex.Message);
            Assert.Equal(0, outcome.BytesWritten);
        }, builderRefusal: claim == PdfConformance.PdfA2a ? typeof(InvalidOperationException) : null);
}
