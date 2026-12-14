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

    internal sealed record Dest(int Page, double Top);

    // The named destinations, read from the file text. Pages are 0-based in /Kids order.
    internal static (Dictionary<string, Dest> Named, int Pairs) Dests(byte[] pdf)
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

    internal static TableElement Table(int rows, CaptionPlacement? caption, int lines = 1, bool header = false)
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
        // Sixty rows run past the page, so the renderer's overflow carries on. A report from the
        // overflow would not show here, because the document keeps a name's first placement; the
        // test pins one destination, on the first page.
        var pdf = Save(Referenced(new TableRenderer(Table(60, null), 1)));
        var (named, pairs) = Dests(pdf);
        Assert.True(System.Text.RegularExpressions.Regex.Matches(Encoding.Latin1.GetString(pdf), "/Type /Page[^s]").Count >= 3);

        Assert.Equal(1, pairs);
        Assert.Equal(new Dest(1, TopOfPage), named["a"]);
        Assert.Contains("r59l0", Shown(pdf));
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

    [Fact]
    public void AnAnchoredTableStartedAtANegativeRow_isStillRefusedAsNeverPlaced()
    {
        var message = Assert.Throws<InvalidOperationException>(
            () => Save(Referenced(new TableRenderer(Table(3, null), -1)))).Message;

        Assert.Contains("The anchor \"a\" on Table", message, StringComparison.Ordinal);
        Assert.Contains("was never placed", message, StringComparison.Ordinal);
    }

    // A renderer of the caller's that forwards to a library renderer, as an IRenderer does, and the
    // same with a split it draws itself, which reports no placements.
    private sealed class Wrap(IRenderer inner, bool ownSplit) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            var result = inner.Layout(context);
            return ownSplit && result.Status == LayoutResult.Outcome.Partial
                ? LayoutResult.Partial(result.OccupiedArea!.Value, new Wrap(result.SplitRenderer!, false), result.OverflowRenderer!)
                : result;
        }

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    // The sha256 of each document, recorded by running the same code on c99ee72c, the commit before
    // #825, in a detached worktree. A forwarding renderer gained no destination there, and must not
    // here, so the bytes stay the same.
    // Re-recorded after #828 shrank the XMP header by 3 bytes; only that shift differs.
    private static readonly Dictionary<string, string> BytesOnC99ee72c = new()
    {
        ["table-whole"] =
            "2533C33FB4B4CEF3F26F06CBB28CD093BAD80B2FA8A055744F051851C0F6F80D",
        ["table-split"] =
            "43119B3CE8B064211F2BA222E5DE715EE4FB7240454131C2DE68161AE79C766F",
        ["table-own-split"] =
            "43119B3CE8B064211F2BA222E5DE715EE4FB7240454131C2DE68161AE79C766F",
        ["list-whole"] =
            "C684B6BE365A4F38DBF725CEAFF9FB7796C89F9FBBADCF365EABDE3F808621FE",
        ["list-split"] =
            "25FB86F47AA73B28E69C484BD15C65602F2F401AD5A2FE35A3FEB542BFDE89C4",
        ["table-cut-own-split"] =
            "F36ECE3F1DA083C13EDF17A12356CCFBCF11F7B2A9D5ED0EFE359B076E87A3D1",
        ["list-cut-own-split"] =
            "CAE165E771ECF4E613DB3F182058B5AAACBD998D6B69562BCEF076E7F393613B",
        ["list-own-split"] =
            "25FB86F47AA73B28E69C484BD15C65602F2F401AD5A2FE35A3FEB542BFDE89C4",
    };

    [Theory]
    [InlineData("table-whole")]
    [InlineData("table-split")]
    [InlineData("table-own-split")]
    [InlineData("list-whole")]
    [InlineData("list-split")]
    [InlineData("list-own-split")]
    [InlineData("table-cut-own-split")]
    [InlineData("list-cut-own-split")]
    public void ARendererOfTheCallersForwardingToALibraryRenderer_placesNoDestination_andKeepsItsBytes(string name)
    {
        var table = name.StartsWith("table", StringComparison.Ordinal);
        var split = !name.EndsWith("whole", StringComparison.Ordinal);

        // The "cut" cases start at the first row or item, which is taller than a page, so the
        // overflow that carries on from the cut has a start of 0 (a row) or an override (an item)
        // and only the flag that marks it an overflow keeps it from reporting the anchor.
        var cut = name.Contains("cut", StringComparison.Ordinal);
        IRenderer inner;
        if (table)
            inner = new TableRenderer(cut ? Table(1, null, lines: 400) : Table(split ? 60 : 5, null), cut ? 0 : 2);
        else
        {
            var list = new ListElement { Anchor = "a" };
            if (cut) list.Add(string.Join(" ", Enumerable.Range(0, 600).Select(i => "word" + i)), Style());
            else
                for (var i = 0; i < (split ? 80 : 5); i++) list.Add($"item{i}", Style());
            inner = new ListRenderer(list, cut ? 0 : 2);
        }

        var doc = ShortPage();
        doc.Timestamp = new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
        doc.DocumentId = new byte[16];
        doc.Add(new Paragraph("p", Style()) { Anchor = "p" });
        doc.Add(new PageBreak());
        doc.Add(new Wrap(inner, name.EndsWith("own-split", StringComparison.Ordinal)));

        var pdf = Save(doc);

        Assert.Equal(["p"], Dests(pdf).Named.Keys);
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pdf));
        Assert.Equal(BytesOnC99ee72c[name], hash);
    }

    // The sha256 of each document below, recorded by running the same code on origin/main 554ae276 in
    // a detached worktree. There the destination and the printed page reference name the renderer the
    // document placed, and they must still.
    // Re-recorded after #828 shrank the XMP header by 3 bytes; only that shift differs.
    private static readonly Dictionary<string, string> BytesOn554ae276 = new()
    {
        ["table-add"] =
            "E2EC30102D2EEDAEBC102A8152AD9250BDA4F81757E73F9EF86ABA91B529277D",
        ["table-direct"] =
            "E2EC30102D2EEDAEBC102A8152AD9250BDA4F81757E73F9EF86ABA91B529277D",
        ["list-add"] =
            "198A7A51E1CEDAA36ADF1B74BD49C10372E7B20A5718E92840DB84D9C7A25049",
        ["list-direct"] =
            "198A7A51E1CEDAA36ADF1B74BD49C10372E7B20A5718E92840DB84D9C7A25049",
    };

    [Theory]
    [InlineData("table-add")]
    [InlineData("table-direct")]
    [InlineData("list-add")]
    [InlineData("list-direct")]
    public void ARendererOfTheCallersStartedAtItem2_standingBeforeAPlacedRendererOfTheSameElement_movesNothing(string name)
    {
        var table = name.StartsWith("table", StringComparison.Ordinal);
        var direct = name.EndsWith("direct", StringComparison.Ordinal);
        var tableElement = Table(60, null);
        var listElement = new ListElement { Anchor = "a" };
        for (var i = 0; i < 80; i++) listElement.Add($"item{i}", Style());

        // The wrapper's table or list splits over several pages, and the renderer the document places
        // stands after it, so a report from the wrapper's pieces would take the name first.
        IRenderer inner = table ? new TableRenderer(tableElement, 2) : new ListRenderer(listElement, 2);
        IRenderer placed = (table, direct) switch
        {
            (true, true) => new TableRenderer(tableElement, 0),
            (false, true) => new ListRenderer(listElement, 0),
            _ => null!,
        };

        var doc = ShortPage();
        doc.Timestamp = new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
        doc.DocumentId = new byte[16];
        doc.Add(new Paragraph([new TextRun("see ", Style()), TextRun.PageReference("a", Style()), new TextRun(" go", Style(anchor: "a"))]));
        doc.Add(new Wrap(inner, false));
        doc.Add(new PageBreak());
        if (placed is not null) doc.Add(placed);
        else if (table) doc.Add(tableElement);
        else doc.Add(listElement);

        var pdf = Save(doc);
        var (named, pairs) = Dests(pdf);

        // The destination is on a page after the wrapper's pieces, and the reference prints it.
        Assert.Equal(1, pairs);
        Assert.True(named["a"].Page >= 2);
        Assert.Contains((named["a"].Page + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), Shown(pdf).Select(t => t.Trim()));
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pdf));
        Assert.Equal(BytesOn554ae276[name], hash);
    }
}
