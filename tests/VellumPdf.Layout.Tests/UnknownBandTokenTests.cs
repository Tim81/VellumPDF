// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using VellumPdf.Reader;
using static VellumPdf.Layout.Tests.UnknownBandTokenFixture;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #598: a brace token in a running band's text that the band does not replace is reported once per
/// band and token through <see cref="Document.Diagnostics"/>, and refused before any layout in strict
/// mode. A page is 300 x 300 pt with 20 pt margins; a paragraph with a 150 pt top margin is a page.
/// </summary>
public sealed class UnknownBandTokenTests
{
    private static List<LayoutDiagnostic> Reports(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return [.. doc.Diagnostics.Where(d => d.Code == LayoutDiagnosticCode.UnknownBandToken)];
    }

    private static Document Pages(int count, RunningBand? header = null, RunningBand? footer = null)
    {
        var doc = NewDoc();
        doc.Header = header;
        doc.Footer = footer;
        for (var i = 0; i < count; i++) doc.Add(Tall("p" + i));
        return doc;
    }

    private static List<LayoutDiagnostic> ReportsOf(string template, bool chapter = false, bool rangePages = false)
    {
        using var doc = Pages(1, footer: new RunningBand(template, TextStyle.Default)
        {
            ChapterToken = chapter,
            RangePagesToken = rangePages,
        });
        return Reports(doc);
    }

    // ── The issue's acceptance list ──────────────────────────────────────────

