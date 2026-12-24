// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Tests;

/// <summary>A caller's renderer that builds its own tree and stamps no page on the leaf (#904).</summary>
public sealed class McidWithoutPageLayoutTests
{
    private sealed class Unstamped(bool stamp, bool tree = true) : IRenderer
    {
        public LayoutResult Layout(LayoutContext ctx) => LayoutResult.Full(ctx.Area.WithHeight(20));

        public void Draw(DrawContext ctx)
        {
            var mcid = ctx.Canvas.BeginMarkedContent("P");
            ctx.Canvas.EndMarkedContent();
            var leaf = new PdfStructElem("P") { Mcid = mcid };
            if (stamp)
                ctx.StampStructElemPage(leaf);
            var sect = new PdfStructElem("Sect");
            sect.AddChild(leaf);
            if (tree)
                ctx.RegisterStructElemTree(sect);
            else
                ctx.RegisterStructElem(sect);
        }
    }

    [Fact]
    public void ABuiltInRendererDrawnThroughAContextWithNoPageIsRefused()
    {
        using var pdf = new PdfDocument { Tagged = true, Language = "en" };
        var page = pdf.AddPage(new PdfRectangle(0, 0, 300, 400));
        var box = new LayoutBox(0, 0, 300, 400);
        var renderer = new ParagraphRenderer(new Paragraph("x"));
        renderer.Layout(new LayoutContext(box));
        var canvas = new PdfCanvas(page);
        renderer.Draw(new DrawContext(canvas, box, new RendererContext(page, pdf), pdf, null!));
        canvas.Finish();
        using var ms = new MemoryStream();

        var refusal = Assert.Throws<InvalidOperationException>(() => pdf.Save(ms));

        Assert.StartsWith("The P structure element with Mcid 0 has no Page.", refusal.Message, StringComparison.Ordinal);
        Assert.Equal(0, ms.Length);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALeafThatWasNotStampedIsRefused(bool tree)
    {
        using var doc = new Document { Tagged = true, Language = "en" };
        doc.Add(new Unstamped(stamp: false, tree));
        using var ms = new MemoryStream();

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(ms));

        Assert.StartsWith("The P structure element with Mcid 0 has no Page.", refusal.Message, StringComparison.Ordinal);
        Assert.Equal(0, ms.Length);
    }

    [Fact]
    public void AStampedLeafIsSaved()
    {
        using var doc = new Document { Tagged = true, Language = "en" };
        doc.Add(new Unstamped(stamp: true));
        using var ms = new MemoryStream();

        doc.Save(ms);

        Assert.NotEqual(0, ms.Length);
    }
}
