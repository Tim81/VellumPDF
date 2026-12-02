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
        using var doc = NewDoc(new HeadingNumbering { Formats = [HeadingNumberFormat.UpperRoman, HeadingNumberFormat.LowerAlpha, HeadingNumberFormat.Decimal] });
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
    [InlineData(HeadingNumberFormat.Decimal, 1, "1")]
    [InlineData(HeadingNumberFormat.Decimal, 4000, "4000")]
    [InlineData(HeadingNumberFormat.UpperRoman, 1, "I")]
    [InlineData(HeadingNumberFormat.UpperRoman, 4, "IV")]
    [InlineData(HeadingNumberFormat.UpperRoman, 26, "XXVI")]
    [InlineData(HeadingNumberFormat.UpperRoman, 27, "XXVII")]
    [InlineData(HeadingNumberFormat.UpperRoman, 3999, "MMMCMXCIX")]
    [InlineData(HeadingNumberFormat.LowerRoman, 1994, "mcmxciv")]
    [InlineData(HeadingNumberFormat.LowerRoman, 3999, "mmmcmxcix")]
    [InlineData(HeadingNumberFormat.UpperAlpha, 1, "A")]
    [InlineData(HeadingNumberFormat.UpperAlpha, 26, "Z")]
    [InlineData(HeadingNumberFormat.UpperAlpha, 27, "AA")]
    [InlineData(HeadingNumberFormat.UpperAlpha, 28, "AB")]
    [InlineData(HeadingNumberFormat.UpperAlpha, 52, "AZ")]
    [InlineData(HeadingNumberFormat.UpperAlpha, 53, "BA")]
    [InlineData(HeadingNumberFormat.LowerAlpha, 1, "a")]
    [InlineData(HeadingNumberFormat.LowerAlpha, 26, "z")]
    [InlineData(HeadingNumberFormat.LowerAlpha, 27, "aa")]
    [InlineData(HeadingNumberFormat.LowerAlpha, 28, "ab")]
    [InlineData(HeadingNumberFormat.LowerAlpha, 52, "az")]
    [InlineData(HeadingNumberFormat.LowerAlpha, 53, "ba")]
    public void EveryFormat_writesTheValue_asTheTableSays_inADocument(HeadingNumberFormat format, int value, string expected)
    {
        // Start is the value of the first heading, so the number is the formatted value itself.
        using var doc = NewDoc(new HeadingNumbering { Formats = [format], Start = value });
        doc.Add(H("T"));
        Assert.Equal([expected + " T"], Lines(Save(doc)));
    }

    [Theory]
    [InlineData(HeadingNumberFormat.UpperRoman)]
    [InlineData(HeadingNumberFormat.LowerRoman)]
    public void ARomanNumeralPast3999_isRefusedBeforeLayout_naming3999_andTheHeading(HeadingNumberFormat format)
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
        using var many = NewDoc(new HeadingNumbering { Formats = [HeadingNumberFormat.UpperRoman] });
        for (var i = 0; i < 4000; i++) many.Add(H("h"));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(many));
        Assert.Contains("Heading 3999", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARepeatedLetter_pastZ_isNotWhatTheFormatWrites()
    {
        Assert.Equal("AB", HeadingNumberTable.Format(28, HeadingNumberFormat.UpperAlpha));
        Assert.NotEqual("BB", HeadingNumberTable.Format(28, HeadingNumberFormat.UpperAlpha));
        Assert.Equal("BA", HeadingNumberTable.Format(53, HeadingNumberFormat.UpperAlpha));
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
        Assert.Single(OutlineTitles(pdf));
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
        doc.Add(new Paragraph([TextRun.HeadingReference("none", Plain)]));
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
        Assert.Throws<ArgumentOutOfRangeException>(() => new HeadingNumbering { Formats = [(HeadingNumberFormat)9] });
        Assert.Throws<ArgumentOutOfRangeException>(() => new HeadingNumbering { Start = 0 });
        Assert.Throws<ArgumentNullException>(() => new HeadingNumbering { Separator = null! });
        Assert.Throws<ArgumentNullException>(() => new HeadingNumbering { TitleSeparator = null! });
        Assert.Throws<ArgumentNullException>(() => new HeadingNumbering { Suffix = null! });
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
        doc.HeadingNumbering = new HeadingNumbering { Formats = [HeadingNumberFormat.Decimal, HeadingNumberFormat.LowerAlpha], Suffix = "." };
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
