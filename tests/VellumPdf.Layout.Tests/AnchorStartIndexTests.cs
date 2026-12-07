// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;
using static VellumPdf.Layout.Tests.LinkSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #825: a <see cref="TableRenderer"/> or <see cref="ListRenderer"/> the caller starts past the
/// first row or item draws from there, so the element's anchor names the first row or item it
/// draws. The page is 300 x 400 pt with 10 pt margins, so the content area starts 390 pt up.
/// </summary>
public sealed class AnchorStartIndexTests
{
    private const double TopOfPage = 390;

    private sealed record Dest(int Page, double Top);

    // The named destinations, read from the file text. Pages are 0-based in /Kids order.
    private static (Dictionary<string, Dest> Named, int Pairs) Dests(byte[] pdf)
    {
        var text = Regex.Replace(Encoding.Latin1.GetString(pdf), @"\s+", " ");
        var kids = Regex.Match(text, @"/Kids \[([^\]]*)\]").Groups[1].Value;
        var pageOf = new Dictionary<int, int>();
        foreach (Match kid in Regex.Matches(kids, @"(\d+) 0 R"))
            pageOf[int.Parse(kid.Groups[1].Value, CultureInfo.InvariantCulture)] = pageOf.Count;

        var named = new Dictionary<string, Dest>(StringComparer.Ordinal);
        var names = Regex.Match(text, @"/Dests << /Names \[(.*?)\]").Groups[1].Value;
        var pairs = Regex.Matches(names, @"\(([^)]*)\) (\d+) 0 R");
        foreach (Match pair in pairs)
        {
            var obj = Regex.Match(
                text, @"(?<![0-9])" + pair.Groups[2].Value + @" 0 obj \[(\d+) 0 R /XYZ (\S+) (\S+) null\] endobj");
            Assert.True(obj.Success);
            named[pair.Groups[1].Value] = new Dest(
                pageOf[int.Parse(obj.Groups[1].Value, CultureInfo.InvariantCulture)],
                double.Parse(obj.Groups[3].Value, CultureInfo.InvariantCulture));
        }

        return (named, pairs.Count);
    }

    private static TableElement Table(int rows, CaptionPlacement? caption, int lines = 1, bool header = false)
    {
        var table = new TableElement
        {
            Anchor = "a",
            DefaultCellStyle = Style(),
            Caption = caption is null ? null : new Caption("cap", Style()),
            CaptionPlacement = caption ?? CaptionPlacement.Before,
        }.SetColumnWidths(100);

        for (var r = 0; r < rows; r++)
            table.AddRow(isHeader: header && r == 0).AddCell(string.Join("\n", Enumerable.Range(0, lines).Select(l => $"r{r}l{l}")));
        return table;
    }

    private static Document Referenced(IRenderer target, bool breakBefore = true)
    {
        var doc = ShortPage();
        doc.Add(new Paragraph([new TextRun("see ", Style()), TextRun.PageReference("a", Style()), new TextRun(" go", Style(anchor: "a"))]));
        if (breakBefore) doc.Add(new PageBreak());
        doc.Add(target);
        return doc;
    }

    [Theory]
    [InlineData(null)]
    [InlineData(CaptionPlacement.Before)]
    [InlineData(CaptionPlacement.After)]
    public void ATableStartedAtRow2_anchorsItsFirstDrawnRow_andAPageReferenceAndALinkResolveToIt(
        CaptionPlacement? caption)
    {
        var doc = Referenced(new TableRenderer(Table(5, caption), 2));

        var pdf = Save(doc);
        var (named, pairs) = Dests(pdf);

        // The renderer draws rows 2 to 4 from the top of page 2, and with the caption before the
        // table it draws no caption, so the destination is the top of the content area either way.
        Assert.Equal(1, pairs);
        Assert.Equal(new Dest(1, TopOfPage), named["a"]);
        Assert.Contains("2", Shown(pdf).Select(t => t.Trim()));
        Assert.Contains("r2l0", Shown(pdf));
        Assert.DoesNotContain("r1l0", Shown(pdf));
        Assert.Equal(["a", "a"], Links(pdf).Select(l => l.Dest));
    }