    [Fact]
    public void AFooterWithATypo_givesOneReportNamingTheToken_howeverManyPagesDrawIt()
    {
        using var doc = Pages(7, footer: Band("Pagina {page} van {total}"));

        var item = Assert.Single(Reports(doc));

        Assert.Equal(LayoutElementKind.Footer, item.ElementKind);
        Assert.Equal(LayoutDiagnosticSeverity.Error, item.Severity);
        Assert.Null(item.PageNumber);
        Assert.Equal(1, item.Count);
        Assert.Contains("{total}", item.Message, StringComparison.Ordinal);
        Assert.Contains("footer", item.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFooterWithKnownTokensOnly_givesNoReport()
    {
        using var doc = Pages(3, footer: Band("Pagina {page} van {pages}"));

        Assert.Empty(Reports(doc));
    }

    [Fact]
    public void TwoUnknownTokensInOneTemplate_giveTwoReports_inTheOrderTheyAreWritten()
    {
        using var doc = Pages(2, footer: Band("{total} {page} {sum}"));

        var items = Reports(doc);

        Assert.Equal(2, items.Count);
        Assert.Contains("{total}", items[0].Message, StringComparison.Ordinal);
        Assert.Contains("{sum}", items[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ATokenRepeatedInATemplate_isOneReportWhoseCountIsTheOccurrences()
    {
        using var doc = Pages(4, footer: Band("{x} {x} {page} {x}"));

        var item = Assert.Single(Reports(doc));

        Assert.Equal(3, item.Count);
    }

    // ── The grammar ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("{total}", "{total}")]
    [InlineData("{Page}", "{Page}")]
    [InlineData("{PAGES}", "{PAGES}")]
    [InlineData("{ page }", "{ page }")]
    [InlineData("{page }", "{page }")]
    [InlineData("{  total}", "{  total}")]
    [InlineData("{a_1}", "{a_1}")]
    [InlineData("{9}", "{9}")]
    [InlineData("{_}", "{_}")]
    [InlineData("x{total}y", "{total}")]
    [InlineData("{{total}", "{total}")]
    [InlineData("{total}}", "{total}")]
    [InlineData("{page}{total}", "{total}")]
    [InlineData("{pagee}", "{pagee}")]
    [InlineData("{rangepages}", "{rangepages}")]
    [InlineData("{chapter}", "{chapter}")]
    public void ATokenThatIsNotExactlyAPlaceholder_isReported_asWritten(string template, string token)
    {
        var item = Assert.Single(ReportsOf(template));

        Assert.Contains(token, item.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("}")]
    [InlineData("{}")]
    [InlineData("{ }")]
    [InlineData("{\"a\": 1}")]
    [InlineData("{a b}")]
    [InlineData("{a-b}")]
    [InlineData("{é}")]
    [InlineData("{total")]
    [InlineData("total}")]
    [InlineData("{ {")]
    [InlineData("{\ttotal}")]
    [InlineData("{page}")]
    [InlineData("{pages}")]
    [InlineData("a {page} of {pages}")]
    [InlineData("")]
    public void TextThatIsNotAToken_orIsAKnownPlaceholder_isNeverReported(string template)
    {
        Assert.Empty(ReportsOf(template));
    }

    [Fact]
    public void AToken_isReportedInTheBandItBelongsTo_notInAnother()
    {
        // {chapter} and {rangepages} are placeholders only of a band that asks for them.
        Assert.Empty(ReportsOf("{chapter}", chapter: true));
        Assert.Empty(ReportsOf("{rangepages}", rangePages: true));
        Assert.Single(ReportsOf("{chapter}", rangePages: true));
        Assert.Single(ReportsOf("{rangepages}", chapter: true));
        Assert.Contains("ChapterToken", Assert.Single(ReportsOf("{chapter}")).Message, StringComparison.Ordinal);
        Assert.Contains("RangePagesToken", Assert.Single(ReportsOf("{rangepages}")).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InAZonedBand_eachOptionalPlaceholderIsKnownOnlyUnderItsOwnFlag()
    {
        static List<LayoutDiagnostic> Of(bool chapter, bool rangePages)
        {
            using var doc = Pages(
                1,
                new RunningBand(Zone("{chapter}"), Zone("{rangepages}"), Zone(""))
                {
                    ChapterToken = chapter,
                    RangePagesToken = rangePages,
                });
            return Reports(doc);
        }

        Assert.Equal(2, Of(false, false).Count);
        var chapterOnly = Assert.Single(Of(true, false));
        Assert.Contains("{rangepages}", chapterOnly.Message, StringComparison.Ordinal);
        var rangeOnly = Assert.Single(Of(false, true));
        Assert.Contains("{chapter}", rangeOnly.Message, StringComparison.Ordinal);
        Assert.Empty(Of(true, true));
    }

    [Fact]
    public void ALongToken_isQuotedInPart_andStillOneReport()
    {
        var item = Assert.Single(ReportsOf("{" + new string('a', 5000) + "}"));

        Assert.True(item.Message.Length < 400, item.Message.Length.ToString());
        Assert.Contains("{" + new string('a', 63), item.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MoreDistinctTokensThanTheChannelHolds_areBoundedAndTheChannelSaysSo()
    {
        var template = string.Concat(Enumerable.Range(0, 1200).Select(i => "{t" + i + "}"));
        using var doc = Pages(1, footer: Band(template));
        using var ms = new MemoryStream();

        doc.Save(ms);

        Assert.Equal(1000, doc.Diagnostics.Count(d => d.Code == LayoutDiagnosticCode.UnknownBandToken));
        Assert.Contains(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.DiagnosticsDropped);
    }

    // ── Every band position ──────────────────────────────────────────────────

    [Fact]
    public void ADocumentsHeaderAndFooter_areReportedUnderTheirOwnKind()
    {
        using var doc = Pages(2, Band("{h}"), Band("{f}"));

        var items = Reports(doc);

        Assert.Equal(2, items.Count);
        Assert.Equal(LayoutElementKind.Header, items[0].ElementKind);
        Assert.Contains("{h}", items[0].Message, StringComparison.Ordinal);
        Assert.Contains("header", items[0].Message, StringComparison.Ordinal);
        Assert.Equal(LayoutElementKind.Footer, items[1].ElementKind);
        Assert.Contains("{f}", items[1].Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, "left zone")]
    [InlineData(1, "center zone")]
    [InlineData(2, "right zone")]
    public void EachZoneOfAZonedBand_isReported_namingTheZone(int zone, string name)
    {
        var zones = new[] { Zone("a"), Zone("b"), Zone("c") };
        zones[zone] = Zone("x {oops} y");
        using var doc = Pages(2, new RunningBand(zones[0], zones[1], zones[2]));

        var item = Assert.Single(Reports(doc));

        Assert.Contains("{oops}", item.Message, StringComparison.Ordinal);
        Assert.Contains(name, item.Message, StringComparison.Ordinal);
        Assert.Equal(LayoutElementKind.Header, item.ElementKind);
    }

    [Fact]
    public void ATokenInTwoZonesOfOneBand_isOneReport_andTwoRunsOfOneZoneAreScannedApart()
    {
        using var doc = Pages(
            1,
            new RunningBand(Zone("{x}"), new BandZone([new TextRun("{", Plain()), new TextRun("x}", Plain())]), Zone("{x}")));

        var item = Assert.Single(Reports(doc));

        // A token never spans two runs, so the split `{x}` is not one.
        Assert.Equal(2, item.Count);

        static TextStyle Plain() => TextStyle.Default;
    }

    [Fact]
    public void ARangeBand_isReportedByTheRangeThatHoldsIt()
    {
        var doc = NewDoc();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = Band("{r1}") };
        doc.Add(Tall("a"));
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Footer = Band("{r2}") } });
        doc.Add(Tall("b"));
        using var _ = doc;

        var items = Reports(doc);

        Assert.Equal(2, items.Count);
        Assert.Contains("{r1}", items[0].Message, StringComparison.Ordinal);
        Assert.Contains("header", items[0].Message, StringComparison.Ordinal);
        Assert.Contains("Document.PageLabel", items[0].Message, StringComparison.Ordinal);
        Assert.Equal(LayoutElementKind.Header, items[0].ElementKind);
        Assert.Contains("{r2}", items[1].Message, StringComparison.Ordinal);
        Assert.Contains("footer", items[1].Message, StringComparison.Ordinal);
        Assert.Contains("PageBreak 1", items[1].Message, StringComparison.Ordinal);
        Assert.Equal(LayoutElementKind.Footer, items[1].ElementKind);
    }

    [Fact]
    public void ABandTheDocumentAndARangeShareAsTheSameKind_isReportedOnce_asTheDocuments()
    {
        var band = Band("{shared}");
        var doc = NewDoc();
        doc.Header = band;
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = band };
        doc.Add(Tall("a"));
        using var _ = doc;

        var item = Assert.Single(Reports(doc));

        Assert.Contains("document's header", item.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OneBandUsedAsAHeaderAndAFooter_isReportedForEachKind()
    {
        var band = Band("{shared}");
        using var doc = Pages(1, band, band);

        var items = Reports(doc);

        Assert.Equal(2, items.Count);
    }

    [Fact]
    public void TheEveryPositionDocument_reportsEachBandAndTokenOnce()
    {
        using var doc = EveryPosition(strict: false);

        var messages = Reports(doc).Select(d => d.Message).ToList();

        // Document header: {total} (centre), { page } (right). Footer: {total}. Document.PageLabel
        // range: {Page} (header), {chapter} (footer, no ChapterToken). The labelled break: {count}
        // (header), {x}, {rangepages} (footer, no RangePagesToken). {page}, {pages} are known.
        string[] expected = ["{total}", "{ page }", "{total}", "{Page}", "{chapter}", "{count}", "{x}", "{rangepages}"];
        Assert.Equal(expected.Length, messages.Count);
        for (var i = 0; i < expected.Length; i++)
            Assert.Contains(expected[i], messages[i], StringComparison.Ordinal);
    }

    [Fact]
    public void TheBandIsStillDrawnAsWritten_withTheReport()
    {
        using var doc = Pages(2, footer: Band("Pagina {page} van {total}"));
        using var ms = new MemoryStream();

        doc.Save(ms);

        using var reader = PdfReader.Open(ms.ToArray());
        Assert.Contains("Pagina 1 van {total}", reader.GetPage(0).ExtractText().Text, StringComparison.Ordinal);
    }

    // ── Strict mode ──────────────────────────────────────────────────────────

    private sealed class CountingRenderer : IRenderer
    {
        internal int Layouts;

        public LayoutResult Layout(LayoutContext context)
        {
            Layouts++;
            return LayoutResult.Full(context.Area.WithHeight(10));
        }

        public void Draw(DrawContext ctx)
        {
        }
    }

    [Fact]
    public void Strict_refusesTheSave_namingTheBandAndTheToken_beforeAnyLayout()
    {
        var counter = new CountingRenderer();
        using var doc = NewDoc();
        doc.StrictDiagnostics = true;
        doc.Footer = Band("Pagina {page} van {total}");
        doc.Add(counter);

        var ex = Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));

        Assert.StartsWith("StrictDiagnostics refused the save: UnknownBandToken in Footer: ", ex.Message, StringComparison.Ordinal);
        Assert.Contains("{total}", ex.Message, StringComparison.Ordinal);
        Assert.Contains("footer", ex.Message, StringComparison.Ordinal);
        Assert.Equal(0, counter.Layouts);
        Assert.Single(doc.Diagnostics);
    }

    [Fact]
    public void Strict_aRefusalBeforeTheLayoutSaysNothingOfASpentDocument_andItStaysSaveable()
    {
        using var doc = Pages(1, Band("{a}"));
        doc.StrictDiagnostics = true;

        var ex = Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));

        Assert.Equal(
            "StrictDiagnostics refused the save: UnknownBandToken in Header: " + Assert.Single(doc.Diagnostics).Message,
            ex.Message);
        doc.StrictDiagnostics = false;
        doc.Save(new MemoryStream());
    }

    [Fact]
    public void Strict_countsFurtherItems_asEveryOtherStrictRefusalDoes()
    {
        using var doc = Pages(1, Band("{a} {b}"));
        doc.StrictDiagnostics = true;

        var ex = Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));

        Assert.EndsWith(" 1 further error item(s).", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Strict_refusesTheAsynchronousSave_thesameWay()
    {
        using var doc = Pages(1, footer: Band("{total}"));
        doc.StrictDiagnostics = true;
        var ms = new MemoryStream();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => doc.SaveAsync(ms, TestContext.Current.CancellationToken));

        Assert.Contains("{total}", ex.Message, StringComparison.Ordinal);
        Assert.Equal(0, ms.Length);
    }

    [Fact]
    public void Strict_refusesAnUnknownTokenOfARangeBand_namingTheRange()
    {
        var doc = NewDoc();
        doc.StrictDiagnostics = true;
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Footer = Band("{r}") };
        doc.Add(Tall("a"));
        using var _ = doc;

        var ex = Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));

