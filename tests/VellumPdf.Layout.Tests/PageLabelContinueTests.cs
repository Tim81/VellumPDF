// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Reader;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #1048: <see cref="PageLabelRange.ContinueNumbering"/>. A page is 300 x 300 pt with 20 pt margins,
/// and every element stands on a page of its own, after a break.
/// </summary>
public sealed class PageLabelContinueTests
{
    private const PdfPageLabelStyle Roman = PdfPageLabelStyle.LowerRoman;

    private static Document Doc() =>
        new() { PageSize = new PdfRectangle(0, 0, 300, 300), Margins = new EdgeInsets(20) };

    private static PageLabelRange Continues(PdfPageLabelStyle style, string? prefix = null) =>
        new(style, prefix) { ContinueNumbering = true };

    private static void NewPage(Document doc, string text, PageLabelRange? range = null, bool recto = false)
    {
        doc.Add(new PageBreak { PageLabel = range, Recto = recto });
        doc.Add(new Paragraph(text));
    }

    private static byte[] Save(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static string[] PageTexts(byte[] pdf)
    {
        using var reader = PdfReader.Open(pdf);
        return [.. Enumerable.Range(0, reader.PageCount).Select(i =>
            string.Join(' ', reader.GetPage(i).ExtractText().Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))];
    }

    // The footer is the last text a page is given.
    private static string[] Footers(byte[] pdf) => [.. PageTexts(pdf).Select(t => t.Split(' ')[^1])];

    private static string Nums(byte[] pdf)
    {
        var flat = Regex.Replace(Encoding.Latin1.GetString(pdf), @"\s+", " ");
        var m = Regex.Match(flat, @"/PageLabels << /Nums \[(.*?)\] >>");
        Assert.True(m.Success, "no /PageLabels tree in the catalog");
        return m.Groups[1].Value.Trim();
    }

    // The issue's front matter: title and colophon without bands, then the contents with a footer
    // that prints the label. No number is typed, so two more pages before the contents move it from
    // iii to v in the footer and in the file.
    [Theory]
    [InlineData(0, "iii", "2")]
    [InlineData(2, "v", "4")]
    public void TheContents_goOnFromTheFrontMatter(int extraPages, string label, string startIndex)
    {
        using var doc = Doc();
        var bare = new PageLabelRange(Roman) { NoHeader = true, NoFooter = true };
        doc.PageLabel = bare;
        doc.Add(new Paragraph("title"));
        NewPage(doc, "colophon");
        for (var i = 0; i < extraPages; i++) NewPage(doc, "more");
        doc.Add(new PageBreak
        {
            PageLabel = new PageLabelRange(Roman)
            {
                ContinueNumbering = true,
                NoHeader = true,
                Footer = new RunningBand("{page}"),
            },
        });
        doc.Add(new TableOfContents());
        NewPage(doc, "body", new PageLabelRange(PdfPageLabelStyle.Decimal));
        doc.Add(new Heading("Chapter"));

        var pdf = Save(doc);

        var texts = PageTexts(pdf);
        Assert.EndsWith(" " + label, texts[2 + extraPages], StringComparison.Ordinal);
        Assert.Equal("title", texts[0]);
        Assert.Contains($"{startIndex} << /S /r /St {int.Parse(startIndex) + 1} >>", Nums(pdf), StringComparison.Ordinal);
    }

    // The label of the contents' own page, as a reference, a contents line and an index line print it.
    [Theory]
    [InlineData(1, "iii")]
    [InlineData(3, "v")]
    public void AReference_theContents_andTheIndex_printTheContinuedLabel(int pagesBefore, string label)
    {
        using var doc = Doc();
        doc.PageLabel = new PageLabelRange(Roman);
        doc.Add(new TableOfContents());
        NewPage(doc, "see");
        doc.Add(new Paragraph([TextRun.PageReference("target", new TextStyle())]));
        var index = new IndexElement();
        index.Add(new IndexEntry("term", "target"));
        doc.Add(index);
        for (var i = 1; i < pagesBefore; i++) NewPage(doc, "more");
        doc.Add(new PageBreak { PageLabel = Continues(Roman) });
        doc.Add(new Heading("Chapter") { Anchor = "target" });

        var texts = PageTexts(Save(doc));

        Assert.EndsWith(" " + label, texts[0], StringComparison.Ordinal);
        Assert.Contains($"see {label} term, {label}", texts[1], StringComparison.Ordinal);
    }

    // Style, prefix and None, read from the footers and from /St.
    [Fact]
    public void AnotherStyleAndPrefix_goOnFromThePageBefore()
    {
        using var doc = Doc();
        doc.Footer = new RunningBand("{page}");
        doc.PageLabel = new PageLabelRange(Roman, firstNumber: 4);
        doc.Add(new Paragraph("a"));
        NewPage(doc, "b");
        NewPage(doc, "c", Continues(PdfPageLabelStyle.Decimal, "A-"));
        NewPage(doc, "d", Continues(PdfPageLabelStyle.None));
        NewPage(doc, "e");
        NewPage(doc, "f", Continues(PdfPageLabelStyle.UpperRoman));
        NewPage(doc, "g", Continues(PdfPageLabelStyle.Decimal));

        var pdf = Save(doc);

        // iv v, then 6 with the prefix, then two pages that show nothing but count as 7 and 8.
        Assert.Equal(["iv", "v", "A-6", "d", "e", "IX", "10"], Footers(pdf));
        Assert.Contains("5 << /S /R /St 9 >> 6 << /S /D /St 10 >>", Nums(pdf), StringComparison.Ordinal);
    }

    [Fact]
    public void TheBlankPageOfARectoBreak_takesANumber()
    {
        using var doc = Doc();
        doc.Footer = new RunningBand("{page}");
        doc.PageLabel = new PageLabelRange(Roman);
        doc.Add(new Paragraph("a"));
        NewPage(doc, "b", Continues(PdfPageLabelStyle.Decimal), recto: true);

        var pdf = Save(doc);

        Assert.Equal(3, PageTexts(pdf).Length);
        Assert.Equal("3", Footers(pdf)[2]);
        Assert.Contains("2 << /S /D /St 3 >>", Nums(pdf), StringComparison.Ordinal);
    }

    // Two ranges on the second page: the later one applies, and goes on from the first page, not from
    // the range it replaces.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TwoRangesOnOnePage_theLaterDecides(bool laterContinues)
    {
        using var doc = Doc();
        doc.Footer = new RunningBand("{page}");
        doc.PageLabel = new PageLabelRange(Roman, firstNumber: 4);
        doc.Add(new Paragraph("a"));
        var replaced = new PageLabelRange(PdfPageLabelStyle.Decimal, firstNumber: 40);
        doc.Add(new PageBreak { PageLabel = laterContinues ? replaced : Continues(PdfPageLabelStyle.Decimal) });
        doc.Add(new PageBreak { PageLabel = laterContinues ? Continues(PdfPageLabelStyle.Decimal) : replaced });
        doc.Add(new Paragraph("b"));

        var footers = Footers(Save(doc));

        Assert.Equal(["iv", laterContinues ? "5" : "40"], footers);
    }

    // With no range before it, the page before is numbered as a viewer numbers it without labels.
    [Fact]
    public void WithNoRangeBefore_itIsThePageNumber()
    {
        using var doc = Doc();
        doc.Footer = new RunningBand("{page}");
        doc.Add(new Paragraph("a"));
        NewPage(doc, "b");
        NewPage(doc, "c", Continues(Roman));

        Assert.Equal(["1", "2", "iii"], Footers(Save(doc)));
    }

    // A break before the first element puts its range on page 1. Nothing comes before that page, so
    // the number is 1, also where the range replaces Document.PageLabel.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARangeOnABreakThatLandsOnTheFirstPage_startsAtOne(bool documentRange)
    {
        using var doc = Doc();
        doc.Footer = new RunningBand("{page}");
        if (documentRange) doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal, firstNumber: 9);
        doc.Add(new PageBreak { PageLabel = Continues(Roman) });
        doc.Add(new Paragraph("a"));

        Assert.Equal(["i"], Footers(Save(doc)));
    }