    [Fact]
    public void ATableStartedAtRow2_withAHeaderRow_anchorsTheHeaderRowDrawnAboveIt()
    {
        var pdf = Save(Referenced(new TableRenderer(Table(5, null, header: true), 2)));

        Assert.Equal(new Dest(1, TopOfPage), Dests(pdf).Named["a"]);
        Assert.Contains("r0l0", Shown(pdf));
    }

    [Fact]
    public void ATableStartedAtRow1_thatSplitsOverTwoPages_isAnchoredOnThePageOfItsFirstDrawnRow()
    {
        // Eight rows of eight lines do not fit the 380 pt content height, so the renderer's
        // overflow carries on to a third page and must not report the anchor again.
        var pdf = Save(Referenced(new TableRenderer(Table(8, null, lines: 8), 1)));
        var (named, pairs) = Dests(pdf);

        Assert.Equal(1, pairs);
        Assert.Equal(new Dest(1, TopOfPage), named["a"]);
        Assert.Contains("r7l0", Shown(pdf));
    }

    [Fact]
    public void TwoRenderersOfOneTable_holdTheNameTwice_asBefore()
    {
        var table = Table(5, null);
        var doc = Referenced(new TableRenderer(table, 0));
        doc.Add(new TableRenderer(table, 2));

        Assert.Contains(
            "held by two elements", Assert.Throws<InvalidOperationException>(() => Save(doc)).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ATableStartedAtRow0_stillAnchorsTheFirstRow()
    {
        var pdf = Save(Referenced(new TableRenderer(Table(3, null), 0)));

        Assert.Equal(new Dest(1, TopOfPage), Dests(pdf).Named["a"]);
    }

    [Fact]
    public void AListStartedAtItem2_anchorsItsFirstDrawnItem_andAPageReferenceAndALinkResolveToIt()
    {
        var list = new ListElement { Anchor = "a" };
        for (var i = 0; i < 5; i++) list.Add($"item{i}", Style());

        var pdf = Save(Referenced(new ListRenderer(list, 2)));
        var (named, pairs) = Dests(pdf);

        Assert.Equal(1, pairs);
        Assert.Equal(new Dest(1, TopOfPage), named["a"]);
        Assert.Contains("2", Shown(pdf).Select(t => t.Trim()));
        Assert.Contains("item2", Shown(pdf));
        Assert.DoesNotContain("item1", Shown(pdf));
        Assert.Equal(["a", "a"], Links(pdf).Select(l => l.Dest));
    }

    [Fact]
    public void AListStartedAtItem1_thatSplitsOverTwoPages_isAnchoredOnThePageOfItsFirstDrawnItem()
    {
        var list = new ListElement { Anchor = "a" };
        for (var i = 0; i < 80; i++) list.Add($"item{i}", Style());

        var pdf = Save(Referenced(new ListRenderer(list, 1)));
        var (named, pairs) = Dests(pdf);

        Assert.Equal(1, pairs);
        Assert.Equal(new Dest(1, TopOfPage), named["a"]);
        Assert.Contains("item79", Shown(pdf));
    }

    [Fact]
    public void AListThatTheDocumentSplits_isStillAnchoredOnce_onThePageItStarts()
    {
        var list = new ListElement { Anchor = "a" };
        for (var i = 0; i < 80; i++) list.Add($"item{i}", Style());

        var (named, pairs) = Dests(Save(Referenced(new ListRenderer(list))));

        Assert.Equal(1, pairs);
        Assert.Equal(new Dest(1, TopOfPage), named["a"]);
    }

    [Fact]
    public void ATableStartedPastItsLastRow_isStillRefused()
    {
        var message = Assert.Throws<InvalidOperationException>(
            () => Save(Referenced(new TableRenderer(Table(3, null), 3)))).Message;

        Assert.Contains("too tall", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(1)]
    public void AListStartedPastItsLastItem_isStillRefusedAsNeverPlaced_andTheMessageDoesNotSayTheElementIsNotDrawn(
        int start)
    {
        var list = new ListElement { Anchor = "a" };
        list.Add("one", Style());

        var message = Assert.Throws<InvalidOperationException>(
            () => Save(Referenced(new ListRenderer(list, start)))).Message;

        Assert.Contains("was never placed", message, StringComparison.Ordinal);
        Assert.DoesNotContain("does not draw that element", message, StringComparison.Ordinal);
    }
}
