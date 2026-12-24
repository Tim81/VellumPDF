// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>A cut table row is continued only at the width it was cut at (#914).</summary>
public sealed class TableCutRowWidthTests
{
    private const int Limit = 40;

    private const string NotConverging =
        "A single element needed more than 50000 page continuations, so its layout is not converging. " +
        "Either an overflow renderer never advances, or the element genuinely spans more pages than one " +
        "element may and should be split into several, or its height sits within a rounding error of the " +
        "content area, so pagination refuses and accepts it by turns.";

    // Gives the table it forwards to the width that its page has in the list, the list over again
    // where `cycle` is set and its last width for the later pages otherwise.
    private sealed class Widths(IRenderer inner, double[] widths, bool cycle, int page = 0) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            var width = widths[cycle ? page % widths.Length : Math.Min(page, widths.Length - 1)];
            var area = context.Area;
            var result = inner.Layout(context.WithArea(new LayoutBox(area.X, area.Y, width, area.Height)));
            return result.Status != LayoutResult.Outcome.Partial
                ? result
                : LayoutResult.Partial(result.OccupiedArea!.Value, result.SplitRenderer!,
                    new Widths(result.OverflowRenderer!, widths, cycle, page + 1));
        }

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    private static TableRenderer LongRow()
    {
        var table = new TableElement().SetColumnWidths(60);
        table.AddRow().AddCell(string.Join(' ', Enumerable.Range(1, 60).Select(i => $"w{i:000}")));
        return new TableRenderer(table);
    }

    private static void Save(IRenderer element)
    {
        var renderer = new DocumentRenderer(NewPdf(), new(0, 0, 220, 100), new EdgeInsets(10))
        {
            ContinuationLimit = Limit,
        };
        renderer.Add(element);
        Render(renderer);
    }

    [Theory]
    [InlineData(200.0, 180.0)]
    [InlineData(200.0, 180.0, 160.0)]
    public void AWidthThatKeepsChanging_isRefusedWithTheReason(params double[] widths)
    {
        var thrown = Assert.Throws<InvalidOperationException>(() => Save(new Widths(LongRow(), widths, cycle: true)));

        Assert.Equal(
            NotConverging +
            " Table row 0 was cut between its lines and kept starting again from its first line, because the " +
            "width the table was given changed after the cut: Wpt where the row was cut, then Wpt. A cut row " +
            "is continued only at the width it was cut at. Give the table the same width on every page it " +
            "continues on, then save a new Document.",
            Regex.Replace(thrown.Message, @"\b(160|180|200)pt", "Wpt"));
    }

    [Fact]
    public void AWidthThatChangesOnce_saves() => Save(new Widths(LongRow(), [200, 180], cycle: false));

    [Fact]
    public void OneWidth_saves() => Save(new Widths(LongRow(), [200], cycle: false));
}