    [Fact]
    public void RangePages_countsTheRangeAlone_andAnInstanceUsedTwiceContinuesTwice()
    {
        using var doc = Doc();
        doc.Footer = new RunningBand("{page}/{rangepages}") { RangePagesToken = true };
        var again = Continues(PdfPageLabelStyle.Decimal);
        doc.Add(new Paragraph("a"));
        NewPage(doc, "b", again);
        NewPage(doc, "c");
        NewPage(doc, "d", new PageLabelRange(Roman));
        NewPage(doc, "e", again);

        Assert.Equal(["1/1", "2/2", "3/2", "i/1", "2/1"], Footers(Save(doc)));
    }

    // ── Refusals ─────────────────────────────────────────────────────────────

    [Fact]
    public void AFirstNumberOtherThanOne_isRefusedByTheSetter()
    {
        var refused = Assert.Throws<ArgumentException>(
            () => new PageLabelRange(Roman, firstNumber: 3) { ContinueNumbering = true });

        Assert.Equal("ContinueNumbering", refused.ParamName);
        Assert.Equal(
            "ContinueNumbering cannot be set on a range whose firstNumber is 3: a range that continues takes its first number from the page before it. Leave firstNumber out, or leave ContinueNumbering false. (Parameter 'ContinueNumbering')",
            refused.Message);
        Assert.True(new PageLabelRange(Roman, firstNumber: 1) { ContinueNumbering = true }.ContinueNumbering);
        Assert.False(new PageLabelRange(Roman, firstNumber: 3) { ContinueNumbering = false }.ContinueNumbering);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnTheDocumentsRange_theSaveRefusesBeforeTheLayout(bool empty)
    {
        using var doc = Doc();
        doc.PageLabel = Continues(Roman);
        if (!empty) doc.Add(new Paragraph("a"));

        var refused = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Equal(
            "Document.PageLabel sets ContinueNumbering, but it starts at the first page, which has no page before it to continue from. Leave ContinueNumbering false on that range.",
            refused.Message);
        doc.PageLabel = new PageLabelRange(Roman);
        if (empty) doc.Add(new Paragraph("a"));
        Assert.Single(PageTexts(Save(doc)));
    }

    // 2147483647 itself is written.
    [Fact]
    public void TheLargestStartNumber_isAccepted()
    {
        using var doc = Doc();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal, firstNumber: int.MaxValue - 1);
        doc.Add(new Paragraph("a"));
        NewPage(doc, "b", Continues(PdfPageLabelStyle.Decimal));

        Assert.Contains("1 << /S /D /St 2147483647 >>", Nums(Save(doc)), StringComparison.Ordinal);
    }

