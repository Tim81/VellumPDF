// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Where the plan puts an anchor that two placements report (#294). The paragraph and table
/// renderers report an anchor from the piece that holds the first line or row only, as
/// <c>PlacementSink.ReportAnchor</c> says, so a document of those does not reach this; a renderer the
/// caller wrote can.
/// </summary>
public sealed class AnchorOrderTests
{
    [Fact]
    public void AnAnchorTwoPlacementsReport_isFoundAtTheFirstOfThem_andItsOrderIsTheirPosition()
    {
        var renderer = new ParagraphRenderer(new Paragraph("t"));
        var box = new LayoutBox(0, 0, 10, 10);
        var placements = new List<Placement>
        {
            new("filler", 0, 0, renderer, box),
            new("first", 1, 0, renderer, box, "a"),
            new("second", 2, 0, renderer, box, "a"),
        };
        var plan = new PaginationPlan(placements, 3);

        Assert.True(plan.TryGetAnchorOrder("a", out var page, out var order));

        Assert.Equal(1, page);
        Assert.Equal(1, order);
    }
}
