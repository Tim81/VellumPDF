// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.RunAnchorSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A run in an element that a renderer of yours draws, and that the document does not hold, is
/// ignored, also when the document places a piece of that element itself: the piece the renderer
/// hands back as its split or its overflow is a built-in renderer the document reports, and the
/// plan registers a run only in the element it found the run in (#719). Each document holds an
/// element anchor, so the document collects placements.
/// </summary>
public sealed class RunAnchorHiddenRunTests
{
    // Draws nothing, takes a 12 pt box and continues with the renderer it was given.
    private sealed class Banner(IRenderer rest) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            var area = context.Area;
            return LayoutResult.Partial(new LayoutBox(area.X, area.Y, area.Width, 12), new Piece(), rest);
        }

        public void Draw(DrawContext context) { }

        private sealed class Piece : IRenderer
        {
            public LayoutResult Layout(LayoutContext context) =>
                LayoutResult.Full(new LayoutBox(context.Area.X, context.Area.Y, context.Area.Width, 12));

            public void Draw(DrawContext context) { }
        }
    }

    private sealed class Hider(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    private static Paragraph Z() => new("z-anchor", C) { Anchor = "z" };

    private static TableElement Table(string prefix, int rows)
    {
        var table = new TableElement { DefaultCellStyle = C }.SetColumnWidths(150);
        for (var r = 0; r < rows; r++)
        {
            table.AddRow().AddCell(
                new Cell([new TextRun("#" + prefix + r + "_ w", C) { Anchor = prefix + r }]) { Padding = new EdgeInsets(0) });
        }

        return table;
    }

    private static ListElement List(string prefix, int items)
    {
        var list = new ListElement();
        for (var i = 0; i < items; i++)
            list.Add(new ListItem([new TextRun("#" + prefix + i + "_ w", C) { Anchor = prefix + i }]));
        return list;
    }

    private static Paragraph Words200(string name)
    {
        var before = string.Concat(Enumerable.Range(0, 150).Select(k => "w" + k + " "));
        var after = string.Concat(Enumerable.Range(151, 49).Select(k => "w" + k + " "));
        return new Paragraph([new TextRun(before, C), new TextRun("w150 ", C) { Anchor = name }, new TextRun(after, C)]);
    }

    private static void AssertOnlyZ(byte[] pdf) => Assert.Equal(["z"], Dests(pdf).Keys.ToArray());

    [Fact]
    public void ATableInTheOverflow_withAnotherAnchorInTheDocument_hasNoRunDestination()
    {
        using var doc = NewPage(width: 220);
        doc.Add(Z());
        doc.Add(new Banner(new TableRenderer(Table("a", 3))));

        AssertOnlyZ(LinkSupport.Save(doc));
    }

    [Fact]
    public void ATableInTheOverflow_withAPageReferenceInTheDocument_hasNoRunDestination()
    {
        using var doc = NewPage(width: 220);
        doc.Add(new Paragraph([new TextRun("on page ", C), TextRun.PageReference("z", C)]));
        doc.Add(Z());
        doc.Add(new Banner(new TableRenderer(Table("a", 3))));

        AssertOnlyZ(LinkSupport.Save(doc));
    }

    [Fact]
    public void AParagraphInTheOverflow_withAnotherAnchorInTheDocument_hasNoRunDestination()
    {
        using var doc = NewPage(width: 220);
        doc.Add(Z());
        doc.Add(new Banner(new ParagraphRenderer(Anchored(3, 1, "b0"))));

        AssertOnlyZ(LinkSupport.Save(doc));
    }

    [Fact]
    public void AListInTheOverflow_withAnotherAnchorInTheDocument_hasNoRunDestination()
    {
        using var doc = NewPage(width: 220);
        doc.Add(Z());
        doc.Add(new Banner(new ListRenderer(List("l", 3))));

        AssertOnlyZ(LinkSupport.Save(doc));
    }

    [Fact]
    public void ATableThatSplits_inARendererOfYours_hasNoRunDestination()
    {
        using var doc = NewPage(width: 220);
        doc.Add(Z());
        doc.Add(new Hider(new TableRenderer(Table("t", 30))));

        AssertOnlyZ(LinkSupport.Save(doc));
    }

    [Fact]
    public void AListThatSplits_inARendererOfYours_hasNoRunDestination()
    {
        using var doc = NewPage(width: 220);
        doc.Add(Z());
        doc.Add(new Hider(new ListRenderer(List("s", 30))));

        AssertOnlyZ(LinkSupport.Save(doc));
    }

    [Theory]
    [InlineData("w3")]
    [InlineData("w150")]
    public void AParagraphThatWraps_inARendererOfYours_hasNoRunDestination(string name)
    {
        using var doc = NewPage(width: 220);
        doc.Add(Z());
        doc.Add(new Hider(new ParagraphRenderer(Words200(name))));

        AssertOnlyZ(LinkSupport.Save(doc));
    }

    [Fact]
    public void AParagraphThatHoldsTheNameOfAHiddenTableRun_keepsItsDestination()
    {
        using var doc = NewPage(width: 220);
        doc.Add(new Paragraph([new TextRun("on page ", C), TextRun.PageReference("a0", C)]));
        doc.Add(new Banner(new TableRenderer(Table("a", 3))));
        doc.Add(new Paragraph("#a0_ para", C) { Anchor = "a0" });

        var pdf = LinkSupport.Save(doc);

        Assert.Equal(["a0"], Dests(pdf).Keys.ToArray());
        AssertAt(pdf, "a0", "#a0_ para");
    }

    [Fact]
    public void AParagraphThatHoldsTheNameOfAHiddenSplitTableRun_keepsItsDestination()
    {
        using var doc = NewPage(width: 220);
        doc.Add(new Hider(new TableRenderer(Table("ht", 30))));
        doc.Add(new Paragraph("#ht0_ para", C) { Anchor = "ht0" });

        var pdf = LinkSupport.Save(doc);

        Assert.Equal(["ht0"], Dests(pdf).Keys.ToArray());
        AssertAt(pdf, "ht0", "#ht0_ para");
    }

    [Fact]
    public void AParagraphThatHoldsTheNameOfAHiddenSplitListRun_keepsItsDestination()
    {
        using var doc = NewPage(width: 220);
        doc.Add(new Hider(new ListRenderer(List("hl", 30))));
        doc.Add(new Paragraph("#hl0_ para", C) { Anchor = "hl0" });

        var pdf = LinkSupport.Save(doc);

        Assert.Equal(["hl0"], Dests(pdf).Keys.ToArray());
        AssertAt(pdf, "hl0", "#hl0_ para");
    }
}
