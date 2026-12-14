// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;
using static VellumPdf.Layout.Tests.LinkSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #825: where a renderer started past its first row or item places the anchor, and where it does
/// not. The renderer the plan walked, and the twin the document lays it out as, place it; a piece
/// that a caller splits off a renderer of theirs and adds is refused, as it was.
/// </summary>
public sealed class AnchorStartOriginTests
{
    private static Paragraph Reference() =>
        new([new TextRun("see ", Style()), TextRun.PageReference("a", Style()), new TextRun(" go", Style(anchor: "a"))]);

    private static IRenderer Piece(IRenderer renderer)
    {
        var result = renderer.Layout(new LayoutContext(new LayoutBox(10, 10, 280, 150)));
        Assert.Equal(LayoutResult.Outcome.Partial, result.Status);
        return result.SplitRenderer!;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APieceTheCallerSplitsOffARendererStartedAtItem2_isRefusedAsNeverPlaced(bool table)
    {
        IRenderer started;
        if (table)
            started = new TableRenderer(AnchorStartIndexTests.Table(60, null), 2);
        else
        {
            var list = new ListElement { Anchor = "a" };
            for (var i = 0; i < 60; i++) list.Add($"item{i}", Style());
            started = new ListRenderer(list, 2);
        }

        var doc = ShortPage();
        doc.Add(Reference());
        doc.Add(Piece(started));

        var message = Assert.Throws<InvalidOperationException>(() => Save(doc)).Message;

        Assert.Contains("The anchor \"a\" on", message, StringComparison.Ordinal);
        Assert.Contains("was never placed", message, StringComparison.Ordinal);
        Assert.Contains("no drawn part of that element holds its destination", message, StringComparison.Ordinal);
    }

    // The document lays a table out as its twin once a limit on continuations is near, and the twin
    // is another instance, so it has to carry the renderer the plan walked.
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void ATableLaidOutAsItsContinuationTwin_startedAtRow2_stillPlacesItsAnchor(int limit)
    {
        var renderer = new DocumentRenderer(
            PlacementLoopSupport.NewPdf(), new PdfRectangle(0, 0, 300, 400), new EdgeInsets(10))
        {
            ContinuationLimit = limit,
        };
        renderer.Add(new ParagraphRenderer(Reference()));
        renderer.Add(new TableRenderer(AnchorStartIndexTests.Table(30, null, lines: 8), 2));

        var (named, pairs) = AnchorStartIndexTests.Dests(PlacementLoopSupport.Render(renderer));

        Assert.Equal(1, pairs);
        Assert.Equal(0, named["a"].Page);
    }

    private sealed class Gap : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) =>
            LayoutResult.Full(new LayoutBox(context.Area.X, context.Area.Y, context.Area.Width, 0));

        public void Draw(DrawContext context)
        {
        }
    }

    // A renderer of the caller's in the document makes every list lay out as its twin, which is
    // another instance and has to carry the renderer the plan walked.
    [Theory]
    [InlineData(4)]
    [InlineData(60)]
    public void AListLaidOutAsItsTwin_startedAtItem2_stillPlacesItsAnchor(int items)
    {
        var list = new ListElement { Anchor = "a" };
        for (var i = 0; i < items; i++) list.Add($"item{i}", Style());
        var doc = ShortPage();
        doc.Add(Reference());
        doc.Add(new Gap());
        doc.Add(new ListRenderer(list, 2));

        var (named, pairs) = AnchorStartIndexTests.Dests(Save(doc));

        Assert.Equal(1, pairs);
        Assert.Equal(0, named["a"].Page);
    }
}
