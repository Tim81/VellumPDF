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
/// A table a renderer of yours returns as its overflow while the same table, or the same renderer,
/// is also added to the document. The document reports the renderer it called, and that renderer
/// may have handed its layout to the table's twin; the run anchors it reports are the twin's, on
/// the lines the twin drew (#719).
/// </summary>
public sealed class RunAnchorCallerOverflowTests
{
    // Draws nothing, takes a 12 pt box on the page it is placed on and continues with the renderer it
    // was given. It reports no placement of its own, as a renderer of yours does not.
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

    // Every word a page draws, as page index, top of its line: where a destination must sit to be on a line
    // the document drew the word on.
    private static List<(int Page, double Top)> Drawn(byte[] pdf, string name) =>
    [
        .. PagePlacements(pdf)
            .SelectMany((page, i) => page
                .Where(p => p.Text.Contains("#" + name + "_", StringComparison.Ordinal))
                .Select(p => (i, p.Y + 10))),
    ];

    private static void AssertOnADrawnLine(byte[] pdf, string name)
    {
        var dest = Dests(pdf)[name];
        Assert.Contains(Drawn(pdf, name), d => d.Page == dest.Page && Math.Abs(d.Top - dest.Top) < 1e-4);
    }

    [Fact]
    public void ATableAlsoAdded_hasEveryRunDestinationOnALineItDrew()
    {
        using var doc = NewPage(width: 220);
        var table = Table("c", 3);
        doc.Add(new Banner(new TableRenderer(table)));
        doc.Add(table);

        var pdf = LinkSupport.Save(doc);

        foreach (var name in new[] { "c0", "c1", "c2" })
            AssertOnADrawnLine(pdf, name);
    }

    [Fact]
    public void ATableAddedFirst_andThenInTheOverflow_hasEveryRunDestinationOnALineItDrew()
    {
        using var doc = NewPage(width: 220);
        var table = Table("d", 3);
        doc.Add(table);
        doc.Add(new Banner(new TableRenderer(table)));

        var pdf = LinkSupport.Save(doc);

        foreach (var name in new[] { "d0", "d1", "d2" })
            AssertOnADrawnLine(pdf, name);
    }

    [Fact]
    public void ARendererInTheOverflowAndAddedDirectly_hasEveryRunDestinationOnALineItDrew()
    {
        using var doc = NewPage(width: 220);
        var renderer = new TableRenderer(Table("f", 3));
        doc.Add(new Banner(renderer));
        doc.Add(renderer);

        var pdf = LinkSupport.Save(doc);

        foreach (var name in new[] { "f0", "f1", "f2" })
            AssertOnADrawnLine(pdf, name);
    }

    [Fact]
    public void ARendererInTheOverflowAndAddedDirectly_withAPageReference_hasEveryRunDestinationOnALineItDrew()
    {
        using var doc = NewPage(width: 220);
        var renderer = new TableRenderer(Table("g", 3));
        doc.Add(new Paragraph([new TextRun("on page ", C), TextRun.PageReference("g2", C)]));
        doc.Add(new Banner(renderer));
        doc.Add(renderer);

        var pdf = LinkSupport.Save(doc);

        foreach (var name in new[] { "g0", "g1", "g2" })
            AssertOnADrawnLine(pdf, name);
    }

    [Fact]
    public void ARendererInTheOverflowAndAddedOnALaterPage_hasEveryRunDestinationOnALineItDrew()
    {
        using var doc = NewPage(width: 220);
        var renderer = new TableRenderer(Table("h", 3));
        doc.Add(new Paragraph([new TextRun("on page ", C), TextRun.PageReference("h2", C)]));
        doc.Add(new Banner(renderer));
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("filler", C));
        doc.Add(renderer);

        var pdf = LinkSupport.Save(doc);

        foreach (var name in new[] { "h0", "h1", "h2" })
            AssertOnADrawnLine(pdf, name);
        var h0 = Dests(pdf)["h0"];
        Assert.Equal(1, h0.Page);
        Assert.Equal(180, h0.Top, 4);
    }
}