        Assert.Contains("Document.PageLabel", ex.Message, StringComparison.Ordinal);
        Assert.Contains("{r}", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Strict_afterTheTemplateIsFixed_theSameDocumentSaves()
    {
        using var doc = Pages(2, footer: Band("{total}"));
        doc.StrictDiagnostics = true;
        Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));

        doc.Footer = Band("{pages}");
        using var ms = new MemoryStream();
        doc.Save(ms);

        Assert.True(ms.Length > 0);
        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.UnknownBandToken);
    }

    [Fact]
    public void Strict_withKnownTokensOnly_savesTheSameBytesAsWithoutTheSwitch()
    {
        static byte[] Bytes(bool strict)
        {
            using var doc = Pages(2, Band("{page} of {pages}"), Band("{page}"));
            doc.StrictDiagnostics = strict;
            doc.Timestamp = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
            doc.DocumentId = new byte[16];
            var ms = new MemoryStream();
            doc.Save(ms);
            return ms.ToArray();
        }

        Assert.Equal(Bytes(false), Bytes(true));
    }

    [Fact]
    public void WithoutStrict_theDocumentSavesAndTheReportIsListed()
    {
        using var doc = EveryPosition(strict: false);
        using var ms = new MemoryStream();

        doc.Save(ms);

        Assert.True(ms.Length > 0);
        Assert.Equal(8, doc.Diagnostics.Count(d => d.Code == LayoutDiagnosticCode.UnknownBandToken));
    }

    [Fact]
    public void ResolveReportsNothing_andLeavesAnyOtherBraceTextAsGiven()
    {
        Assert.Equal("1 {total} of 5", Band("{page} {total} of {pages}").Resolve(1, 5));
    }
}