    // 851917 in letters is 32767 characters, and one too long with a prefix of one.
    [Fact]
    public void ThePrefix_countsInTheLengthOfAContinuedLabel()
    {
        using var doc = Doc();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal, firstNumber: 851_916);
        doc.Add(new Paragraph("a"));
        NewPage(doc, "b", Continues(PdfPageLabelStyle.LowerLetters, "p"));

        var refused = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.StartsWith(
            "The page-label range that starts at page 2 continues the numbering, so it starts at number 851917, whose label would be longer than 32767 characters",
            refused.Message,
            StringComparison.Ordinal);
    }

    // The continued range starts at 851942, the last letter label that fits, and its second page is
    // one too long. The way out is another than for a range with a number of its own.
    [Fact]
    public void ALaterPageOfAContinuedRange_isRefusedWithTheSameWayOut()
    {
        using var doc = Doc();
        doc.Footer = new RunningBand("{page}");
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerLetters, firstNumber: 851_941);
        doc.Add(new Paragraph("a"));
        NewPage(doc, "b", Continues(PdfPageLabelStyle.LowerLetters));
        NewPage(doc, "c");

        var refused = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Equal(
            "The label of page 3 would be longer than 32767 characters: its range starts at 851942 and numbers up from there. Start an earlier range at a smaller number, or set firstNumber on this range instead of ContinueNumbering. The layout had started, so this document cannot be saved again: make the change in a new Document.",
            refused.Message);
    }

    // 2147483647 is the largest /St. The label of a letter style passes 32767 characters from 851943.
    [Theory]
    [InlineData(PdfPageLabelStyle.Decimal, int.MaxValue,
        "The page-label range that starts at page 2 continues the numbering, so it starts at number 2147483648, above 2147483647, the largest number this library writes in /St. Start an earlier range at a smaller number, or set firstNumber on this range instead of ContinueNumbering. The layout had started, so this document cannot be saved again: make the change in a new Document.")]
    [InlineData(PdfPageLabelStyle.LowerLetters, 851_942,
        "The page-label range that starts at page 2 continues the numbering, so it starts at number 851943, whose label would be longer than 32767 characters, the most this library writes or prints for a label. Start an earlier range at a smaller number, or set firstNumber on this range instead of ContinueNumbering. The layout had started, so this document cannot be saved again: make the change in a new Document.")]
    public void ANumberThatCannotBeWritten_isRefusedByTheSave(PdfPageLabelStyle style, int first, string message)
    {
        using var doc = Doc();
        doc.PageLabel = new PageLabelRange(style, firstNumber: first);
        doc.Add(new Paragraph("a"));
        NewPage(doc, "b", Continues(style));

        var refused = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Equal(message, refused.Message);
        Assert.StartsWith(
            "This document cannot be saved again",
            Assert.Throws<InvalidOperationException>(() => Save(doc)).Message,
            StringComparison.Ordinal);
    }
}
