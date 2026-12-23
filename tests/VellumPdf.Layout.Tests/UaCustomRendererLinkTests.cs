// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// What a PDF/UA-1 save does with a link a caller's renderer adds with
/// <see cref="DrawContext.AddUriLinkAnnotation"/> (#745): a <c>Link</c> element at the root of the structure tree and a
/// description, and a refusal where there is nothing to describe the link with.
/// </summary>
public sealed class UaCustomRendererLinkTests
{
    private const string Uri = "https://example.com/a";

    private sealed class Linker(LayoutBox box, string? uri) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) =>
            LayoutResult.Full(new LayoutBox(context.Area.X, context.Area.Y, context.Area.Width, 12));

        public void Draw(DrawContext context) => context.AddUriLinkAnnotation(box, uri!);
    }

    private static readonly LayoutBox OnThePage = new(20, 20, 100, 12);

    private static Document New(PdfConformance claim)
    {
        var doc = new Document { PageSize = new PdfRectangle(0, 0, 300, 400), Margins = new EdgeInsets(10), Conformance = claim };
        doc.Info.Title = "t";
        doc.Language = "en-US";
        return doc;
    }

    private static byte[] Save(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    [Fact]
    public void UnderPdfUa1_theLinkIsAnElementWithAnObjectReferenceAndTheCleanedUriAsContents()
    {
        using var doc = New(PdfConformance.PdfUA1);
        doc.Add(new Linker(OnThePage, " https://example.com/a\t"));
        var bytes = Save(doc);

        var file = new TaggedLinkSupport(bytes);
        var annotation = Assert.Single(file.Annotations());
        var element = Assert.Single(file.LinkElements());
        Assert.Equal(["obj:" + annotation], file.Kids(element));
        Assert.Equal(Uri, file.Contents(annotation));
        Assert.Contains("/StructParent", file[annotation], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfA2b)]
    public void WithoutPdfUa1_theLinkIsTheAnnotationAlone(PdfConformance claim)
    {
        using var doc = New(claim);
        doc.Add(new Linker(OnThePage, Uri));

        var file = new TaggedLinkSupport(Save(doc));
        var annotation = Assert.Single(file.Annotations());
        Assert.Empty(file.LinkElements());
        Assert.Null(file.Contents(annotation));
    }

    // Outside the page, or touching its edge: ISO 14289-1, 7.18.1 exempts it, and it is written as it was.
    [Theory]
    [InlineData(300, 20)]
    [InlineData(400, 20)]
    [InlineData(20, 400)]
    public void UnderPdfUa1_aBoxThatMissesThePageGetsNoElement(double x, double y)
    {
        using var doc = New(PdfConformance.PdfUA1);
        doc.Add(new Linker(new LayoutBox(x, y, 100, 12), ""));

        var file = new TaggedLinkSupport(Save(doc));
        var annotation = Assert.Single(file.Annotations());
        Assert.Empty(file.LinkElements());
        Assert.Null(file.Contents(annotation));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t")]
    public void UnderPdfUa1_aBlankUriIsRefusedBySave(string? uri)
    {
        using var doc = New(PdfConformance.PdfUA1);
        doc.Add(new Linker(OnThePage, uri));

        var message = Assert.Throws<InvalidOperationException>(() => Save(doc)).Message;
        Assert.Contains("7.18.5", message, StringComparison.Ordinal);
        Assert.Contains("AddUriLinkAnnotation was given a blank URI", message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnderPdfUa1_twoCallsMakeTwoElementsInCallOrder()
    {
        using var doc = New(PdfConformance.PdfUA1);
        doc.Add(new Linker(OnThePage, "https://example.com/first"));
        doc.Add(new Linker(new LayoutBox(20, 60, 100, 12), "https://example.com/second"));

        var file = new TaggedLinkSupport(Save(doc));
        Assert.Equal(
            ["https://example.com/first", "https://example.com/second"],
            file.Annotations().Select(file.Contents));
        Assert.Equal(2, file.LinkElements().Count);
    }

    [Fact]
    public void UnderPdfUa1_aLinkInATableCellRunIsRefusedBySave()
    {
        using var doc = New(PdfConformance.PdfUA1);
        var font = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
        var table = new TableElement();
        table.AddRow().AddCell(new Cell([new TextRun("go", new TextStyle { FontRef = font, FontSize = 11, LinkUri = Uri })]));
        doc.Add(table);

        var message = Assert.Throws<InvalidOperationException>(() => Save(doc)).Message;
        Assert.Contains($"The link to the URI '{Uri}' on page 1,", message, StringComparison.Ordinal);
        Assert.Contains("The link is in a table cell", message, StringComparison.Ordinal);
    }
}
