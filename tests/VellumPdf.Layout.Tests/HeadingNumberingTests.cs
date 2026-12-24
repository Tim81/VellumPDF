// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using VellumPdf.Reader;
using VellumPdf.TestSupport;
using static VellumPdf.Layout.Tests.LinkSupport;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Automatic heading numbering and heading cross-references (#301, part A). Expected numbers are
/// worked out by hand from the levels, not read back from the code under test.
/// </summary>
public sealed class HeadingNumberingTests
{
    private static readonly TextStyle Plain = new() { Font = Standard14.Helvetica, FontSize = 12 };

    private static Document NewDoc(HeadingNumbering? numbering = null) =>
        new() { PageSize = new PdfRectangle(0, 0, 400, 500), Margins = new EdgeInsets(30), HeadingNumbering = numbering };

    private static HeadingNumbering Numbering() => new();

    private static Heading H(string text, int level = 0, string? anchor = null, bool numbered = true) =>
        new(text, Plain) { Level = level, Anchor = anchor, Numbered = numbered };

    private static byte[] Save(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    // Each page's extracted lines, trimmed, in order; the reader is enough for Standard 14 fonts.
    private static List<string> Lines(byte[] pdf)
    {
        using var reader = PdfReader.Open(pdf);
        var result = new List<string>();
        for (var i = 0; i < reader.PageCount; i++)
            result.AddRange(reader.GetPage(i).ExtractText().Text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0));
        return result;
    }

    // The titles are UTF-16BE with a byte order mark, as the library writes a text string.
    private static List<string> OutlineTitles(byte[] pdf) =>
        [.. Regex.Matches(System.Text.Encoding.Latin1.GetString(pdf), @"/Title \(([^)]*)\)")
            .Select(m => m.Groups[1].Value.Replace("\0", "", StringComparison.Ordinal).Replace("\u00fe\u00ff", "", StringComparison.Ordinal))];

    private static Document Chain(HeadingNumbering? numbering, params int[] levels)
    {
        var doc = NewDoc(numbering);
        doc.Tagged = true;
        for (var i = 0; i < levels.Length; i++) doc.Add(H("T" + i, levels[i]));
        return doc;
    }

    // ── Numbers ──────────────────────────────────────────────────────────────

    [Fact]
    public void ThreeLevels_composeAndRestart_inTheHeadingsOwnTag()
    {
        using var doc = Chain(Numbering(), 0, 1, 2, 1, 0, 1);
        var pdf = Save(doc);

        Assert.Equal(["1 T0", "1.1 T1", "1.1.1 T2", "1.2 T3", "2 T4", "2.1 T5"], Lines(pdf));

        // One structure element and one marked-content sequence each, so the number is in the
        // heading's own MCID: H1 H2 H3 H2 H1 H2.
        var raw = System.Text.Encoding.Latin1.GetString(pdf);
        Assert.Equal(2, Regex.Matches(raw, "/S /H1").Count);
        Assert.Equal(3, Regex.Matches(raw, "/S /H2").Count);
        Assert.Single(Regex.Matches(raw, "/S /H3"));
        Assert.Equal(6, Regex.Matches(PdfTestUtil.DecompressAllFlatStreams(pdf), "/H[123] <</MCID").Count);
    }

    [Fact]
    public void TheOutlineTitle_carriesTheNumber()
    {
        using var doc = Chain(Numbering(), 0, 1, 0);
        Assert.Equal(["1 T0", "1.1 T1", "2 T2"], OutlineTitles(Save(doc)));
    }

    [Fact]
    public void AnExplicitBookmarkTitle_isUsedAsGiven_withoutTheNumber()
    {
        using var doc = NewDoc(Numbering());
        doc.Add(new Heading("Shown", Plain) { BookmarkTitle = "Chosen" });
        var pdf = Save(doc);
        Assert.Equal(["Chosen"], OutlineTitles(pdf));
        Assert.Equal(["1 Shown"], Lines(pdf));
    }

    [Fact]
    public void TheChapterToken_keepsTheTitleWithoutTheNumber()
    {
        using var doc = NewDoc(Numbering());
        doc.Header = new RunningBand("H:{chapter}", Plain) { ChapterToken = true };
        doc.Add(H("Intro"));
        doc.Add(H("Sub", 1));
        var lines = Lines(Save(doc));
        Assert.Contains("H:Intro", lines);
        Assert.Contains("1 Intro", lines);
    }

    [Fact]
    public void InsertingAHeading_renumbersTheLaterOnes()
    {
        using var before = Chain(Numbering(), 0, 0, 1);
        Assert.Equal(["1 T0", "2 T1", "2.1 T2"], Lines(Save(before)));

        using var after = NewDoc(Numbering());
        after.Add(H("T0"));
        after.Add(H("New"));
        after.Add(H("T1"));
        after.Add(H("T2", 1));
        Assert.Equal(["1 T0", "2 New", "3 T1", "3.1 T2"], Lines(Save(after)));
    }

    [Fact]
    public void ASkippedLevel_outsideUa_composesWithZero_inEveryFormat()
    {
        using var doc = NewDoc(new HeadingNumbering { Formats = [NumberingFormat.UpperRoman, NumberingFormat.LowerAlpha, NumberingFormat.Decimal] });
        doc.Add(H("A", 0));
        doc.Add(H("B", 2));
        doc.Add(H("C", 1));
        doc.Add(H("D", 2));
        Assert.Equal(["I A", "I.0.1 B", "I.a C", "I.a.1 D"], Lines(Save(doc)));
    }

    [Fact]
    public void Start_setsTheFirstValue_ofEveryLevel_andARestart()
    {
        using var doc = Chain(new HeadingNumbering { Start = 5 }, 0, 1, 1, 0, 1);
        Assert.Equal(["5 T0", "5.5 T1", "5.6 T2", "6 T3", "6.5 T4"], Lines(Save(doc)));
    }

    [Fact]
    public void TheSeparators_andTheSuffix_areDrawn_andOnlyTheSuffixIsKeptOutOfAReference()
    {
        using var doc = NewDoc(new HeadingNumbering { Separator = "-", TitleSeparator = " / ", Suffix = "." });
        doc.Add(H("One", 0, "one"));
        doc.Add(H("Two", 1));
        doc.Add(new Paragraph([new TextRun("see ", Plain), TextRun.HeadingReference("one", Plain)]));
        var pdf = Save(doc);
        Assert.Equal(["1. / One", "1-1. / Two", "see 1"], Lines(pdf));
        Assert.Equal(["1. / One", "1-1. / Two"], OutlineTitles(pdf));
    }

    [Theory]
    [InlineData(NumberingFormat.Decimal, 1, "1")]
    [InlineData(NumberingFormat.Decimal, 4000, "4000")]
    [InlineData(NumberingFormat.UpperRoman, 1, "I")]
    [InlineData(NumberingFormat.UpperRoman, 4, "IV")]
    [InlineData(NumberingFormat.UpperRoman, 26, "XXVI")]
    [InlineData(NumberingFormat.UpperRoman, 27, "XXVII")]
    [InlineData(NumberingFormat.UpperRoman, 3999, "MMMCMXCIX")]
    [InlineData(NumberingFormat.LowerRoman, 1994, "mcmxciv")]
    [InlineData(NumberingFormat.LowerRoman, 3999, "mmmcmxcix")]
    [InlineData(NumberingFormat.UpperAlpha, 1, "A")]
    [InlineData(NumberingFormat.UpperAlpha, 26, "Z")]
    [InlineData(NumberingFormat.UpperAlpha, 27, "AA")]
    [InlineData(NumberingFormat.UpperAlpha, 28, "AB")]
    [InlineData(NumberingFormat.UpperAlpha, 52, "AZ")]
    [InlineData(NumberingFormat.UpperAlpha, 53, "BA")]
    [InlineData(NumberingFormat.LowerAlpha, 1, "a")]
    [InlineData(NumberingFormat.LowerAlpha, 26, "z")]
    [InlineData(NumberingFormat.LowerAlpha, 27, "aa")]
    [InlineData(NumberingFormat.LowerAlpha, 28, "ab")]
    [InlineData(NumberingFormat.LowerAlpha, 52, "az")]
    [InlineData(NumberingFormat.LowerAlpha, 53, "ba")]
    public void EveryFormat_writesTheValue_asTheTableSays_inADocument(NumberingFormat format, int value, string expected)
    {
        // Start is the value of the first heading, so the number is the formatted value itself.
        using var doc = NewDoc(new HeadingNumbering { Formats = [format], Start = value });
        doc.Add(H("T"));
        Assert.Equal([expected + " T"], Lines(Save(doc)));
    }

    [Theory]
    [InlineData(NumberingFormat.UpperRoman)]
    [InlineData(NumberingFormat.LowerRoman)]
    public void ARomanNumeralPast3999_isRefusedBeforeLayout_naming3999_andTheHeading(NumberingFormat format)
    {
        using var doc = NewDoc(new HeadingNumbering { Formats = [format], Start = 4000 });
        doc.Add(H("Big"));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("4000", ex.Message, StringComparison.Ordinal);
        Assert.Contains("3999", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Heading 0", ex.Message, StringComparison.Ordinal);
        Assert.Contains("\"Big\"", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", ex.Message, StringComparison.Ordinal);

        // Before layout, so a fix saves.
        doc.HeadingNumbering = new HeadingNumbering { Formats = [format], Start = 3999 };
        Assert.Single(Lines(Save(doc)));
    }

    [Fact]
    public void The4000thSibling_inARomanLevel_isRefused()
    {
        // 4000 headings at one level: the 4000th makes the part 4000.
        using var many = NewDoc(new HeadingNumbering { Formats = [NumberingFormat.UpperRoman] });
        for (var i = 0; i < 4000; i++) many.Add(H("h"));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(many));
        Assert.Contains("Heading 3999", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARepeatedLetter_pastZ_isNotWhatTheFormatWrites()
    {
        Assert.Equal("AB", HeadingNumberTable.Format(28, NumberingFormat.UpperAlpha));
        Assert.NotEqual("BB", HeadingNumberTable.Format(28, NumberingFormat.UpperAlpha));
        Assert.Equal("BA", HeadingNumberTable.Format(53, NumberingFormat.UpperAlpha));
    }

    [Fact]
    public void Digits_areInvariant_whateverTheCulture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
            using var doc = NewDoc(new HeadingNumbering { Start = 12 });
            doc.Add(H("T"));
            Assert.Equal(["12 T"], Lines(Save(doc)));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    // ── Opt-out, twice, split, empty, retry ──────────────────────────────────

    [Fact]
    public void ANumberedFalseHeading_hasNoNumber_andDoesNotAdvanceACounter()
    {
        using var doc = NewDoc(Numbering());
        doc.Add(H("Contents", 0, numbered: false));
        doc.Add(H("One"));
        doc.Add(H("Two"));
        var pdf = Save(doc);
        Assert.Equal(["Contents", "1 One", "2 Two"], Lines(pdf));
        Assert.Equal(["Contents", "1 One", "2 Two"], OutlineTitles(pdf));
    }

    [Fact]
    public void OneHeadingAddedTwice_getsANumberForEachPlacement()
    {
        using var doc = NewDoc(Numbering());
        var heading = H("Same");
        doc.Add(heading);
        doc.Add(heading);
        Assert.Equal(["1 Same", "2 Same"], Lines(Save(doc)));
        Assert.Equal("Same", heading.Text);
    }

    [Fact]
    public void ASplitHeading_drawsTheNumberOnce()
    {
        var doc = new Document { PageSize = new PdfRectangle(0, 0, 200, 80), Margins = new EdgeInsets(10), HeadingNumbering = Numbering() };
        doc.Add(new Paragraph("filler filler filler filler", Plain));
        doc.Add(new Heading(string.Join(' ', Enumerable.Repeat("word", 40)), Plain));
        var pdf = Save(doc);
        Assert.True(Regex.Matches(System.Text.Encoding.Latin1.GetString(pdf), "/Type /Page\\b").Count >= 2);
        Assert.Equal(1, Lines(pdf).Count(l => l.StartsWith("1 word", StringComparison.Ordinal)));

        // The split piece draws the outline entry, so the number has to reach it.
        Assert.StartsWith("1 word word", Assert.Single(OutlineTitles(pdf)), StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyHeading_drawsTheNumberAlone()
    {
        using var doc = NewDoc(Numbering());
        doc.Add(new Heading("", Plain));
        doc.Add(H("Next"));
        Assert.Equal(["1", "2 Next"], Lines(Save(doc)));
    }

    [Fact]
    public void TheNumber_isNotInTheLinkTheFirstRunIs()
    {
        using var doc = NewDoc(Numbering());
        doc.Add(new Heading([new TextRun("linked", new TextStyle { Font = Standard14.Helvetica, FontSize = 12, LinkUri = "https://example.com/x" })]));
        var pdf = Save(doc);
        var link = Assert.Single(Links(pdf));
        Assert.Equal("https://example.com/x", link.Uri);

        // The number "1 " is about 9 pt wide in 12 pt Helvetica; the link starts after it.
        Assert.True(link.X0 > 30 + 8, $"link starts at {link.X0}");
        Assert.Equal(["1 linked"], Lines(pdf));
    }

    [Fact]
    public void ASecondSave_afterARefusedOne_givesTheSameText_andNeverAccumulates()
    {
        using var doc = NewDoc(Numbering());
        doc.Conformance = PdfConformance.PdfUA1;
        doc.Add(H("A", 0));
        doc.Add(H("B", 2));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("H3", ex.Message, StringComparison.Ordinal);
        Assert.Contains("14289-1", ex.Message, StringComparison.Ordinal);

        doc.Conformance = PdfConformance.None;
        var first = Lines(Save(doc));
        Assert.Equal(["1 A", "1.0.1 B"], first);
    }

    [Fact]
    public void ARetryWithNumberingOff_clearsTheNumbersAnEarlierSaveGave()
    {
        using var doc = NewDoc(Numbering());
        doc.Conformance = PdfConformance.PdfUA1;
        doc.Add(H("A", 0));
        doc.Add(H("B", 2));
        Assert.Throws<InvalidOperationException>(() => Save(doc));
        doc.Conformance = PdfConformance.None;
        doc.HeadingNumbering = null;
        Assert.Equal(["A", "B"], Lines(Save(doc)));
    }

    [Fact]
    public void TheNumbers_areAssignedOncePerHeading_whateverTheMeasuringRuns()
    {
        var renderer = new DocumentRenderer(NewPdf(), Page, Margins) { HeadingNumbering = Numbering() };
        renderer.Add(new HeadingRenderer(new Heading([new TextRun("see ", Body), TextRun.PageReference("late", Body)]) { Anchor = "early" }));
        renderer.Add(new ParagraphRenderer(new Paragraph("filler", Body) { Margins = new EdgeInsets(150, 0, 0, 0) }));
        renderer.Add(new HeadingRenderer(new Heading("Late", Body) { Anchor = "late", BreakBefore = PageBreakMode.Page }));
        var pdf = Render(renderer);

        Assert.True(renderer.MeasureRuns >= 2, $"measure runs {renderer.MeasureRuns}");
        var lines = Lines(pdf);
        Assert.Equal(1, lines.Count(l => l.StartsWith("1 see", StringComparison.Ordinal)));
        Assert.Equal(1, lines.Count(l => l.StartsWith("2 Late", StringComparison.Ordinal)));
        Assert.Equal(2, renderer.Navigation.Numbers!.Entries.Count);
    }

    // ── Refusals before layout ───────────────────────────────────────────────

    [Theory]
    [InlineData(-1)]
    [InlineData(6)]
    [InlineData(7)]
    public void ANumberedHeading_atALevelOutsideZeroToFive_isRefused_whateverTheClaim(int level)
    {
        using var doc = NewDoc(Numbering());
        doc.Add(H("Odd", level));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("Heading 0", ex.Message, StringComparison.Ordinal);
        Assert.Contains($"level {level}", ex.Message, StringComparison.Ordinal);

        // Nothing is refused for the heading that opts out, or when nothing is numbered.
        doc.Dispose();
        using var optedOut = NewDoc(Numbering());
        optedOut.Add(H("Odd", level, numbered: false));
        Assert.Equal(["Odd"], Lines(Save(optedOut)));
        using var off = NewDoc();
        off.Add(H("Odd", level));
        Assert.Equal(["Odd"], Lines(Save(off)));
    }

    [Fact]
    public void LevelFiveIsTheDeepestNumbered_andHasSixParts()
    {
        using var doc = Chain(Numbering(), 0, 1, 2, 3, 4, 5);
        Assert.Equal("1.1.1.1.1.1 T5", Lines(Save(doc))[^1]);
    }

    [Fact]
    public void UnderUa_aSkippedLevel_isRefused_andAnUnnumberedHeadingIsReadToo()
    {
        using var skip = NewDoc(Numbering());
        skip.Conformance = PdfConformance.PdfUA1;
        skip.Add(H("A", 0));
        skip.Add(H("B", 1));
        skip.Add(H("C", 3, numbered: false));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(skip));
        Assert.Contains("Heading 2", ex.Message, StringComparison.Ordinal);
        Assert.Contains("H4 after H2", ex.Message, StringComparison.Ordinal);

        // A climb back up and a repeat of a level are fine.
        using var fine = NewDoc(Numbering());
        fine.Conformance = PdfConformance.PdfUA1;
        fine.Info.Title = "t";
        fine.Language = "en-US";
        foreach (var l in new[] { 0, 1, 2, 2, 1, 0, 1 }) fine.Add(H("x", l));
        Assert.Equal(7, Lines(Save(fine)).Count);
    }

    [Fact]
    public void UnderUa_aFirstHeadingBelowLevelZero_isRefused()
    {
        using var doc = NewDoc(Numbering());
        doc.Conformance = PdfConformance.PdfUA1;
        doc.Add(H("A", 1));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("first heading must be H1", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheUaLevelCheck_doesNotRun_withoutNumbering_orOutsideUa()
    {
        using var off = NewDoc();
        off.Conformance = PdfConformance.PdfUA1;
        off.Info.Title = "t";
        off.Language = "en-US";
        off.Add(H("A", 1));
        Assert.Single(Lines(Save(off)));

        using var on = NewDoc(Numbering());
        on.Add(H("A", 1));
        Assert.Equal(["0.1 A"], Lines(Save(on)));
    }

    // ── Cross-references ─────────────────────────────────────────────────────

    private static Document WithReference(bool includeTitle, string anchor = "two")
    {
        var doc = NewDoc(Numbering());
        doc.Add(H("One", 0, "one"));
        doc.Add(new Paragraph([new TextRun("see ", Plain), TextRun.HeadingReference(anchor, Plain, includeTitle), new TextRun(" now", Plain)]));
        doc.Add(H("Two", 0, "two"));
        doc.Add(H("Inner", 1, "inner"));
        return doc;
    }

    [Fact]
    public void AReference_printsTheNumber_andLinksToTheHeading_forwardAndBack()
    {
        using var doc = WithReference(includeTitle: false);
        doc.Add(new Paragraph([new TextRun("back to ", Plain), TextRun.HeadingReference("inner", Plain)]));
        var pdf = Save(doc);
        Assert.Equal(["1 One", "see 2 now", "2 Two", "2.1 Inner", "back to 2.1"], Lines(pdf));
        var links = Links(pdf);
        Assert.Equal(["two", "inner"], links.Select(l => l.Dest).ToArray());
    }

    [Fact]
    public void AReference_withTheTitle_printsNumberTitleSeparatorAndText()
    {
        using var doc = WithReference(includeTitle: true);
        Assert.Contains("see 2 Two now", Lines(Save(doc)));
    }

    [Fact]
    public void InsertingAHeading_movesTheReference()
    {
        using var doc = NewDoc(Numbering());
        doc.Add(H("One", 0, "one"));
        doc.Add(H("New"));
        doc.Add(H("Two", 0, "two"));
        doc.Add(new Paragraph([TextRun.HeadingReference("two", Plain)]));
        Assert.Equal(["1 One", "2 New", "3 Two", "3"], Lines(Save(doc)));
    }

    [Fact]
    public void AReference_inATableCell_andAListItem_isResolved()
    {
        using var doc = NewDoc(Numbering());
        doc.Add(H("One", 0, "one"));
        var table = new VellumPdf.Layout.Elements.Table.TableElement { DefaultCellStyle = Plain }.SetColumnWidths(200);
        table.AddRow().AddCell(new VellumPdf.Layout.Elements.Table.Cell([new TextRun("cell ", Plain), TextRun.HeadingReference("one", Plain)]));
        doc.Add(table);
        var list = new ListElement { DefaultStyle = Plain };
        list.Add(new ListItem([new TextRun("item ", Plain), TextRun.HeadingReference("one", Plain)]));
        doc.Add(list);
        var text = string.Join('\n', Lines(Save(doc)));
        Assert.Contains("cell 1", text, StringComparison.Ordinal);
        Assert.Contains("item 1", text, StringComparison.Ordinal);
    }

    [Fact]
    public void UnderUa_aReference_getsTheInternalLinkRefusal_beforeTheOthers()
    {
        using var doc = NewDoc();
        doc.Conformance = PdfConformance.PdfUA1;
        // A table cell is where a reference is still refused for the claim (#550).
        var table = new Elements.Table.TableElement();
        table.AddRow().AddCell(new Elements.Table.Cell([TextRun.HeadingReference("none", Plain)]));
        doc.Add(table);
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("PDF/UA-1", ex.Message, StringComparison.Ordinal);
        Assert.Contains("untagged", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AReference_withNoNumberingOnTheDocument_isRefused_andSavesOnceItIsSet()
    {
        using var doc = NewDoc();
        doc.Add(H("One", 0, "one"));
        doc.Add(new Paragraph([TextRun.HeadingReference("one", Plain)]));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("no HeadingNumbering", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Paragraph 1", ex.Message, StringComparison.Ordinal);
        doc.HeadingNumbering = Numbering();
        Assert.Equal(["1 One", "1"], Lines(Save(doc)));
    }

    [Fact]
    public void AReference_toAnAnchorNoElementHolds_getsTheUnknownNameRefusal()
    {
        using var doc = NewDoc(Numbering());
        doc.Add(new Paragraph([TextRun.HeadingReference("missing", Plain)]));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("no element holds an anchor of that name", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AReference_toANonHeading_orToARunInAHeading_isRefused()
    {
        using var paragraph = NewDoc(Numbering());
        paragraph.Add(new Paragraph("target", Plain) { Anchor = "p" });
        paragraph.Add(new Paragraph([TextRun.HeadingReference("p", Plain)]));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(paragraph));
        Assert.Contains("not on a heading's own Anchor", ex.Message, StringComparison.Ordinal);

        using var run = NewDoc(Numbering());
        run.Add(new Heading([new TextRun("x", Plain) { Anchor = "r" }]));
        run.Add(new Paragraph([TextRun.HeadingReference("r", Plain)]));
        Assert.Contains("not on a heading's own Anchor", Assert.Throws<InvalidOperationException>(() => Save(run)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AReference_toAnUnnumberedHeading_isRefused()
    {
        using var doc = NewDoc(Numbering());
        doc.Add(H("Contents", 0, "toc", numbered: false));
        doc.Add(new Paragraph([TextRun.HeadingReference("toc", Plain)]));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("Numbered set to false", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AReference_insideAHeading_isRefused()
    {
        using var doc = NewDoc(Numbering());
        doc.Add(H("One", 0, "one"));
        doc.Add(new Heading([new TextRun("see ", Plain), TextRun.HeadingReference("one", Plain)]));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("inside a heading", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Heading 1", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AReference_inAStyleThatSetsALink_isRefusedAsAPageReferenceIs()
    {
        using var doc = NewDoc(Numbering());
        doc.Add(H("One", 0, "one"));
        var linked = new TextStyle { Font = Standard14.Helvetica, FontSize = 12, LinkUri = "https://example.com/" };
        doc.Add(new Paragraph([TextRun.HeadingReference("one", linked)]));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("always a link to its own anchor", ex.Message, StringComparison.Ordinal);
        Assert.Contains("The heading reference to the anchor", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFactory_refusesNullAndABadAnchor()
    {
        Assert.Throws<ArgumentNullException>(() => TextRun.HeadingReference(null!, Plain));
        Assert.Throws<ArgumentNullException>(() => TextRun.HeadingReference("a", null!));
        Assert.Throws<ArgumentException>(() => TextRun.HeadingReference("a b", Plain));
    }

    [Fact]
    public void ANumbering_refusesWhatItsAccessorsSay()
    {
        Assert.Throws<ArgumentNullException>(() => new HeadingNumbering { Formats = null! });
        Assert.Throws<ArgumentException>(() => new HeadingNumbering { Formats = [] });
        Assert.Throws<ArgumentOutOfRangeException>(() => new HeadingNumbering { Formats = [(NumberingFormat)9] });
        Assert.Throws<ArgumentOutOfRangeException>(() => new HeadingNumbering { Start = 0 });
        Assert.Throws<ArgumentNullException>(() => new HeadingNumbering { Separator = null! });
        Assert.Throws<ArgumentNullException>(() => new HeadingNumbering { TitleSeparator = null! });
        Assert.Throws<ArgumentNullException>(() => new HeadingNumbering { Suffix = null! });
    }

    // The code units are given in hex and joined here: an attribute argument is stored as UTF-8 in
    // the assembly metadata, so a lone surrogate written in an InlineData string is read back as
    // U+FFFD, which the accessor accepts.
    private static char Unit(string hex) =>
        (char)int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("D800")]
    [InlineData("DC00")]
    [InlineData("0061 D800 0062")]
    [InlineData("DE00 D83D")]
    [InlineData("D83D DE00 DC00")]
    [InlineData("D83D DE00 D800")]
    public void AnUnpairedSurrogate_inTheNumbersText_isRefusedByTheAccessor(string units)
    {
        var text = string.Concat(units.Split(' ').Select(Unit));
        Assert.Contains(text, char.IsSurrogate);
        Assert.Throws<ArgumentException>(() => new HeadingNumbering { Separator = text });
        Assert.Throws<ArgumentException>(() => new HeadingNumbering { Suffix = text });
        Assert.Throws<ArgumentException>(() => new HeadingNumbering { TitleSeparator = text });
    }

    [Fact]
    public void APairedSurrogate_inTheNumbersText_isAccepted()
    {
        const string pair = "\uD83D\uDE00";
        var numbering = new HeadingNumbering
        {
            Separator = pair,
            Suffix = pair,
            TitleSeparator = pair,
        };
        Assert.Equal(pair, numbering.Separator);
    }

    // ── The style the number is drawn in ─────────────────────────────────────

    private static TextStyle BadStyle(string kind) => kind switch
    {
        "size" => new TextStyle { Font = Standard14.Helvetica, FontSize = double.NaN },
        "colour" => new TextStyle { Font = Standard14.Helvetica, FontSize = 12, Color = new ColorRgb(double.NaN, 0, 0) },
        _ => new TextStyle { Font = (Standard14)99, FontSize = 12 },
    };

    [Theory]
    [InlineData("size", "a font size of NaN")]
    [InlineData("colour", "a text colour whose red channel is NaN")]
    [InlineData("font", "the undefined Standard-14 value 99")]
    public void ANumberedHeading_whoseFirstRunDrawsNoText_isRefusedForAStyleItCannotBeDrawnIn(string kind, string cause)
    {
        using var doc = NewDoc(Numbering());
        doc.Add(new Heading([new TextRun("", BadStyle(kind)), new TextRun("Title", Plain)]));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("Heading 0", ex.Message, StringComparison.Ordinal);
        Assert.Contains(cause, ex.Message, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", ex.Message, StringComparison.Ordinal);

        // Raised before any layout: the same document saves once the cause is gone, and a retry
        // does not report an earlier save that stopped halfway.
        var again = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains(cause, again.Message, StringComparison.Ordinal);
        doc.HeadingNumbering = null;
        Assert.Equal(["Title"], Lines(Save(doc)));
    }

    [Theory]
    [InlineData("size")]
    [InlineData("colour")]
    [InlineData("font")]
    public void TheStyleOfAFirstRunThatDrawsNoText_isNotCheckedWhenTheHeadingIsNotNumbered(string kind)
    {
        using var doc = NewDoc(Numbering());
        doc.Add(new Heading([new TextRun("", BadStyle(kind)), new TextRun("Title", Plain)]) { Numbered = false });
        Assert.Equal(["Title"], Lines(Save(doc)));
    }

    [Fact]
    public void AValidStyleOnAFirstRunThatDrawsNoText_numbersTheHeading()
    {
        using var doc = NewDoc(Numbering());
        var courier = new TextStyle { Font = Standard14.Courier, FontSize = 30 };
        doc.Add(new Heading([new TextRun("", courier), new TextRun("Title", Plain)]));
        Assert.Equal(["1 Title"], Lines(Save(doc)));
    }

    // ── A label or a separator a chain cannot draw ───────────────────────────

    private static string Liberation => Path.Combine(FontReportSupport.FontsDir, "LiberationSans-Regular.ttf");

    [Fact]
    public void AHeadingReferenceLabel_aChainCannotDraw_isRefusedBeforeLayout()
    {
        using var doc = FontReportSupport.NewDocument(PdfConformance.PdfA2b);
        doc.HeadingNumbering = Numbering();
        var dejavu = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
        var sans = doc.UseTrueTypeFont(File.ReadAllBytes(Liberation));
        doc.Add(new Heading("Snow \u2603", new TextStyle { FontRef = dejavu, FontSize = 12 }) { Anchor = "s" });
        doc.Add(new Paragraph([TextRun.HeadingReference("s", new TextStyle { FontRef = sans, FontSize = 12, FallbackFonts = [sans] }, includeTitle: true)]));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("U+2603", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Paragraph 1, the label of the heading reference at run 0", ex.Message, StringComparison.Ordinal);

        // Before any layout: the refusal repeats, and the save works once the claim is lifted.
        Assert.Contains("U+2603", Assert.Throws<InvalidOperationException>(() => Save(doc)).Message, StringComparison.Ordinal);
        doc.Conformance = PdfConformance.None;
        Assert.NotEmpty(Save(doc));
    }

    [Fact]
    public void ASeparatorAChainCannotDraw_isRefusedBeforeLayout_naming_theNumber()
    {
        using var doc = FontReportSupport.NewDocument(PdfConformance.PdfA2b);
        doc.HeadingNumbering = new HeadingNumbering { Separator = "\u2603" };
        var sans = doc.UseTrueTypeFont(File.ReadAllBytes(Liberation));
        var chained = new TextStyle { FontRef = sans, FontSize = 12, FallbackFonts = [sans] };
        doc.Add(new Heading("A", chained));
        doc.Add(new Heading("Sub", chained) { Level = 1 });

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("U+2603", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Heading 1, the number drawn before its text", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("run 0", ex.Message, StringComparison.Ordinal);

        doc.Conformance = PdfConformance.None;
        Assert.NotEmpty(Save(doc));
    }

    [Fact]
    public void ASeparatorNoChainCovers_isNotRefused_asARunIsNot()
    {
        // PDF/A-2b with an embedded font and no chain: saved, as the same character in a run is.
        using var claimed = FontReportSupport.NewDocument(PdfConformance.PdfA2b);
        claimed.HeadingNumbering = new HeadingNumbering { Separator = "\u2603" };
        var sans = claimed.UseTrueTypeFont(File.ReadAllBytes(Liberation));
        var style = new TextStyle { FontRef = sans, FontSize = 12 };
        claimed.Add(new Heading("A", style));
        claimed.Add(new Heading("Sub", style) { Level = 1 });
        Assert.NotEmpty(Save(claimed));

        // A Standard 14 font with no claim: saved, and the encoding warning is reported once, for
        // the one separator in the document.
        using var plain = NewDoc(new HeadingNumbering { Separator = "\u2603" });
        plain.Add(H("A"));
        plain.Add(H("Sub", 1));
        Save(plain);
        Assert.Single(plain.TextEncodingWarnings);
    }

    // ── The number's style: the checks the style of a drawing run gets ───────

    [Fact]
    public void AFontHandleAnotherDocumentEmbedded_onAnEmptyFirstRun_isRefusedBeforeLayout()
    {
        using var other = new Document();
        var foreign = new TextStyle { FontRef = other.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 12 };
        using var doc = NewDoc(Numbering());
        doc.Add(new Heading([new TextRun("", foreign), new TextRun("Title", Plain)]));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("Heading 0", ex.Message, StringComparison.Ordinal);
        Assert.Contains("belongs to a different document", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", ex.Message, StringComparison.Ordinal);

        // Before any layout: the refusal repeats, and the document saves once numbering is off,
        // as it does on a document that never had numbering.
        Assert.Contains("different document", Assert.Throws<InvalidOperationException>(() => Save(doc)).Message, StringComparison.Ordinal);
        doc.HeadingNumbering = null;
        Assert.Equal(["Title"], Lines(Save(doc)));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("", true)]
    [InlineData("Title", false)]
    [InlineData("Title", true)]
    public void AForeignFontHandle_isRefusedBeforeLayout_whatTheFirstRunHolds_andWhetherItLinks(
        string first, bool link)
    {
        using var other = new Document();
        var foreign = new TextStyle
        {
            FontRef = other.UseTrueTypeFont(FontReportSupport.DejaVuBytes),
            FontSize = 12,
            LinkUri = link ? "https://example.com/" : null,
        };
        using var doc = NewDoc(Numbering());
        doc.Add(new Heading([new TextRun(first, foreign), new TextRun("Rest", Plain)]));

        // Before any layout: both saves refuse it with the same message, and neither says the
        // document cannot be saved again.
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("Nothing has been laid out", ex.Message, StringComparison.Ordinal);
        Assert.Equal(ex.Message, Assert.Throws<InvalidOperationException>(() => Save(doc)).Message);
    }

    [Fact]
    public void AForeignFontHandle_underAResourceNameThisDocumentDefines_isNotRefused()
    {
        using var other = new Document();
        var font = other.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
        var foreign = new TextStyle { FontRef = font, FontSize = 12 };
        using var doc = NewDoc(Numbering());

        // The same font bytes get the same resource name here, so the save has a font of that name
        // to draw in: the handle is drawable, and the refusal reads CanDrawFont, not the owner.
        _ = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
        doc.Add(new Heading([new TextRun("", foreign), new TextRun("Title", Plain)]));
        Assert.NotEmpty(Save(doc));
    }

    [Fact]
    public void AFontHandleAnotherDocumentEmbedded_isNotRefusedForAnUnnumberedHeading()
    {
        using var other = new Document();
        var foreign = new TextStyle { FontRef = other.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 12 };
        using var doc = NewDoc(Numbering());
        doc.Add(new Heading([new TextRun("", foreign), new TextRun("Title", Plain)]) { Numbered = false });
        Assert.Equal(["Title"], Lines(Save(doc)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFirstRunThatDrawsText_inANonFiniteStyle_isRefusedBeforeLayout_whetherOrNotItIsALink(bool link)
    {
        var bad = new TextStyle { Font = Standard14.Helvetica, FontSize = double.NaN, LinkUri = link ? "https://example.com/" : null };
        using var doc = NewDoc(Numbering());
        doc.Add(new Heading([new TextRun("Title", bad)]));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("Nothing has been laid out", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("cannot be saved again", Assert.Throws<InvalidOperationException>(() => Save(doc)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyLinkedFirstRun_inANonFiniteStyle_isRefusedBeforeLayout()
    {
        var bad = new TextStyle { Font = Standard14.Helvetica, FontSize = double.NaN, LinkUri = "https://example.com/" };
        using var doc = NewDoc(Numbering());
        doc.Add(new Heading([new TextRun("", bad), new TextRun("Title", Plain)]));
        Assert.Contains("Nothing has been laid out", Assert.Throws<InvalidOperationException>(() => Save(doc)).Message, StringComparison.Ordinal);
        doc.HeadingNumbering = null;
        Assert.Equal(["Title"], Lines(Save(doc)));
    }

    // ── Which refusals a number's text and a label share with a run ──────────

    private enum Member { Separator, Suffix, TitleSeparator }

    // The outcome a save has: saved, refused before any layout (a retry repeats the refusal), or
    // refused after it (a retry says the document cannot be saved again).
    private static string Outcome(Document doc)
    {
        try
        {
            Save(doc);
            return "saved";
        }
        catch (Exception)
        {
            try
            {
                Save(doc);
                return "saved on retry";
            }
            catch (Exception retry)
            {
                return retry.Message.Contains("cannot be saved again", StringComparison.Ordinal) ? "after layout" : "before layout";
            }
        }
    }

    // Each row is a style and a claim; the character is the one the row is about.
    public static TheoryData<string, PdfConformance, bool, bool, bool, char> NumberTextRows() => new()
    {
        { "Helvetica, no claim", PdfConformance.None, false, false, false, '\u2603' },
        { "Helvetica, no claim, strict", PdfConformance.None, false, false, true, '\u2603' },
        { "embedded, no chain, PDF/A-2b", PdfConformance.PdfA2b, true, false, false, '\u2603' },
        { "embedded, no chain, PDF/A-2b, strict", PdfConformance.PdfA2b, true, false, true, '\u2603' },
        { "chain, PDF/A-2b", PdfConformance.PdfA2b, true, true, false, '\u2603' },
        { "chain, no claim", PdfConformance.None, true, true, false, '\u2603' },
        { "Helvetica with a chain, PDF/A-2b", PdfConformance.PdfA2b, false, true, false, '\u2603' },
        { "chain, PDF/A-2u, U+FEFF", PdfConformance.PdfA2u, true, true, false, '\uFEFF' },
    };

    [Theory]
    [MemberData(nameof(NumberTextRows))]
    public void TheNumbersText_isRefusedOrReported_asADirectRunOfTheSameTextIs(
        string row, PdfConformance claim, bool embedded, bool chain, bool strict, char c)
    {
        _ = row;
        foreach (var member in Enum.GetValues<Member>())
        {
            var text = c.ToString();
            var numbering = member switch
            {
                Member.Separator => new HeadingNumbering { Separator = text },
                Member.Suffix => new HeadingNumbering { Suffix = text },
                _ => new HeadingNumbering { TitleSeparator = text },
            };

            // The numbered document and the one whose runs hold the text the number draws.
            string[] drawn = member switch
            {
                Member.Separator => ["1 A", "1" + text + "1 B"],
                Member.Suffix => ["1" + text + " A", "2" + text + " B"],
                _ => ["1" + text + "A", "2" + text + "B"],
            };
            var levels = member == Member.Separator ? new[] { 0, 1 } : [0, 0];

            Document Build(bool numbered)
            {
                var doc = FontReportSupport.NewDocument(claim);
                doc.StrictDiagnostics = strict;
                if (numbered) doc.HeadingNumbering = numbering;
                var style = new TextStyle { FontSize = 12 };
                if (embedded)
                {
                    var sans = doc.UseTrueTypeFont(File.ReadAllBytes(Liberation));
                    style = new TextStyle { FontRef = sans, FontSize = 12, FallbackFonts = chain ? [sans] : [] };
                }
                else
                {
                    style = new TextStyle
                    {
                        Font = Standard14.Helvetica,
                        FontSize = 12,
                        FallbackFonts = chain ? [doc.UseTrueTypeFont(File.ReadAllBytes(Liberation))] : [],
                    };
                }

                var titles = new[] { "A", "B" };
                for (var i = 0; i < 2; i++)
                {
                    var runs = numbered ? [new TextRun(titles[i], style)] : new[] { new TextRun(drawn[i], style) };
                    doc.Add(new Heading(runs) { Level = levels[i] });
                }

                return doc;
            }

            using var withNumbering = Build(true);
            using var direct = Build(false);
            Assert.True(
                Outcome(withNumbering) == Outcome(direct),
                $"{row}, {member}: numbered {Outcome(withNumbering)}, direct run {Outcome(direct)}");
        }
    }

    [Fact]
    public void ASeparatorAChainRefuses_namesTheHeadingsNumber_inEveryMember()
    {
        foreach (var member in Enum.GetValues<Member>())
        {
            using var doc = FontReportSupport.NewDocument(PdfConformance.PdfA2b);
            doc.HeadingNumbering = member switch
            {
                Member.Separator => new HeadingNumbering { Separator = "\u2603" },
                Member.Suffix => new HeadingNumbering { Suffix = "\u2603" },
                _ => new HeadingNumbering { TitleSeparator = "\u2603" },
            };
            var sans = doc.UseTrueTypeFont(File.ReadAllBytes(Liberation));
            var chained = new TextStyle { FontRef = sans, FontSize = 12, FallbackFonts = [sans] };
            doc.Add(new Heading("A", chained));
            doc.Add(new Heading("B", chained) { Level = 1 });
            var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
            Assert.Contains("the number drawn before its text", ex.Message, StringComparison.Ordinal);
            Assert.Contains("U+2603", ex.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheNumbersText_readsAnEmSpaceAsASpace_asAParagraphReadsARun()
    {
        Document Build(bool numbered)
        {
            var (doc, chained, _) = LabelDocument(true, "");
            doc.HeadingNumbering = numbered ? new HeadingNumbering { Separator = "\u2003" } : null;
            doc.Add(new Heading("A", chained));
            doc.Add(new Heading(numbered ? "B" : "1\u20031 B", chained) { Level = 1 });
            return doc;
        }

        using var withNumbering = Build(true);
        using var direct = Build(false);
        Assert.Equal("saved", Outcome(direct));
        Assert.Equal("saved", Outcome(withNumbering));
    }

    // A label is read for its chain where the layout reads the item that holds it, as a direct
    // run is, and by the rule of the element: a cell reads an em space as itself, a paragraph as
    // a space.
    private static (Document Doc, TextStyle Chain, TextStyle Plain) LabelDocument(bool titled, string title)
    {
        var doc = FontReportSupport.NewDocument(PdfConformance.PdfA2b);
        doc.HeadingNumbering = new HeadingNumbering { Separator = "\u2603" };
        var dejavu = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
        var letters = new[] { (int)' ', '1', 'A', 'B', 'a', 'b' }.Concat(title.Select(ch => (int)ch).Where(ch => ch is not (0x2003 or 0x2603))).ToArray();
        var syn = doc.UseTrueTypeFont(FontReportSupport.SyntheticOutlineFont("SynLabel", letters));
        var plain = new TextStyle { FontRef = dejavu, FontSize = 12 };
        var chained = new TextStyle { FontRef = syn, FontSize = 12, FallbackFonts = [syn] };
        _ = titled;
        return (doc, chained, plain);
    }

    [Fact]
    public void ANumberOnlyLabel_withASeparatorTheChainLacks_isRefusedBeforeLayout()
    {
        var (doc, chained, plain) = LabelDocument(false, "");
        using (doc)
        {
            doc.Add(new Heading("A", plain) { Anchor = "a" });
            doc.Add(new Heading("B", plain) { Level = 1, Anchor = "b" });
            doc.Add(new Paragraph([TextRun.HeadingReference("b", chained)]));
            var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
            Assert.Contains("U+2603", ex.Message, StringComparison.Ordinal);
            Assert.Contains("the label of the heading reference", ex.Message, StringComparison.Ordinal);
            doc.Conformance = PdfConformance.None;
            Assert.NotEmpty(Save(doc));
        }
    }

    [Fact]
    public void ALabelInACell_readsAnEmSpaceAsItself_andInAParagraphAsASpace()
    {
        var (cellDoc, chained, plain) = LabelDocument(true, "A\u2003B");
        using (cellDoc)
        {
            cellDoc.Add(new Heading("A\u2003B", plain) { Anchor = "a" });
            var table = new Elements.Table.TableElement();
            table.AddRow().AddCell(new Elements.Table.Cell([TextRun.HeadingReference("a", chained, includeTitle: true)]));
            cellDoc.Add(table);
            var ex = Assert.Throws<InvalidOperationException>(() => Save(cellDoc));
            Assert.Contains("U+2003", ex.Message, StringComparison.Ordinal);

            // Before any layout: the draw-time check raises the same refusal, after it.
            Assert.DoesNotContain("cannot be saved again", Assert.Throws<InvalidOperationException>(() => Save(cellDoc)).Message, StringComparison.Ordinal);
        }

        var (paragraphDoc, chained2, plain2) = LabelDocument(true, "A\u2003B");
        using (paragraphDoc)
        {
            paragraphDoc.Add(new Heading("A\u2003B", plain2) { Anchor = "a" });
            paragraphDoc.Add(new Paragraph([TextRun.HeadingReference("a", chained2, includeTitle: true)]));
            Assert.NotEmpty(Save(paragraphDoc));
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void ALabelBelowTheSecondListLevel_isReadForItsChain_onlyWhereTheLayoutReadsTheItem(bool deepLevels, bool refused)
    {
        var (doc, chained, plain) = LabelDocument(true, "Snow \u2603");
        using (doc)
        {
            doc.DrawNestedListLevels = deepLevels;
            doc.Add(new Heading("Snow \u2603", plain) { Anchor = "s" });
            var deep = new ListItem([TextRun.HeadingReference("s", chained, includeTitle: true)]);
            var list = new ListElement().Add(new ListItem("t", plain).AddChild(new ListItem("m", plain).AddChild(deep)));
            doc.Add(list);
            if (refused)
            {
                // Before any layout: the draw-time check throws the same U+2603 refusal after it,
                // so a retry must repeat it and not say the document cannot be saved again.
                var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
                Assert.Contains("U+2603", ex.Message, StringComparison.Ordinal);
                var retry = Assert.Throws<InvalidOperationException>(() => Save(doc));
                Assert.Equal(ex.Message, retry.Message);
                const string unretryable = "cannot be saved again";
                Assert.DoesNotContain(unretryable, retry.Message, StringComparison.Ordinal);
            }
            else
            {
                Assert.NotEmpty(Save(doc));
            }
        }
    }

    // The label copies the heading's text. What a lone surrogate there meets is a row of the table
    // on HeadingNumbering; the rows below check the cases of that row against a direct run.
    private static Document SurrogateTitleDocument(
        bool embedded, bool reference, bool includeTitle)
    {
        var doc = FontReportSupport.NewDocument(PdfConformance.None);
        doc.HeadingNumbering = Numbering();
        var style = embedded
            ? new TextStyle
            {
                FontRef = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes),
                FontSize = 12,
            }
            : Plain;
        var title = "A" + Unit("D800");
        var text = includeTitle ? "1 " + title : "1";
        doc.Add(new Heading(title, Plain) { Anchor = "h" });
        var run = reference
            ? TextRun.HeadingReference("h", style, includeTitle)
            : new TextRun(text, style);
        doc.Add(new Paragraph([run]));
        return doc;
    }

    [Theory]
    [InlineData(true, true, "after layout", typeof(ArgumentException))]
    [InlineData(true, false, "saved", null)]
    [InlineData(false, true, "saved", null)]
    [InlineData(false, false, "saved", null)]
    public void AHeadingReferenceWhoseTitleHoldsALoneSurrogate_getsTheOutcomeOfADirectRunOfTheSameText(
        bool embedded, bool includeTitle, string outcome, Type? exception)
    {
        using var viaReference = SurrogateTitleDocument(embedded, true, includeTitle);
        using var direct = SurrogateTitleDocument(embedded, false, includeTitle);
        Assert.Equal(outcome, Outcome(direct));
        Assert.Equal(outcome, Outcome(viaReference));
        if (exception is null) return;

        using var again = SurrogateTitleDocument(embedded, true, includeTitle);
        Assert.IsType(exception, Record.Exception(() => Save(again)));
        var retry = Assert.Throws<InvalidOperationException>(() => Save(again));
        Assert.Contains("cannot be saved again", retry.Message, StringComparison.Ordinal);
    }

    // A leaf at the given level of a list with DrawNestedListLevels on: a heading reference label
    // there is read as a direct run holding the same text is, with the limits of that read. The
    // number-only label sits under a level-1 heading, so its number holds the separator.
    private static Document DeepLabelDocument(
        int level, bool reference, string title = "Snow ☃", bool includeTitle = true)
    {
        var (doc, chained, plain) = LabelDocument(true, title);
        doc.DrawNestedListLevels = true;
        if (!reference) doc.HeadingNumbering = null;
        string text;
        if (includeTitle)
        {
            doc.Add(new Heading(title, plain) { Anchor = "s" });
            text = "1 " + title;
        }
        else
        {
            doc.Add(new Heading("Parent", plain));
            doc.Add(new Heading("Child", plain) { Level = 1, Anchor = "s" });
            text = "1☃1";
        }

        var node = reference
            ? new ListItem([TextRun.HeadingReference("s", chained, includeTitle)])
            : new ListItem([new TextRun(text, chained)]);
        for (var l = level - 1; l >= 1; l--) node = new ListItem("x", plain).AddChild(node);
        doc.Add(new ListElement().Add(node));
        return doc;
    }

    [Theory]
    [InlineData(3, "before layout")]
    [InlineData(100, "before layout")]
    // Level 101 is not drawn. Pins today's behaviour; not a contract.
    [InlineData(101, "saved")]
    public void ALabelInAListItem_isReadWhereADirectRunInThatItemIs_underTheLimitsOfThatRead(
        int level, string outcome)
    {
        using var viaReference = DeepLabelDocument(level, reference: true);
        using var direct = DeepLabelDocument(level, reference: false);
        Assert.Equal(outcome, Outcome(direct));
        Assert.Equal(outcome, Outcome(viaReference));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(9)]
    [InlineData(50)]
    [InlineData(100)]
    public void ANumberOnlyLabelInADeepListItem_isRefusedBeforeLayout_asADirectRunIs(int level)
    {
        using var viaReference = DeepLabelDocument(level, reference: true, includeTitle: false);
        using var direct = DeepLabelDocument(level, reference: false, includeTitle: false);
        Assert.Equal("before layout", Outcome(direct));
        Assert.Equal("before layout", Outcome(viaReference));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(9)]
    public void ADeepLabelWithAnEmSpace_isReadByTheRuleOfAList_asADirectRunIs(int level)
    {
        // A list reads an em space as a space, as a paragraph does; a cell reads it as itself.
        using var viaReference = DeepLabelDocument(level, reference: true, title: "A B");
        using var direct = DeepLabelDocument(level, reference: false, title: "A B");
        Assert.Equal("saved", Outcome(direct));
        Assert.Equal("saved", Outcome(viaReference));
    }

    [Fact]
    public void UnderUa_aNumberedDocument_takesH7AfterH6_andWritesASkipPastItAsH6()
    {
        Document Build(int last)
        {
            var doc = FontReportSupport.NewDocument(PdfConformance.PdfUA1);
            doc.HeadingNumbering = Numbering();
            var style = new TextStyle { FontRef = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 12 };
            for (var level = 0; level <= 5; level++) doc.Add(new Heading("L" + level, style) { Level = level });
            doc.Add(new Heading("Past", style) { Level = last, Numbered = false });
            return doc;
        }

        using var next = Build(6);
        Assert.Equal("H7", ClaimReportSupport.HeadingTypes(Save(next))[^1]);

        // Level 7 would be H8 after H6.
        using var skips = Build(7);
        Assert.Equal("H6", ClaimReportSupport.HeadingTypes(Save(skips))[^1]);
    }

    // ── What a reference does not disturb ────────────────────────────────────

    [Fact]
    public void AHeadingReference_keepsItsNumber_besideAPageReferenceToTheSameHeading()
    {
        // Start 7 makes the number differ from the page the heading is on, which is 1.
        using var doc = NewDoc(new HeadingNumbering { Start = 7 });
        doc.Add(H("One", 0, "one"));
        doc.Add(new Paragraph([
            new TextRun("see ", Plain), TextRun.HeadingReference("one", Plain),
            new TextRun(" on page ", Plain), TextRun.PageReference("one", Plain)]));
        Assert.Contains("see 7 on page 1", Lines(Save(doc)));
    }

    private static int MeasureRunsOf(bool withHeadingReference)
    {
        var renderer = new DocumentRenderer(NewPdf(), Page, Margins) { HeadingNumbering = Numbering() };
        renderer.Add(new HeadingRenderer(new Heading("One", Body) { Anchor = "one" }));
        List<TextRun> runs = withHeadingReference ? [TextRun.HeadingReference("one", Body)] : [new TextRun("1", Body)];
        renderer.Add(new ParagraphRenderer(new Paragraph(runs)));
        Render(renderer);
        return renderer.MeasureRuns;
    }

    [Fact]
    public void ADocumentWhoseOnlyReferenceIsAHeadingReference_takesNoMoreMeasureRunsThanOneWithText()
    {
        Assert.Equal(MeasureRunsOf(false), MeasureRunsOf(true));
    }

    [Fact]
    public void TheLabelBound_coversTheLongestHeadingReferenceLabel()
    {
        var title = new string('x', 100);
        var renderer = new DocumentRenderer(NewPdf(), Page, Margins) { HeadingNumbering = Numbering() };
        renderer.Add(new HeadingRenderer(new Heading(title, Body) { Anchor = "t" }));
        renderer.Add(new ParagraphRenderer(new Paragraph([TextRun.HeadingReference("t", Body, includeTitle: true)])));
        Render(renderer);

        // "1", the title separator and the title.
        Assert.True(renderer.ReferenceTable!.LabelBound >= 1 + 1 + 100, $"bound {renderer.ReferenceTable.LabelBound}");
    }

    [Fact]
    public void TheContinuationBound_ofANumberedHeading_countsTheNumberItDraws()
    {
        var heading = new HeadingRenderer(new Heading("abc", Body));
        NavigationPlan.Build([heading], PdfConformance.None, null, null, numbering: Numbering());
        var probe = new DocumentRenderer(new PdfDocument(), Page, Margins);

        // 2, the three characters of the title and "1 ".
        Assert.Equal(2 + 3 + 2, probe.ContinuationBoundOf(heading));
    }

    [Fact]
    public void AControlCharacterInATitle_readsAsASpaceInTheLabel()
    {
        var renderer = new DocumentRenderer(NewPdf(), Page, Margins) { HeadingNumbering = Numbering() };
        renderer.Add(new HeadingRenderer(new Heading("Tab\there", Body) { Anchor = "t" }));
        renderer.Add(new ParagraphRenderer(new Paragraph([TextRun.HeadingReference("t", Body, includeTitle: true)])));
        Render(renderer);
        Assert.Equal("1 Tab here", renderer.ReferenceTable!.ResolvedText);
    }

    [Fact]
    public void UnnumberedHeadings_atAnyLevel_takePartInNothing_whenTheDocumentNumbers()
    {
        using var doc = NewDoc(Numbering());
        doc.Add(H("Minus", -1, numbered: false));
        doc.Add(H("One"));
        doc.Add(H("Six", 6, numbered: false));
        doc.Add(H("Seven", 7, numbered: false));
        doc.Add(H("Two"));
        Assert.Equal(["Minus", "1 One", "Six", "Seven", "2 Two"], Lines(Save(doc)));
    }

    [Fact]
    public void AnEmptyHeading_doesNotDrawTheWhiteSpaceThatEndsItsNumber_butTheOutlineKeepsIt()
    {
        using var doc = NewDoc(new HeadingNumbering { TitleSeparator = ": " });
        doc.Add(new Heading("", Plain));
        var pdf = Save(doc);
        Assert.Equal(["1:"], Lines(pdf));
        Assert.Equal(["1: "], OutlineTitles(pdf));
    }

    [Fact]
    public void AHeadingReferenceInABand_isRefusedAsAHeadingReference()
    {
        var ex = Assert.Throws<ArgumentException>(() => new BandZone([TextRun.HeadingReference("a", Plain)]));
        Assert.Contains("is a heading reference", ex.Message, StringComparison.Ordinal);
        var page = Assert.Throws<ArgumentException>(() => new BandZone([TextRun.PageReference("a", Plain)]));
        Assert.Contains("is a page reference", page.Message, StringComparison.Ordinal);
    }

    // ── No numbering: the bytes ──────────────────────────────────────────────

    [Fact]
    public void ADocumentWithoutNumbering_isByteIdentical_whateverNumberedSays()
    {
        byte[] Build(bool numbered)
        {
            var doc = NewDoc();
            doc.Tagged = true;
            doc.Timestamp = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
            doc.DocumentId = new byte[16];
            doc.Add(new Heading("A", Plain) { Numbered = numbered });
            doc.Add(new Heading("B", Plain) { Level = 1, Numbered = numbered });
            return Save(doc);
        }

        Assert.Equal(Build(true), Build(false));
    }

    // ── Oracles ──────────────────────────────────────────────────────────────

    private static Document Oracle(PdfConformance claim, bool references)
    {
        var doc = FontReportSupport.NewDocument(claim);
        doc.PageSize = new PdfRectangle(0, 0, 400, 500);
        doc.Margins = new EdgeInsets(40);
        doc.Info.Title = "Numbered";
        doc.Language = "en-US";
        doc.HeadingNumbering = new HeadingNumbering { Formats = [NumberingFormat.Decimal, NumberingFormat.LowerAlpha], Suffix = "." };
        var font = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
        var style = new TextStyle { FontRef = font, FontSize = 12 };
        doc.Add(new Heading("Introduction", style) { Anchor = "intro" });
        doc.Add(new Paragraph("Body text of the introduction.", style));
        doc.Add(new Heading("Background", style) { Level = 1 });
        doc.Add(new Heading("Contents-like, unnumbered", style) { Level = 1, Numbered = false });
        doc.Add(new Heading("Method", style));
        if (references)
            doc.Add(new Paragraph([new TextRun("See section ", style), TextRun.HeadingReference("intro", style, includeTitle: true), new TextRun(".", style)]));
        return doc;
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a, "2a", true)]
    [InlineData(PdfConformance.PdfA2u, "2u", true)]
    [InlineData(PdfConformance.PdfUA1, "ua1", false)]
    public void TheNumberedDocument_hasNoVeraPdfFailure(PdfConformance claim, string flavour, bool references)
    {
        using var doc = Oracle(claim, references);
        var pdf = FontReportSupport.Save(doc);
        Assert.Empty(FontReportSupport.FailedRules(FontReportSupport.VeraPdf(flavour, pdf)));
    }

    [Fact]
    public void TheNumberedDocument_readsAsTextInOrder_inPoppler()
    {
        using var doc = Oracle(PdfConformance.PdfA2u, references: true);
        var pdf = FontReportSupport.Save(doc);
        using var dir = new FontReportSupport.TempDir();
        var path = dir.Path("n.pdf");
        File.WriteAllBytes(path, pdf);
        if (!ExternalTool.TryRun("pdftotext", [path, "-"], out var exit, out var text, out var err, out var timedOut))
            OracleGate.Unavailable("pdftotext");
        Assert.True(exit == 0 && !timedOut, err);
        Assert.Contains("1. Introduction", text, StringComparison.Ordinal);
        Assert.Contains("1.a. Background", text, StringComparison.Ordinal);
        Assert.Contains("2. Method", text, StringComparison.Ordinal);
        Assert.Contains("See section 1 Introduction.", text.ReplaceLineEndings(" "), StringComparison.Ordinal);
    }
}
