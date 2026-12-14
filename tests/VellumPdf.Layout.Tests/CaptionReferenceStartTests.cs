// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;
using static VellumPdf.Layout.Tests.CaptionNumberingGridTests;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #825 with #301: a caption reference to a table or list that a renderer starts past its first
/// row or item. The reference is accepted where the placement draws its caption, and its link and
/// its anchor then name the first row the renderer draws.
/// </summary>
public sealed class CaptionReferenceStartTests
{
    private static Document Referencing(IRenderer target)
    {
        var doc = Doc();
        doc.Tagged = false;
        doc.CaptionNumbering = new CaptionNumbering
        {
            Tables = new CaptionCounter { Label = "Tabel" },
            Lists = new CaptionCounter { Label = "Lijst" },
        };
        doc.Add(new Paragraph(
            [new TextRun("<", Courier10), TextRun.CaptionReference("t", Courier10), new TextRun(">", Courier10)]));
        doc.Add(new PageBreak());
        doc.Add(target);
        return doc;
    }

    [Fact]
    public void AReferenceToATableWithItsCaptionAfter_startedAtRow2_printsTheNumberAndLinksToTheFirstDrawnRow()
    {
        var table = Table(5, Cap(), CaptionPlacement.After, anchor: "t");

        var pdf = Save(Referencing(new TableRenderer(table, 2)));

        Assert.Contains("<Tabel 1>", string.Concat(PageContents(pdf).Take(1).SelectMany(c => CaptionNumberingGridTests.Tjs(c).Select(CaptionNumberingGridTests.Decode))), StringComparison.Ordinal);
        var link = Assert.Single(LinkSupport.Links(pdf));
        Assert.Equal("t", link.Dest);

        // The destination is on the second page, the page the renderer draws row 3 on, at the top
        // of the 260 pt content box that starts 20 pt from the top of the 300 pt page.
        var (named, pairs) = AnchorStartIndexTests.Dests(pdf);
        Assert.Equal(1, pairs);
        Assert.Equal(new AnchorStartIndexTests.Dest(1, 280), named["t"]);
        Assert.Contains("R03", string.Concat(PageContents(pdf)), StringComparison.Ordinal);
        Assert.DoesNotContain("R02", string.Concat(PageContents(pdf)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AReferenceToAPlacementThatDrawsNoCaption_isRefusedBeforeTheLayout(bool table)
    {
        IRenderer target = table
            ? new TableRenderer(Table(5, Cap(), CaptionPlacement.Before, anchor: "t"), 2)
            : new ListRenderer(List(5, Cap(), anchor: "t"), 2);

        var message = Assert.Throws<InvalidOperationException>(() => Save(Referencing(target))).Message;

        Assert.Contains("a placement that draws no caption with a number", message, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", message, StringComparison.Ordinal);
    }
}
