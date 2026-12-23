// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A list binds the paragraphs of its entries to
/// <see cref="LayoutContext.BreakLongWordsAtPlaces"/> once for each build of the entries (#890).
/// The pins hold what a list saves, reports and refuses; they were recorded on a5506149, before the
/// binding moved.
/// </summary>
public sealed class ListBindOnceTests
{
    // ── Refusals ────────────────────────────────────────────────────────────

    private static string Refusal(bool first) =>
        "A paragraph renderer, or a piece it was split into, was first laid out with "
        + "LayoutContext.BreakLongWordsAtPlaces set to " + (first ? "true" : "false")
        + " and is now laid out with it set to " + (first ? "false" : "true")
        + ". Its lines and the start lines of its pieces belong to the first value. "
        + "Lay a new renderer out for the other value.";

    private static TextStyle Helvetica(double size) => new() { FontRef = Standard14.Helvetica, FontSize = size };

    private static LayoutContext Context(double height, bool atPlaces) =>
        new(new LayoutBox(0, 0, 200, height)) { BreakLongWordsAtPlaces = atPlaces };

    // No entry is visited: the list was built to start after its last one.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AListStartedPastItsLastEntry_refusesTheOtherSetting(bool first)
    {
        var list = new ListElement(ListStyle.Unordered).Add("one").Add("two");
        var renderer = new ListRenderer(list, startItem: 2);

        Assert.Equal(LayoutResult.Outcome.Full, renderer.Layout(Context(500, first)).Status);
        var ex = Assert.Throws<InvalidOperationException>(() => renderer.Layout(Context(500, !first)));

        Assert.Equal(Refusal(first), ex.Message);
    }

    // No entry is visited: the caption does not fit, so the layout answers before the entries.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AListWhoseCaptionDoesNotFit_refusesTheOtherSetting(bool first)
    {
        var list = new ListElement(ListStyle.Unordered) { Caption = new Caption("heading", Helvetica(40)) }.Add("one");
        var renderer = new ListRenderer(list);

        Assert.Equal(LayoutResult.Outcome.Nothing, renderer.Layout(Context(5, first)).Status);
        var ex = Assert.Throws<InvalidOperationException>(() => renderer.Layout(Context(5, !first)));

        Assert.Equal(Refusal(first), ex.Message);
    }

    // A list with no entry binds nothing, so it takes either value, as before.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEmptyList_takesTheOtherSetting(bool first)
    {
        var renderer = new ListRenderer(new ListElement(ListStyle.Unordered));

        Assert.Equal(LayoutResult.Outcome.Full, renderer.Layout(Context(500, first)).Status);
        Assert.Equal(LayoutResult.Outcome.Full, renderer.Layout(Context(500, !first)).Status);
    }

    // ── Bytes, one document per claim ───────────────────────────────────────

