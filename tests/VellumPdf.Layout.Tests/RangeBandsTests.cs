// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #789: a header and a footer per page-label range, <c>{rangepages}</c>, and the one text area.
/// A page is 300 x 300 pt with 20 pt margins and Helvetica 12 bands, 18.4 pt by default. A paragraph
/// with a 150 pt top margin leaves room for no second one, so each such paragraph is a page. Every
/// expectation is worked out from the geometry, not read back from the layout code.
/// </summary>
public sealed class RangeBandsTests
{
    private static readonly TextStyle Plain = new() { Font = Standard14.Helvetica, FontSize = 12 };
    private static readonly TextStyle Mono = new() { Font = Standard14.Courier, FontSize = 12 };

    private static Document Doc() => NewDoc(300, 300);

    private static Paragraph Tall(string text, TextStyle? style = null) =>
        new(text, style ?? Mono) { Margins = new EdgeInsets(150, 0, 0, 0) };

    private static RunningBand Band(string template, double? height = null, bool rangePages = false) =>
        new(template, Plain) { Height = height, RangePagesToken = rangePages };

    private static string[] ShownOf(string page) => [.. Shown(page)];

    /// <summary>The page contents of a save.</summary>
    private static List<string> Pages(Document doc) => PageContents(Save(doc));

    private static double BaselineOf(string page, string text)
    {
        // The y of the Tm that precedes the Tj showing exactly this text.
        var m = Regex.Match(page, @"1 0 0 1 \S+ (\S+) Tm\n\(" + Regex.Escape(text) + @"\) Tj");
        Assert.True(m.Success, $"no text '{text}' on the page:\n{page}");
        return double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    // ── Acceptance 1: the issue's document ───────────────────────────────────

    private static Document IssueDocument(bool tagged = false)
    {
        var doc = Doc();
        doc.Tagged = tagged;
        doc.Header = Band("HDR");
        doc.Footer = Band("FTR {page}");

        // Title page and colophon: a roman range from 1, no bands.
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman) { NoHeader = true, NoFooter = true };
        doc.Add(Tall("title"));
        doc.Add(new PageBreak());
        doc.Add(Tall("colophon"));

        // Front matter from iii: the document's header, a footer of its own.
        doc.Add(new PageBreak
        {
            PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman, null, 3) { Footer = Band("roman {page}") },
        });
        doc.Add(Tall("preface one"));
        doc.Add(new PageBreak());
        doc.Add(Tall("preface two"));

