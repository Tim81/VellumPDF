// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using VellumPdf.TestSupport.Matrix;
using static VellumPdf.Layout.Tests.FontReportSupport;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Layout.Tests;

// The limits of ISO 19005-2, 6.1.13 from a Layout document (#666).
public sealed class PdfALimitTests
{
    private const string PageMessage =
        "PageSize is 20000 by 842 units. The document claims PDF/A-2b, and ISO 19005-2, 6.1.13 allows a page side " +
        "of 3 to 14400 units, so the saved file would not comply. Choose a smaller page size, or set Conformance to None.";

    private static LayoutDocument WithPage(PdfConformance claim, double width, double height, double margin = 72)
    {
        var doc = NewDocument(claim);
        doc.PageSize = new PdfRectangle(0, 0, width, height);
        doc.Margins = new EdgeInsets(margin);
        doc.Add(new Paragraph("x", new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 9 }));
        return doc;
    }

    [Fact]
    public async Task APageSizeOverTheLimitIsRefusedBeforeTheLayoutOnEveryPath()
    {
        using var doc = WithPage(PdfConformance.PdfA2b, 20000, 842);
        using var ms = new MemoryStream();
        var path = Path.Combine(Path.GetTempPath(), $"vellum_limit_{Guid.NewGuid():N}.pdf");

        Assert.Equal(PageMessage, Assert.Throws<InvalidOperationException>(() => doc.Save(ms)).Message);
        Assert.Equal(PageMessage, Assert.Throws<InvalidOperationException>(() => doc.Save(path)).Message);
        Assert.Equal(PageMessage, (await Assert.ThrowsAsync<InvalidOperationException>(
            () => doc.SaveAsync(ms, TestContext.Current.CancellationToken))).Message);
        Assert.Equal(PageMessage, (await Assert.ThrowsAsync<InvalidOperationException>(
            () => doc.SaveAsync(path, TestContext.Current.CancellationToken))).Message);
        Assert.Equal(PageMessage, Assert.Throws<InvalidOperationException>(() => doc.PrepareForSigning(new())).Message);
        Assert.Equal(0, ms.Length);
        Assert.False(File.Exists(path));

        // The layout did not start, so the corrected size saves.
        doc.PageSize = new PdfRectangle(0, 0, 14400, 842);
        doc.Save(ms);
        Assert.NotEqual(0, ms.Length);
    }

    // A size or margins the layout refuses whatever the claim is keep that exception.
    [Theory]
    [InlineData(0, 842, 72)]
    [InlineData(2, 842, 72)]
    [InlineData(20000, 100, 72)]
    [InlineData(double.PositiveInfinity, 842, 72)]
    public void APageSizeTheLayoutRefusesKeepsItsException(double width, double height, double margin)
    {
        using var plain = WithPage(PdfConformance.None, width, height, margin);
        using var claimed = WithPage(PdfConformance.PdfA2b, width, height, margin);
        var expected = Record.Exception(() => plain.Save(new MemoryStream()));

        Assert.NotNull(expected);
        Assert.IsType(expected.GetType(), Record.Exception(() => claimed.Save(new MemoryStream())));
    }

    private sealed class DeepNesting : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => LayoutResult.Full(context.Area);

        public void Draw(DrawContext context)
        {
            for (var i = 0; i < 29; i++)
                context.Canvas.SaveState();
            for (var i = 0; i < 29; i++)
                context.Canvas.RestoreState();
        }
    }

    // A refusal that only the save can see comes after the layout, so it says that the document is spent.
    [Fact]
    public void ARefusalAfterTheLayoutSaysTheDocumentCannotBeSavedAgain()
    {
        using var doc = NewDocument(PdfConformance.PdfA2b);
        doc.Add(new DeepNesting());

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));
        Assert.Equal(
            "Page 1 nests q operators 29 deep. The document claims PDF/A-2b, and ISO 19005-2, 6.1.13 allows q and Q " +
            "to nest at most 28 deep, so the saved file would not comply. Draw the page again on a new PdfCanvas, " +
            "calling RestoreState before the next SaveState, or set Conformance to None. This Document cannot be " +
            "saved again, so build a new one with the corrected value.",
            refusal.Message);
        Assert.Contains("cannot be saved again", Assert.Throws<InvalidOperationException>(
            () => doc.Save(new MemoryStream())).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AStringRefusedAfterTheLayoutSaysTheDocumentCannotBeSavedAgain()
    {
        using var doc = WithPage(PdfConformance.PdfA2b, 595, 842);
        doc.Info.Title = new string('a', 32768);

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));

        Assert.Equal(
            "The document information Title is 32768 bytes as written. The document claims PDF/A-2b, and ISO 19005-2, " +
            "6.1.13 allows no string longer than 32767 bytes, so the saved file would not comply. Set a shorter " +
            "Info.Title, or set Conformance to None. This Document cannot be saved again, so build a new one with the " +
            "corrected value.",
            refusal.Message);
    }

    private sealed class LongTag : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => LayoutResult.Full(context.Area);

        public void Draw(DrawContext context)
        {
            context.Canvas.BeginMarkedContent(new string('t', 128));
            context.Canvas.EndMarkedContent();
        }
    }

    // The refusals for names come after the layout too.
    [Fact]
    public void ANameRefusalAfterTheLayoutNamesThePageAndSaysTheDocumentCannotBeSavedAgain()
    {
        using var doc = WithPage(PdfConformance.PdfA2b, 595, 842);
        doc.Add(new PageBreak());
        doc.Add(new LongTag());

        var refusal = Assert.Throws<ArgumentException>(() => doc.Save(new MemoryStream()));

        Assert.Equal(
            "Page 2 has the marked-content tag 'tttttttttttttttttttttttttttttttttttttttt...' of 128 bytes. The " +
            "document claims PDF/A-2b, and ISO 19005-2, 6.1.13 allows no name longer than 127 bytes, so the saved " +
            "file would not comply. Draw the page again on a new PdfCanvas with a shorter tag, or set Conformance " +
            "to None. This Document cannot be saved again, so build a new one with the corrected value. " +
            "(Parameter 'tag')",
            refusal.Message);
    }

    public static TheoryData<PdfConformance, SaveCall, SaveSettings> Cells() => SaveMatrix.LayoutCells();

    [Theory]
    [MemberData(nameof(Cells))]
    public Task EverySavePathRefusesThePageSizeUnderAPdfAClaimAndNoOther(
        PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunLayout(c => WithPage(c, 20000, 842), claim, call, settings, outcome =>
        {
            var pdfA = claim is PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a;
            var expected = SaveMatrix.ExpectedRefusal(claim, call, settings)
                ?? (pdfA ? typeof(InvalidOperationException) : null);
            Assert.Equal(expected, outcome.Refusal?.GetType());
            if (expected is not null)
                Assert.Equal(0, outcome.BytesWritten);
            // Where no rule of the save call refuses, the refusal is the limit's.
            if (expected is not null && SaveMatrix.ExpectedRefusal(claim, call, settings) is null)
                Assert.Contains("6.1.13", outcome.Refusal!.Message, StringComparison.Ordinal);
        },
        builderRefusal: SaveMatrix.ExpectedRefusal(claim, call, settings) is null
            && claim is PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a
                ? typeof(InvalidOperationException)
                : null);
}