    private static Document ClaimDocument(PdfConformance claim, bool atPlaces)
    {
        var doc = FontReportSupport.NewDocument(claim);
        doc.Info.Title = "List";
        doc.Language = "en-US";
        doc.BreakLongWordsAtPlaces = atPlaces;
        doc.DrawNestedListLevels = true;
        doc.PageSize = new PdfRectangle(0, 0, 190, 100);
        doc.Margins = new EdgeInsets(10);
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 10 };
        var list = new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = style, Caption = new Caption("entries", style) };
        for (var i = 0; i < 12; i++)
        {
            var item = new ListItem("entry " + i + " see aaaa/bbbb/cccc/dddd/eeee/ffff/gggg/hhhh/iiii");
            if (i % 3 == 0) item.AddChild(new ListItem("child").AddChild("grandchild with more words than a line holds"));
            list.Add(item);
        }

        doc.Add(list);
        return doc;
    }

    [Theory]
    [InlineData(PdfConformance.None, false, "CAD5EB67537BC85EC9411929C5347032081A0D35542E40C099BF4224A10CC69D")]
    [InlineData(PdfConformance.None, true, "F1EB4AC82E8425617144F8C04E4D0E0A1101377AADE99A70F6F93CA886E33F83")]
    [InlineData(PdfConformance.PdfA2b, true, "FDEB35DE260A7709198C1A5D0E1DC992740E9A77FCF3C520EE58C5E62242A0B0")]
    [InlineData(PdfConformance.PdfA2u, true, "9BEB833916DC472F0BD451B809F4297703CA03F0E641B6AB50D1F459157E4262")]
    [InlineData(PdfConformance.PdfA2a, true, "9B9BB1079285E039ADB47856CD1948592D328C90C312FE122F62F7DE2DB0DEAD")]
    [InlineData(PdfConformance.PdfUA1, true, "5D711AE7F2299C4C34E66788ECA360BAD963A8238522B71FF1DF8C215F3965FA")]
    public void AListUnderEachClaim_keepsItsBytes(PdfConformance claim, bool atPlaces, string expected)
    {
        var bytes = ClaimReportSupport.Save(ClaimDocument(claim, atPlaces));
        var actual = NormalisedSha256(bytes, foldToUnicodeLineEnds: true);

        Assert.True(expected == actual, $"PIN claim {claim} {atPlaces} = {actual}");
    }

    // ── Bytes, refusals and diagnostics over a grid ─────────────────────────

    private sealed class Forward(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext ctx) => inner.Draw(ctx);
    }

    private sealed class Opaque : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) =>
            LayoutResult.Full(new LayoutBox(context.Area.X, context.Area.Y, 1, 1));

        public void Draw(DrawContext ctx)
        {
        }
    }

    private static Document GridDocument(
        string shape, double indent, double height, bool atPlaces, double bigSize)
    {
        var doc = new Document
        {
            Timestamp = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero),
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
            PageSize = new PdfRectangle(0, 0, 200, height),
            Margins = new EdgeInsets(10),
            BreakLongWordsAtPlaces = atPlaces,
            DrawNestedListLevels = shape == "every",
        };
        var style = Helvetica(10);
        var list = new ListElement(ListStyle.OrderedDecimal)
        {
            Indent = indent,
            DefaultStyle = style,
            Caption = shape == "caption" ? new Caption("caption", Helvetica(bigSize)) : null,
        };
        for (var i = 0; i < 5; i++)
        {
            var item = new ListItem("e" + i + " aaaa/bbbb/cccc/dddd/eeee/ffff/gggg/hhhh/iiii/jjjj/kkkk");
            if (shape is "nested" or "every" && i % 2 == 0)
                item.AddChild(new ListItem("child aaaa/bbbb/cccc/dddd/eeee").AddChild("grandchild"));
            list.Add(item);
        }

        list.Add(new ListItem([new TextRun("big", Helvetica(bigSize))]) { Style = style });
        list.Add("last");

        if (shape == "footer") doc.Footer = new RunningBand("{page}/{pages}", Helvetica(6));
        switch (shape)
        {
            case "held":
                doc.Add(new Forward(new ListRenderer(list)));
                break;
            case "later":
                doc.Add(new ListRenderer(list, startItem: 2));
                break;
            default:
                doc.Add(list);
                break;
        }

        if (shape == "opaque") doc.Add(new Opaque());
        return doc;
    }

    [Theory]
    [InlineData("flat", "saved=36 refused=0 d207=0 d208=18 C1BF089B1EFEC1253795B2D69CC7B239702B828013AF93EBC44928C101DAFC18")]
    [InlineData("nested", "saved=24 refused=12 d207=0 d208=12 5C7B7D257609B2A27B253E07B6D0ADB33B5A39126CA096DC4270CC9AC7DEC63E")]
    [InlineData("every", "saved=24 refused=12 d207=0 d208=14 3FEF4D3053F6D097FFA3D5FAE63AF9A53D2D37FB940D260B87699B26EC730AC0")]
    [InlineData("caption", "saved=12 refused=24 d207=0 d208=0 C490333870C5C99BF80D5160620E58AABF3C4D006C8B7DF0A2C9FF08A20367C0")]
    [InlineData("footer", "saved=18 refused=18 d207=0 d208=6 B2F173F7EFF9435B4DE4881846DF717A1C2CBFB4AABACCF08F81F2520AF00BC0")]
    [InlineData("opaque", "saved=36 refused=0 d207=16 d208=12 CBF413E00A2A0598F13BA4B5B916515B13030232571AB3B99079DA84960D3C24")]
    [InlineData("held", "saved=36 refused=0 d207=0 d208=0 332A40CDA3228DA8965B2DA6C1C398C5B12665829346FF21C1472465F15305E6")]
    [InlineData("later", "saved=36 refused=0 d207=0 d208=18 074B7FCDCCA370B6285DAB1F9A45DCF73B1B7214EE9BC0A3FAC5ACCBC3D35B60")]
    public void AGridOfLists_keepsItsBytesRefusalsAndDiagnostics(string shape, string expected)
    {
        var rows = new StringBuilder();
        int saved = 0, refused = 0, skipped = 0, dropped = 0;
        foreach (var indent in (double[])[20, 100, 1000])
            foreach (var height in (double[])[40, 100])
                foreach (var atPlaces in (bool[])[false, true])
                    foreach (var bigSize in (double[])[10, 30, 500])
                    {
                        var doc = GridDocument(shape, indent, height, atPlaces, bigSize);
                        rows.Append(CultureInfo.InvariantCulture, $"{indent} {height} {atPlaces} {bigSize}: ");
                        try
                        {
                            rows.Append(NormalisedSha256(ClaimReportSupport.Save(doc)));
                            saved++;
                        }
                        catch (Exception ex)
                        {
                            rows.Append(ex.GetType().Name).Append(' ').Append(ex.Message);
                            refused++;
                        }

                        foreach (var d in doc.Diagnostics)
                        {
                            rows.Append(CultureInfo.InvariantCulture, $" | {d.Code} {d.Count} {d.ElementIndex} {d.Message}");
                            if (d.Code == LayoutDiagnosticCode.ListIndentClampSkipped) skipped++;
                            if (d.Code == LayoutDiagnosticCode.ListEntryPartDropped) dropped++;
                        }

                        rows.Append('\n');
                    }

        var actual = $"saved={saved} refused={refused} d207={skipped} d208={dropped} "
            + ClaimReportSupport.Sha256(Encoding.UTF8.GetBytes(rows.ToString()));

        Assert.True(expected == actual, $"PIN grid {shape} = {actual}");
    }

    // ── A renderer a caller keeps ───────────────────────────────────────────

    private const string KeptText = "aaaa/bbbb/cccc/dddd/eeee/ffff/gggg/hhhh/iiii/jjjj/kkkk";

    private static Document KeptPage(bool atPlaces, bool nested) => new()
    {
        Timestamp = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero),
        DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
        PageSize = new PdfRectangle(0, 0, 200, 60),
        Margins = new EdgeInsets(10),
        BreakLongWordsAtPlaces = atPlaces,
        DrawNestedListLevels = nested,
    };

    private static ListElement KeptList()
    {
        var list = new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = Helvetica(10) };
        list.Add(new ListItem(KeptText).AddChild(new ListItem("child")));
        list.Add("second");
        return list;
    }

    private static void Change(ListElement list, string change)
    {
        // Text and style are fixed when an item is made, so a changed entry is another item in
        // the same place.
        var items = (List<ListItem>)list.Items;
        switch (change)
        {
            case "item":
                list.Add("added " + KeptText);
                break;
            case "child":
                items[1].AddChild("added " + KeptText);
                break;
            case "grandchild":
                items[0].Children![0].AddChild("added " + KeptText);
                break;
            case "text":
                items[1] = new ListItem("other " + KeptText);
                break;
            case "style":
                items[1] = new ListItem("second", Helvetica(14));
                break;
        }
    }

    private static string SaveHash(Document doc, IRenderer renderer, bool held)
    {
        doc.Add(held ? new Forward(renderer) : renderer);
        return NormalisedSha256(ClaimReportSupport.Save(doc));
    }

    // A second save of a renderer a caller keeps draws the list as it is then, under the setting
    // of that save: the file is the one a new renderer gives. A list that a renderer of the
    // caller's holds draws two levels, so a grandchild added to it would change no byte.
    [Theory]
    [InlineData("item", false, false)]
    [InlineData("child", false, false)]
    [InlineData("grandchild", true, false)]
    [InlineData("text", false, false)]
    [InlineData("style", false, false)]
    [InlineData("setting on", false, false)]
    [InlineData("setting off", false, false)]
    [InlineData("item", false, true)]
    [InlineData("child", false, true)]
    [InlineData("text", false, true)]
    [InlineData("style", false, true)]
    [InlineData("setting on", false, true)]
    [InlineData("setting off", false, true)]
    public void AKeptRenderer_savesTheListAsItIsAtEachSave(string change, bool nested, bool held)
    {
        var first = change == "setting off";
        var second = change == "setting on";
        var list = KeptList();
        var kept = new ListRenderer(list);
        var before = SaveHash(KeptPage(first, nested), kept, held);

        Change(list, change);
        var after = SaveHash(KeptPage(second, nested), kept, held);

        Assert.Equal(SaveHash(KeptPage(second, nested), new ListRenderer(list), held), after);
        Assert.NotEqual(before, after);
    }

    // Adds an item before each later page lays its piece out.
    private sealed class AddBetweenPages(IRenderer inner, ListElement list) : IRenderer
    {
        private bool _later;

        public LayoutResult Layout(LayoutContext context)
        {
            if (_later) list.Add("added between pages");
            var result = inner.Layout(context);
            return result.Status == LayoutResult.Outcome.Partial
                ? LayoutResult.Partial(
                    result.OccupiedArea!.Value,
                    result.SplitRenderer!,
                    new AddBetweenPages(result.OverflowRenderer!, list) { _later = true })
                : result;
        }

        public void Draw(DrawContext ctx) => inner.Draw(ctx);
    }

    // The entries are built once a save, so an item added while the pages are laid out is not
    // drawn in that save.
    [Fact]
    public void AnItemAddedBetweenTwoPages_isNotDrawnInThatSave()
    {
        var list = KeptList();
        var doc = KeptPage(atPlaces: false, nested: false);
        doc.Add(new AddBetweenPages(new ListRenderer(list), list));
        var bytes = ClaimReportSupport.Save(doc);
        var actual = NormalisedSha256(bytes);

        Assert.True(list.Items.Count > 2, "No item was added, so the list did not split.");
        var texts = ContentStreamReadback.TextPlacements(PdfTestUtil.DecompressAllFlatStreams(bytes));
        Assert.DoesNotContain(texts, p => p.Text.Contains("added", StringComparison.Ordinal));
        Assert.True("CA7DBEF175895668CEA3109BAC4F0286A7F6EFB280CEAE62F3320BD069A6C6F6" == actual, $"PIN between = {actual}");
    }
}
