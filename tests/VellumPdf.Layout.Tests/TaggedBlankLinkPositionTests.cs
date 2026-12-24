// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A link with nothing to describe it, by where it is drawn (ISO 14289-1, 7.18.1 and 7.18.5): refused where a
/// piece of it is on the page, and saved as an untagged annotation where none is.
/// </summary>
public sealed class TaggedBlankLinkPositionTests
{
    private const double PageWidth = 360;
    private const string Blank = "\u00A0";

    // Lays the inner renderer out from x, wherever the flow would put it.
    private sealed class At(IRenderer inner, double x) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            var area = context.Area;
            inner.Layout(new LayoutContext(new LayoutBox(x, area.Y, 200, area.Height)));
            return LayoutResult.Full(new LayoutBox(area.X, area.Y, area.Width, 30));
        }

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    private static TextStyle Link(EmbeddedFontHandle font, double size = 11) =>
        new() { FontRef = font, FontSize = size, LinkUri = " " };

    private static byte[] Save(Func<EmbeddedFontHandle, IRenderer> build)
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.PageSize = new PdfRectangle(0, 0, PageWidth, 300);
        doc.Margins = new EdgeInsets(20);
        doc.Info.Title = "t";
        doc.Language = "en-US";
        doc.Add(build(doc.UseTrueTypeFont(DejaVuBytes)));
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static void SavedUntagged(byte[] bytes)
    {
        var read = new TaggedLinkSupport(bytes);
        var annotation = Assert.Single(read.Annotations());
        Assert.Null(read.Contents(annotation));
        Assert.Contains("/URI ( )", read[annotation], StringComparison.Ordinal);
        Assert.DoesNotContain("/StructParent", read[annotation], StringComparison.Ordinal);
        Assert.Empty(read.LinkElements());
        Assert.DoesNotContain(FailedRules(VeraPdf("ua1", bytes)), r => r.StartsWith("7.18", StringComparison.Ordinal));
    }

    private static void Refused(Func<EmbeddedFontHandle, IRenderer> build) =>
        Assert.Contains(
            "This document cannot be saved again",
            Assert.Throws<InvalidOperationException>(() => Save(build)).Message);

    private static IRenderer Text(params TextRun[] runs) => new ParagraphRenderer(new Paragraph(runs));

    // Wholly left of the page, wholly right of it, and starting on its right edge.
    [Theory]
    [InlineData(-200)]
    [InlineData(500)]
    [InlineData(PageWidth)]
    public void ABlankLinkOffThePageIsSaved(double x) =>
        SavedUntagged(Save(font => new At(Text(new TextRun(Blank, Link(font))), x)));

    [Fact]
    public void ABlankLinkThatReachesOntoThePageIsRefused() =>
        Refused(font => new At(Text(new TextRun(Blank, Link(font))), PageWidth - 1));

    // One link of two pieces: one on the page decides, whichever comes first.
    [Theory]
    [InlineData("off, then on")]
    [InlineData("on, then off")]
    public void ABlankLinkWithOnePieceOnThePageIsRefused(string order) =>
        Refused(font =>
        {
            var width = Link(font).MeasureString(Blank);
            var x = order == "off, then on" ? -width : PageWidth - width;
            return new At(Text(new TextRun(Blank, Link(font)), new TextRun(Blank, Link(font, 12))), x);
        });

    private static IRenderer OneCell(Cell cell, double x)
    {
        var table = new TableElement();
        table.SetColumnWidths(100);
        table.AddRow().AddCell(cell);
        return new At(new TableRenderer(table), x);
    }

    [Fact]
    public void ABlankLinkInACellOfRunsOffThePageIsSaved() =>
        SavedUntagged(Save(font => OneCell(new Cell([new(Blank, Link(font))]), -200)));

    // A string cell's is left out wherever it lies.
    [Theory]
    [InlineData(-200)]
    [InlineData(20)]
    public void ABlankLinkInAStringCellIsNotWritten(double x)
    {
        var bytes = Save(font => OneCell(new Cell(Blank) { Style = Link(font) }, x));

        Assert.Empty(new TaggedLinkSupport(bytes).Annotations());
    }

    // Only a link to a URI is exempt: one to an anchor has no untagged form to be written as.
    [Theory]
    [InlineData(-200)]
    [InlineData(20)]
    public void ABlankAnchorInACellIsRefusedOnAndOffThePage(double x)
    {
        var refused = Assert.Throws<InvalidOperationException>(() => Save(font => OneCell(
            new Cell(Blank) { Style = new TextStyle { FontRef = font, FontSize = 11, LinkAnchor = " " } }, x)));

        Assert.Equal(
            "Table row 0, cell 0: the link to the anchor \" \" has no text to describe it and its LinkAnchor is blank, " +
            "and under a PDF/UA-1 claim every link carries a description (ISO 14289-1, 7.18.5). This document cannot " +
            "be saved again; build a new one that gives LinkAnchor the name of an anchor that an element of the " +
            "document holds.",
            refused.Message);
    }
}
