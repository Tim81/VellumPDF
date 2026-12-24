// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Tests;

public sealed class SplitTagsTests
{
    // The pieces of a split share an element only under one parent (#285).
    [Fact]
    public void APieceUnderAnotherParent_startsAnElementOfItsOwn()
    {
        var box = new LayoutBox(10, 10, 180, 40);
        var whole = new ParagraphRenderer(new Paragraph("a\nb\nc\nd\ne\nf", new TextStyle { Font = Standard14.Helvetica, FontSize = 10 }));
        var result = whole.Layout(new LayoutContext(box));
        var (split, overflow) = ((ParagraphRenderer)result.SplitRenderer!, (ParagraphRenderer)result.OverflowRenderer!);
        Assert.Equal(LayoutResult.Outcome.Full, overflow.Layout(new LayoutContext(box)).Status);
        var (first, second) = (new PdfStructElem("Div"), new PdfStructElem("Div"));
        (split.ParentStructElem, overflow.ParentStructElem) = (first, second);
        using var pdf = new PdfDocument { Tagged = true };

        foreach (var piece in new[] { split, overflow })
        {
            var page = pdf.AddPage(new PdfRectangle(0, 0, 200, 100));
            var canvas = new PdfCanvas(page);
            piece.Draw(new DrawContext(canvas, new LayoutBox(0, 0, 200, 100), new RendererContext(page, pdf), pdf, page));
            canvas.Finish();
        }

        Assert.Single(first.Children);
        Assert.Single(second.Children);
    }
}