        // Body from 1, counting its own pages.
        doc.Add(new PageBreak
        {
            PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal)
            {
                Footer = Band("page {page} of {rangepages}", rangePages: true),
            },
        });
        for (var i = 1; i <= 3; i++)
        {
            doc.Add(Tall($"body {i}"));
            if (i < 3) doc.Add(new PageBreak());
        }

        return doc;
    }

    [Fact]
    public void IssueDocument_labelsFootersAndAbsentBandsPerPage()
    {
        using var doc = IssueDocument();
        var pages = Pages(doc);

        Assert.Equal(7, pages.Count);
        Assert.Equal(["title"], ShownOf(pages[0]));
        Assert.Equal(["colophon"], ShownOf(pages[1]));
        Assert.Equal(["HDR", "preface one", "roman iii"], ShownOf(pages[2]).OrderBy(s => s == "HDR" ? 0 : s == "roman iii" ? 2 : 1).ToArray());
        Assert.Contains("roman iv", ShownOf(pages[3]));
        Assert.Contains("HDR", ShownOf(pages[3]));
        for (var i = 0; i < 3; i++)
        {
            var page = pages[4 + i];
            Assert.Contains($"page {i + 1} of 3", ShownOf(page));
            Assert.Contains("HDR", ShownOf(page));
            Assert.DoesNotContain("FTR", string.Concat(ShownOf(page)), StringComparison.Ordinal);
        }

        // The first two pages hold no band operator and use no font only a band uses: one font, the
        // body's Courier, where a page with bands holds two.
        Assert.Single(Regex.Matches(pages[0], @"/F\d+ \S+ Tf").Select(m => m.Value.Split(' ')[0]).Distinct());
        Assert.Equal(2, Regex.Matches(pages[2], @"/F\d+ \S+ Tf").Select(m => m.Value.Split(' ')[0]).Distinct().Count());
    }

    [Fact]
    public void IssueDocument_writesTheLabelRanges()
    {
        using var doc = IssueDocument();
        var text = System.Text.Encoding.Latin1.GetString(Save(doc));
        Assert.Contains("/Nums [0 <<\n/S /r\n>> 2 <<\n/S /r\n/St 3\n>> 4 <<\n/S /D\n>>]", text, StringComparison.Ordinal);
    }

    [Fact]
    public void IssueDocument_taggedBandsAreArtifactMarkedContentLikeTheDocumentsOwn()
    {
        using var doc = IssueDocument(tagged: true);
        var pages = Pages(doc);
        foreach (var i in new[] { 2, 4 })
        {
            var page = pages[i];
            Assert.Contains("/Artifact BMC", page, StringComparison.Ordinal);
            Assert.DoesNotContain("/Pagination", page, StringComparison.Ordinal);
        }

        // The footer of a body page sits inside /Artifact BMC ... EMC.
        Assert.Matches(@"/Artifact BMC\nBT\n[^\n]*\n[^\n]*\n[^\n]*\n\(page 1 of 3\) Tj\nET\nEMC", pages[4]);
        Assert.DoesNotContain("/Artifact", pages[0], StringComparison.Ordinal);
    }

    // ── Acceptance 2: the text area is one ───────────────────────────────────

    [Fact]
    public void ATallerRangeBand_growsTheReserveOnEveryPage()
    {
        // The document's header is 18.4 pt; the range's is 40 pt. The first page is in no range.
        var withRange = Doc();
        withRange.Header = Band("H");
        withRange.Add(Tall("one"));
        withRange.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = Band("T", 40) } });
        withRange.Add(Tall("two"));

        var reference = Doc();
        reference.Header = Band("H", 40);
        reference.Add(Tall("one"));
        reference.Add(new PageBreak());
        reference.Add(Tall("two"));

        var a = Pages(withRange);
        var b = Pages(reference);
        Assert.Equal(2, a.Count);
        Assert.Equal(BaselineOf(b[0], "one"), BaselineOf(a[0], "one"));
        Assert.Equal(BaselineOf(b[1], "two"), BaselineOf(a[1], "two"));

        // The document's own header keeps its own height on the page it draws: from the top margin
        // down, 18.4 pt tall, so the baseline is where an 18.4 pt band puts it.
        Assert.Equal(300 - (20 + 18.4 - (18.4 - 12) / 2), BaselineOf(a[0], "H"), 3);
    }

    [Fact]
    public void AShorterRangeBand_isDrawnFromItsOwnEdge_notCentredInTheReserve()
    {
        var doc = Doc();
        doc.Header = Band("D", 40);
        doc.Footer = Band("F", 40);
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal)
        {
            Header = new RunningBand("S", Plain) { Height = 20, Rule = new BandRule(BandRulePosition.Below, 1) },
            Footer = Band("T", 20),
        };
        doc.Add(Tall("body"));
        var page = Pages(doc)[0];

        // A header of 20 pt from the top margin: baseline at 20 + 20 - (20 - 12) / 2 = 36 down. Centred in
        // the 40 pt reserve it would be 46 down, which is 254 up.
        Assert.Equal(264, BaselineOf(page, "S"), 3);
        // A footer of 20 pt ends at the bottom margin: its box is 260 to 280, baseline 276 down. Centred
        // in the reserve it would be 266 down, which is 34 up.
        Assert.Equal(24, BaselineOf(page, "T"), 3);
        // The rule sits at the band's own lower edge: 20 + 20 - 0.5 = 39.5 down.
        Assert.Matches(@"(?m)^\S+ 260\.5 m$", page);
        // The text area is the reserve's: the body starts below 40 pt of header.
        var body = BaselineOf(page, "body");
        Assert.True(body < 300 - 20 - 40 - 150, $"{body}");
    }

    [Fact]
    public void ARangeWithNoBand_leavesItsSpaceEmpty()
    {
        var doc = Doc();
        doc.Header = Band("D", 40);
        doc.Add(Tall("one"));
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { NoHeader = true } });
        doc.Add(Tall("two"));
        var pages = Pages(doc);

        Assert.Equal(BaselineOf(pages[0], "one"), BaselineOf(pages[1], "two"));
        Assert.DoesNotContain("D", ShownOf(pages[1]));
    }

    [Fact]
    public void WithOnlyRangeBands_thePagesAreCountedAndTheBandsDrawn()
    {
        // No band on the document: the counting pass must still run for {pages}.
        var doc = Doc();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Footer = Band("{page}/{pages}") };
        doc.Add(Tall("a"));
        doc.Add(new PageBreak());
        doc.Add(Tall("b"));
        var pages = Pages(doc);

        Assert.Contains("1/2", ShownOf(pages[0]));
        Assert.Contains("2/2", ShownOf(pages[1]));
    }

    [Fact]
    public void ABandThatIsOnlyEverInARange_stillCountsTowardTheReserve_evenWhenAnotherRangeReplacesIt()
    {
        // Both labelled breaks land on the same page: the later range wins and the first never labels
        // a page, but its band was part of the reserve before any page existed.
        var doc = Doc();
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = Band("X", 60) } });
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) });
        doc.Add(Tall("a"));
        var reference = Doc();
        reference.Header = Band("", 60);
        reference.Add(Tall("a"));

        Assert.Equal(BaselineOf(Pages(reference)[0], "a"), BaselineOf(Pages(doc)[0], "a"));
    }

    // ── Acceptance 3: {rangepages} ───────────────────────────────────────────

    private static Document Counting(Action<Document> body, string template = "{rangepages}/{pages}")
    {
        var doc = Doc();
        doc.Footer = Band(template, rangePages: true);
        body(doc);
        return doc;
    }

    private static string FooterOf(string page) => ShownOf(page).Last();

    [Fact]
    public void RangePages_withNoRange_equalsPages()
    {
        using var doc = Counting(d =>
        {
            d.Add(Tall("a"));
            d.Add(new PageBreak());
            d.Add(Tall("b"));
            d.Add(new PageBreak());
            d.Add(Tall("c"));
        });
        Assert.Equal(["3/3", "3/3", "3/3"], Pages(doc).Select(FooterOf));
    }

    [Fact]
    public void RangePages_pagesBeforeTheFirstRangeAreARangeOfTheirOwn()
    {
        using var doc = Counting(d =>
        {
            d.Add(Tall("a"));
            d.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman) });
            d.Add(Tall("b"));
            d.Add(new PageBreak());
            d.Add(Tall("c"));
            d.Add(new PageBreak());
            d.Add(Tall("d"));
        });
        Assert.Equal(["1/4", "3/4", "3/4", "3/4"], Pages(doc).Select(FooterOf));
    }

    [Fact]
    public void RangePages_aRectoBlankPageIsCountedInTheRangeBeforeTheBreak()
    {
        // Page 1 is in the document's range; the recto break must insert a blank page 2 before the
        // next range starts at page 3.
        using var doc = Counting(d =>
        {
            d.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal);
            d.Add(Tall("a"));
            d.Add(new PageBreak { Recto = true, PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) });
            d.Add(Tall("b"));
        });
        var pages = Pages(doc);

        Assert.Equal(3, pages.Count);
        Assert.Equal("2/3", FooterOf(pages[0]));
        Assert.Empty(ShownOf(pages[1]));
        Assert.Equal("1/3", FooterOf(pages[2]));
    }

    [Fact]
    public void RangePages_isDecimalWhateverTheStyle_andARangeUsedTwiceIsTwoRanges()
    {
        var shared = new PageLabelRange(PdfPageLabelStyle.UpperRoman);
        using var doc = Counting(d =>
        {
            d.Add(new PageBreak { PageLabel = shared });
            d.Add(Tall("a"));
            d.Add(new PageBreak());
            d.Add(Tall("b"));
            d.Add(new PageBreak { PageLabel = shared });
            d.Add(Tall("c"));
        }, "{page} {rangepages}");
        Assert.Equal(["I 2", "II 2", "I 1"], Pages(doc).Select(FooterOf));
    }

    [Fact]
    public void RangePages_inAZone_resolvesLikeAString()
    {
        var doc = Doc();
        doc.Footer = new RunningBand(
            BandZone.Empty, BandZone.Empty, new BandZone("{rangepages}", Plain))
        { RangePagesToken = true };
        doc.Add(Tall("a"));
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) });
        doc.Add(Tall("b"));
        doc.Add(new PageBreak());
        doc.Add(Tall("c"));
        Assert.Equal(["1", "2", "2"], Pages(doc).Select(FooterOf));
    }

    [Fact]
    public void RangePages_isOptIn_sothatTheLiteralTextPrintsAsBefore()
    {
        var doc = Doc();
        doc.Footer = new RunningBand("{rangepages}", Plain);
        doc.Add(Tall("a"));
        Assert.Equal("{rangepages}", FooterOf(Pages(doc)[0]));
        Assert.Equal("{rangepages}", doc.Footer.Resolve(1, 1));

        var on = new RunningBand("{rangepages}", Plain) { RangePagesToken = true };
        Assert.Equal("{rangepages}", on.Resolve(1, 1));
    }

    [Fact]
    public void RangePages_followsTheLastCountingRun_whenAPageReferenceMovesARangeStart()
    {
        // A page reference whose label gains characters wraps to a second line, which pushes the last
        // line of the filler onto page 2 and so moves the second range's start from page 2 to page 3.
        // Courier 10: 6 pt a character, 160 pt of line is 26 characters, 12 pt of leading, and a 140 pt
        // content area holds 11 lines.
        var mono = new TextStyle { Font = Standard14.Courier, FontSize = 10 };
        var doc = new Document { PageSize = new PdfRectangle(0, 0, 200, 200), Margins = new EdgeInsets(20) };
        doc.Footer = new RunningBand("{rangepages}", mono) { Height = 20, RangePagesToken = true };
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal);
        doc.Add(new Paragraph([new TextRun(new string('a', 24) + " ", mono), TextRun.PageReference("t", mono)]));
        doc.Add(new Paragraph(string.Join(" ", Enumerable.Repeat("filler", 10).Select((s, i) => new string('f', 25 - i % 2))), mono));
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal, "Chapter-") });
        doc.Add(new Paragraph("target", mono) { Anchor = "t" });

        var renderer = doc.CreateRenderer();
        var ms = new MemoryStream();
        renderer.Render(ms);
        var pages = PageContents(ms.ToArray());

        Assert.True(renderer.MeasureRuns >= 2, $"{renderer.MeasureRuns} counting runs");
        // The first range spans pages 1 and 2 once the label is long: its count is the last run's, 2,
        // where the first run, which read the one-character placeholder, counted 1.
        Assert.Equal(3, pages.Count);
        Assert.Equal("2", FooterOf(pages[0]));
        Assert.Equal("2", FooterOf(pages[1]));
        Assert.Equal("1", FooterOf(pages[2]));
    }

    // ── Refusals ─────────────────────────────────────────────────────────────

    [Fact]
    public void ABandAndNoBandTogether_isRefusedByTheSecondSetter_inEitherOrder()
    {
        var a = Assert.Throws<ArgumentException>(() => new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = Band("h"), NoHeader = true });
        Assert.Equal("NoHeader", a.ParamName);
        var b = Assert.Throws<ArgumentException>(() => new PageLabelRange(PdfPageLabelStyle.Decimal) { NoFooter = true, Footer = Band("f") });
        Assert.Equal("Footer", b.ParamName);

        // Not a conflict: false, and null.
        var ok = new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = Band("h"), NoHeader = false, Footer = null, NoFooter = true };
        Assert.NotNull(ok.Header);
        Assert.True(ok.NoFooter);
    }

    [Fact]
    public void ABandThatCannotBeDrawn_isRefusedWhereItIsSet()
    {
        Assert.Throws<ArgumentException>(() => new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = new RunningBand(null!) });
        foreach (var height in new[] { 0.0, -5, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            Assert.Throws<ArgumentOutOfRangeException>(() => new PageLabelRange(PdfPageLabelStyle.Decimal) { Footer = Band("f", height) });
        Assert.Throws<ArgumentException>(
            () => new PageLabelRange(PdfPageLabelStyle.Decimal)
            {
                Footer = new RunningBand("f", new TextStyle { Font = Standard14.Helvetica, FontSize = double.NaN }) { Height = 20 },
            });
    }

    [Fact]
    public void ADocumentBandWithAHeightThatCannotBeCompared_isRefusedBeforeAnyLayout_andTheDocumentStaysSaveable()
    {
        foreach (var height in new[] { -10.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            var doc = Doc();
            doc.Header = Band("d", height);
            doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = Band("r", 20) };
            doc.Add(Tall("a"));
            var ex = Assert.Throws<ArgumentException>(() => Save(doc));
            Assert.Equal("header", ex.ParamName);

            doc.Header = Band("d", 20);
            Assert.Contains("r", ShownOf(Pages(doc)[0]));
        }
    }

    [Fact]
    public void AStandard14RangeBandUnderAClaim_isRefusedBeforeLayout_naming_theRange()
    {
        var doc = Doc();
        doc.Conformance = PdfConformance.PdfA2b;
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Footer = Band("f") };
        doc.Add(Tall("a"));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("the footer of the range Document.PageLabel starts", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Helvetica", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARangeBandThatLinksToAUriUnderUa1_isRefusedBeforeLayout()
    {
        var doc = Doc();
        doc.Conformance = PdfConformance.PdfUA1;
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal)
        {
            Footer = new RunningBand("f", new TextStyle { LinkUri = "https://example.org/", FontRef = doc.LoadTrueTypeFont(DejaVuPath) }),
        };
        doc.Add(Tall("a"));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("URI", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Document.PageLabel", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AZonedRangeBandWhoseLogosDoNotFit_isRefusedBeforeLayout_naming_theRange()
    {
        var logo = LayoutImage.FromBytes(ImageFixtures.Png());
        var doc = new Document { PageSize = new PdfRectangle(0, 0, 60, 300), Margins = new EdgeInsets(20) };
        var band = new RunningBand(BandZone.Logo(logo), BandZone.Empty, BandZone.Logo(logo)) { Height = 30 };
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = band };
        doc.Add(new Paragraph("a", Mono));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.StartsWith("The header of the range Document.PageLabel starts", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTooTallMessage_namesTheRangeBandThatSetsTheReserve_andATieNamesTheDocument()
    {
        // 300 pt page, 40 pt of margins, a 250 pt header leaves 10 pt: a 150 pt paragraph is too tall.
        var doc = Doc();
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = Band("r", 250) } });
        doc.Add(Tall("a"));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("header 250.0pt, set by the header of the range PageBreak 0 starts", ex.Message, StringComparison.Ordinal);

        var tie = Doc();
        tie.Header = Band("d", 250);
        tie.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = Band("r", 250) } });
        tie.Add(Tall("a"));
        var tied = Assert.Throws<InvalidOperationException>(() => Save(tie));
        Assert.DoesNotContain("set by", tied.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AReserveThatLeavesNoContentArea_namesTheRange()
    {
        var doc = Doc();
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Footer = Band("r", 400) } });
        doc.Add(Tall("a"));
        var ex = Assert.Throws<ArgumentException>(() => Save(doc));
        Assert.Contains("the footer of the range PageBreak 0 starts", ex.Message, StringComparison.Ordinal);
    }

    // ── What a range band shares with the document's ─────────────────────────

    [Fact]
    public void ACutRangeBand_isReportedOncePerBand_andStrictModeRefusesIt()
    {
        var wide = new string('W', 200);
        var doc = Doc();
        doc.Footer = Band(wide);
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Footer = Band(wide + "{page}") };
        doc.Add(Tall("a"));
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Footer = Band(wide + "{pages}") } });
        doc.Add(Tall("b"));
        Save(doc);

        // The document's footer never draws (every page is in a range with its own), so it never cuts.
        Assert.Equal(2, doc.BandTruncations.Count);
        Assert.All(doc.BandTruncations, w => Assert.Equal(RunningBandKind.Footer, w.Band));
        Assert.Equal([1, 2], doc.BandTruncations.Select(w => w.PageNumber));
        var items = doc.Diagnostics.Where(d => d.Code == LayoutDiagnosticCode.BandTruncated).ToList();
        Assert.Equal(2, items.Count);
        Assert.Contains("the range Document.PageLabel starts", items[0].Message, StringComparison.Ordinal);
        Assert.Contains("the range PageBreak 1 starts", items[1].Message, StringComparison.Ordinal);

        var strict = Doc();
        strict.StrictDiagnostics = true;
        strict.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Footer = Band(wide) };
        strict.Add(Tall("a"));
        Assert.Throws<InvalidOperationException>(() => Save(strict));
    }

    [Fact]
    public void ABandTheDocumentAndARangeShare_isReportedOnce()
    {
        var wide = Band(new string('W', 200));
        var doc = Doc();
        doc.Footer = wide;
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Footer = wide };
        doc.Add(Tall("a"));
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) });
        doc.Add(Tall("b"));
        Save(doc);

        Assert.Single(doc.BandTruncations);
        Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.BandTruncated);
    }

    [Fact]
    public void ChapterTokenInARangeBand_printsTheChapter()
    {
        var doc = Doc();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal)
        {
            Header = new RunningBand("Ch: {chapter}", Plain) { ChapterToken = true },
        };
        doc.Add(new Heading("Alpha", Plain) { Level = 0 });
        doc.Add(Tall("a"));
        Assert.Contains("Ch: Alpha", ShownOf(Pages(doc)[0]));
    }

    [Fact]
    public void ARangeThatSetsOnlyAFooter_keepsTheDocumentsHeader_andOnlyAFooterlessKindIsDecidedOnItsOwn()
    {
        var doc = Doc();
        doc.Header = Band("DH");
        doc.Footer = Band("DF");
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Footer = Band("RF") };
        doc.Add(Tall("a"));
        var shown = ShownOf(Pages(doc)[0]);
        Assert.Contains("DH", shown);
        Assert.Contains("RF", shown);
        Assert.DoesNotContain("DF", shown);
    }

    [Fact]
    public void ADocumentWithNoRangeBandAndNoToken_drawsTheDocumentsBands()
    {
        var doc = Doc();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman);
        doc.Header = Band("H {page}");
        doc.Add(Tall("a"));
        Assert.Contains("H i", ShownOf(Pages(doc)[0]));
    }
}
