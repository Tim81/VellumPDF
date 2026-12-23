// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Images;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A <see cref="DrawContext"/> or <see cref="RendererContext"/> built on a page that another document returned (#851).
/// </summary>
public sealed class ForeignPageContextTests
{
    private static PdfDocument New(bool tagged = true)
    {
        var d = new PdfDocument
        {
            Timestamp = new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero),
            DocumentId = new byte[16],
            Tagged = tagged,
        };
        return d;
    }

    private static byte[] Write(PdfDocument d)
    {
        using var ms = new MemoryStream();
        d.Save(ms);
        return ms.ToArray();
    }

    private static byte[] Untouched()
    {
        var d = New();
        d.AddPage();
        return Write(d);
    }

    private static DrawContext Context(PdfDocument document, PdfPage page) =>
        new(new PdfCanvas(page), new LayoutBox(0, 0, 595, 842), new RendererContext(page, document), document, page);

    [Fact]
    public void AStructureElementWithAnMcidIsRefusedAndTheOtherDocumentIsUnchanged()
    {
        var lender = New();
        var foreign = lender.AddPage();
        var d = New();
        d.AddPage();
        Context(d, foreign).RegisterStructElem(new PdfStructElem("P") { Mcid = 0 });

        Assert.Throws<InvalidOperationException>(() => Write(d));

        Assert.Equal(Untouched(), Write(lender));
    }

    [Fact]
    public void AStampedGroupingElementLeavesTheOtherDocumentUnchanged()
    {
        var lender = New();
        var foreign = lender.AddPage();
        var d = New();
        d.AddPage();
        var context = Context(d, foreign);
        var group = new PdfStructElem("Sect");
        context.StampStructElemPage(group);
        context.RegisterStructElemTree(group);

        Assert.NotEmpty(Write(d));

        Assert.Same(foreign, group.Page);
        Assert.Equal(Untouched(), Write(lender));
    }

    [Fact]
    public void AnImageRegisteredThroughTheContextLeavesTheOtherDocumentUnchanged()
    {
        var lender = New();
        var foreign = lender.AddPage();
        var d = New();
        d.AddPage();
        var image = PngImageLoader.Load(Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII="));
        new RendererContext(foreign, d).RegisterImageXObject(image);

        Assert.NotEmpty(Write(d));

        Assert.Equal(Untouched(), Write(lender));
    }
}
