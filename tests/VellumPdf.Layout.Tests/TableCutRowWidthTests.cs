// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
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

    // A row of one word to a line in a 60pt column, so its lines do not depend on the area's width.
    private static TableRenderer TableOf(int words = 60, int rows = 1, double sideMargin = 0)
    {
        var table = new TableElement { Margins = new EdgeInsets(0, sideMargin, 0, sideMargin) }.SetColumnWidths(60);
        for (var r = 0; r < rows; r++)
            table.AddRow().AddCell(string.Join(' ', Enumerable.Range(1, words).Select(i => $"w{i:000}")));
        return new TableRenderer(table);
    }

    // The parts one after the other in one element, each from a page of its own.
    private sealed class Chain(IRenderer[] parts) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            var result = parts[0].Layout(context);
            if (result.Status == LayoutResult.Outcome.Partial)
            {
                return LayoutResult.Partial(result.OccupiedArea!.Value, result.SplitRenderer!,
                    new Chain([result.OverflowRenderer!, .. parts[1..]]));
            }

            return result.Status == LayoutResult.Outcome.Full && parts.Length > 1
                ? LayoutResult.Partial(result.OccupiedArea!.Value, parts[0], new Chain(parts[1..]))
                : result;
        }

        public void Draw(DrawContext context) => parts[0].Draw(context);
    }

    // Takes a page and leaves as much as it had.
    private sealed class NeverAdvances : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) =>
            LayoutResult.Partial(new LayoutBox(context.Area.X, context.Area.Y, context.Area.Width, 0), this, this);

        public void Draw(DrawContext context) { }
    }

    private static byte[] Save(IRenderer element, int limit = Limit)
    {
        var renderer = new DocumentRenderer(NewPdf(), new(0, 0, 220, 100), new EdgeInsets(10))
        {
            ContinuationLimit = limit,
        };
        renderer.Add(element);
        return Render(renderer);
    }

    private static string Refusal(IRenderer element, int limit = Limit) =>
        Assert.Throws<InvalidOperationException>(() => { Save(element, limit); }).Message;

    private static string Reason(int times, double cutAt, double given, int row = 0) =>
        NotConverging + string.Create(
            CultureInfo.InvariantCulture,
            $" Table row {row} was cut between its lines and started again from its first line {times} times, because " +
            $"the width inside the table's margins changed after the cut: the last time, {cutAt}pt where the row " +
            $"was cut, then {given}pt. A cut row is continued only at the width it was cut at. Give the table the " +
            $"same width in every layout call after the cut, then save a new Document.");

    // The 41st layout call passes the limit of 40: the last restart is from the width of page 40 to
    // that of page 41.
    [Theory]
    [InlineData(new[] { 200.0, 180.0 }, 0, 180, 200)]
    [InlineData(new[] { 200.0, 180.0, 160.0 }, 0, 200, 180)]
    [InlineData(new[] { 200.0, 180.0 }, 10, 160, 180)] // side margins of 10pt
    public void AWidthThatKeepsChanging_isRefusedWithTheReason(double[] widths, double sideMargin, double cutAt, double given)
    {
        var message = Refusal(new Widths(TableOf(sideMargin: sideMargin), widths, cycle: true));

        Assert.Equal(Reason(40, cutAt, given), message);
    }

    // A tenth of the limit of 40 is four restarts. The row needs more pages than the limit at one width.
    [Fact]
    public void FourRestartsOfOneRow_giveTheReason_andThreeDoNot()
    {
        Assert.Equal(NotConverging, Refusal(new Widths(TableOf(words: 300), [200, 180, 200, 180], cycle: false)));
        Assert.Equal(Reason(4, 180, 200), Refusal(new Widths(TableOf(words: 300), [200, 180, 200, 180, 200], cycle: false)));
    }

    // Every row starts again once and ends: the width changes on every second page, and a row is
    // drawn whole on two pages of one width.
    [Fact]
    public void ManyRowsThatEachStartAgainOnce_giveNoReason()
    {
        var widths = Enumerable.Range(0, 100).Select(page => (page + 1) / 2 % 2 == 0 ? 200.0 : 180.0).ToArray();

        Assert.Equal(NotConverging, Refusal(new Widths(TableOf(words: 8, rows: 30), widths, cycle: false)));
    }

    // Row 0 of each of two tables starts again once. Then the element stops advancing.
    [Fact]
    public void TwoTablesThatEachStartARowAgainOnce_giveNoReason()
    {
        var element = new Chain(
        [
            new Widths(TableOf(words: 8), [200, 180], cycle: false),
            new Widths(TableOf(words: 8), [200, 180], cycle: false),
            new NeverAdvances(),
        ]);

        Assert.Equal(NotConverging, Refusal(element, limit: 20));
    }

    // Row 0 fills the first page. Row 1 starts again on each of pages 3 to 7 and ends on page 9, where
    // row 2 is cut; page 10 has another width, so row 2 starts again once. Then the element stops
    // advancing. The reason names the row that started again most often, not the last one that did.
    [Fact]
    public void TheRowThatStartedAgainMostOften_isNamed()
    {
        var table = new TableElement().SetColumnWidths(60);
        foreach (var words in new[] { 5, 12, 8 })
            table.AddRow().AddCell(string.Join(' ', Enumerable.Range(1, words).Select(i => $"w{i:000}")));
        double[] widths = [200, 200, 180, 200, 180, 200, 180, 180, 180, 200, 200];

        var message = Refusal(new Chain([new Widths(new TableRenderer(table), widths, cycle: false), new NeverAdvances()]));

        Assert.Equal(Reason(5, 200, 180, row: 1), message);
    }

    // The count is of one element: the five restarts of the table that saves are not those of the next.
    [Fact]
    public void TheRestartsOfAnElementBefore_areNotCounted()
    {
        var renderer = new DocumentRenderer(NewPdf(), new(0, 0, 220, 100), new EdgeInsets(10))
        {
            ContinuationLimit = Limit,
        };
        renderer.Add(new Widths(TableOf(), [200, 180, 200, 180, 200, 180], cycle: false));
        renderer.Add(new NeverAdvances());

        Assert.Equal(NotConverging, Assert.Throws<InvalidOperationException>(() => Render(renderer)).Message);
    }

    // The page before the change is drawn again: the row starts over on the second page.
    [Fact]
    public void AWidthThatChangesOnce_savesWithOnePageMore()
    {
        var one = Save(new Widths(TableOf(), [200], cycle: false));
        var changed = Save(new Widths(TableOf(), [200, 180], cycle: false));

        Assert.Equal(PageCount(one) + 1, PageCount(changed));
    }
}
