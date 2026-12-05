// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Where the caption refusals sit (#295). The page is 300 by 300 with a 20 pt margin, so the content
/// box is 260 tall, and a one-line caption in 10 pt Courier with the default gap takes 12 + 6 = 18.
/// Most cases are a pair a fraction of a point either side of a boundary, so a sentence in the
/// documentation that names a rule is tested where the rule stops.
/// </summary>
public sealed class CaptionBoundaryTests
{
    private static readonly string ThreeLines = string.Join((char)10, "a", "b", "c");

    private static string Zwsp => ((char)0x200B).ToString();

    private static int PageCount(Document doc) => PageTexts(Save(doc)).Count;

    private static string Refusal(Document doc) => Assert.Throws<InvalidOperationException>(() => Save(doc)).Message;

    // ── FitToPage and the rounding of its own subtraction ────────────────────

    private static Document A4Image(double spacing)
    {
        var doc = new Document { PageSize = new PdfRectangle(0, 0, 595.28, 841.89), Margins = new EdgeInsets(72) };
        doc.Add(new LayoutImage(VellumPdf.Images.BmpImageLoader.Load(ImageFitToPageTests.Bmp(10, 30)))
        {
            FitToPage = true,
            Caption = new Caption("Figure 1", Courier10) { Spacing = spacing },
        });
        return doc;
    }

    /// <summary>
    /// On A4 with 72 pt margins, a gap of 8.19 pt (and 31 others, every 0.25 pt from there up to
    /// 15.94) made the fit and the test against the page disagree by a rounding step, and the image
    /// was refused as too tall by an amount that printed as no amount.
    /// </summary>
    public static TheoryData<int> RoundingHundredths()
    {
        var data = new TheoryData<int>();
        for (var k = 0; k < 32; k++) data.Add(819 + 25 * k);
        return data;
    }

    [Theory]
    [MemberData(nameof(RoundingHundredths))]
    public void AFittedImageIsNotRefusedByItsOwnRounding(int hundredths)
    {
        using var doc = A4Image(hundredths / 100.0);
        Assert.Single(PageContents(Save(doc)));
    }

    /// <summary>Every gap from 0.00 to 19.99 pt in steps of 0.01 saves; 32 of them were refused.</summary>
    [Fact]
    public void NoGapInTheSweepRefusesAFittedImage()
    {
        for (var hundredths = 0; hundredths < 2000; hundredths++)
        {
            using var doc = A4Image(hundredths / 100.0);
            using var ms = new MemoryStream();
            doc.Save(ms);
            Assert.True(ms.Length > 0, $"gap {hundredths / 100.0}");
        }
    }

    /// <summary>Page height, margin, gap and font size drawn at random: 26 of these 1,500 were refused.</summary>
    [Fact]
    public void NoRandomGeometryRefusesAFittedImage()
    {
        var random = new Random(295);
        for (var i = 0; i < 1500; i++)
        {
            Geometry(300 + random.NextDouble() * 700, random.NextDouble() * 60, random.NextDouble() * 40, 5 + random.NextDouble() * 15);
        }
    }

    [Theory]
    [InlineData(976.5284855275082, 12.676752252819368, 27.319457655455665, 15.130412140921882)]
    [InlineData(669.2061228534235, 52.78921683914457, 36.48793021053445, 6.93581232891223)]
    [InlineData(425.49675909126955, 35.122413614356155, 3.12582856189731, 9.369375121020422)]
    [InlineData(330.4931947637783, 2.6125840668625124, 27.18572897239855, 10.885829672164204)]
    [InlineData(329.07285510053526, 59.62301543896227, 25.640088108200622, 18.428960888846294)]
    public void AGeometryThatWasRefusedSaves(double page, double margin, double spacing, double size) =>
        Geometry(page, margin, spacing, size);

    private static void Geometry(double page, double margin, double spacing, double size)
    {
        using var doc = new Document { PageSize = new PdfRectangle(0, 0, 400, page), Margins = new EdgeInsets(margin) };
        var style = new TextStyle { Font = Standard14.Courier, FontSize = size };
        doc.Add(new LayoutImage(VellumPdf.Images.BmpImageLoader.Load(ImageFitToPageTests.Bmp(10, 30)))
        {
            FitToPage = true,
            Caption = new Caption("Figure 1", style) { Spacing = spacing },
        });
        using var ms = new MemoryStream();
        doc.Save(ms);
        Assert.True(ms.Length > 0, $"{page} {margin} {spacing} {size}");
    }

    // ── What an image and its caption need on an empty page ──────────────────

    private static Document Fixed(double height, double? margin = null, double spacing = 6)
    {
        var doc = Doc();
        var caption = new Caption("Figure 1", Courier10) { Spacing = spacing };
        var source = ImageFitToPageTests.Image(4, 4).Image;
        doc.Add(new LayoutImage(source)
        {
            Width = height,
            Margins = margin is { } m ? new EdgeInsets(m, 0) : EdgeInsets.Zero,
            Caption = caption,
            AltText = "A square",
        });
        return doc;
    }

    /// <summary>242 + 18 fills the 260 pt box; 242.5 does not.</summary>
    [Fact]
    public void AFixedImageIsRefusedWhenItsHeightAndTheCaptionExceedThePage()
    {
        using var fits = Fixed(242);
        Assert.Equal(1, PageCount(fits));
        using var over = Fixed(242.5);
        Assert.Contains("The caption and its gap take 18pt.", Refusal(over), StringComparison.Ordinal);
    }

    /// <summary>The vertical margins count with the image: 222 + 20 + 18 fills the box.</summary>
    [Fact]
    public void AFixedImageCountsItsMarginsWithItsCaption()
    {
        using var fits = Fixed(222, margin: 10);
        Assert.Equal(1, PageCount(fits));
        using var over = Fixed(222.5, margin: 10);
        Assert.Contains("inside its margins less the caption and its gap", Refusal(over), StringComparison.Ordinal);
    }

    /// <summary>
    /// A fitted image takes what the caption and its gap leave, so a gap that takes the whole 260 pt
    /// content height refuses it, and a gap of 247.9999, which leaves 0.0001 pt, does not.
    /// </summary>
    [Fact]
    public void AFittedImageIsRefusedWhenTheCaptionTakesTheWholeContentHeight()
    {
        using var fits = Doc();
        fits.Add(Image(10, 10, new Caption("Figure 1", Courier10) { Spacing = 247.9999 }, fit: true));
        Assert.Equal(1, PageCount(fits));

        using var refused = Doc();
        refused.Add(Image(10, 10, new Caption("Figure 1", Courier10) { Spacing = 248 }, fit: true));
        var message = Refusal(refused);
        Assert.Contains(
            "The image's caption and its gap take 260pt, which leaves no height for the image in the 260pt content height.",
            message, StringComparison.Ordinal);
        Assert.DoesNotContain("FitToPage", message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The sentence names the height that is left, labelled as such, then what the caption takes,
    /// with the figures rounded as the sentence before them rounds them.
    /// </summary>
    [Fact]
    public void TheImageRefusalNamesTheHeightLeftAndWhatTheCaptionTakes()
    {
        using var doc = Fixed(243);
        Assert.Contains(
            "The height derived from the width and the image's proportions, 243pt, exceeds the 242pt " +
            "content height less the caption and its gap; set FitToPage to scale it down. " +
            "The caption and its gap take 18pt.",
            Refusal(doc), StringComparison.Ordinal);
    }

    /// <summary>A gap of double.MaxValue prints as a short figure, not as 309 digits.</summary>
    [Fact]
    public void AHugeGapIsNamedInAShortMessage()
    {
        var huge = new Caption("x", Courier10) { Spacing = double.MaxValue };

        using var image = Doc();
        image.Add(Image(10, 10, huge, width: 40));
        var imageMessage = Refusal(image);
        Assert.Contains("1.7976931348623157E+308pt", imageMessage, StringComparison.Ordinal);
        Assert.True(imageMessage.Length < 500, imageMessage.Length.ToString(CultureInfo.InvariantCulture));

        // A caption placed before the rows names no figure; one placed after does, in the form
        // that round-trips.
        using var before = Doc();
        before.Add(Table(1, huge));
        var beforeMessage = Refusal(before);
        Assert.Contains("The table's caption and its first row do not fit", beforeMessage, StringComparison.Ordinal);
        Assert.True(beforeMessage.Length < 600, beforeMessage.Length.ToString(CultureInfo.InvariantCulture));

        using var after = Doc();
        after.Add(Table(1, huge, CaptionPlacement.After));
        var afterMessage = Refusal(after);
        Assert.Contains("The table's caption and its gap take 1.7976931348623157E+308pt", afterMessage, StringComparison.Ordinal);
        Assert.True(afterMessage.Length < 600, afterMessage.Length.ToString(CultureInfo.InvariantCulture));
    }

    // ── What a table and its caption need on an empty page ───────────────────

    private static TableElement Padded(
        string text, double padding, CaptionPlacement placement, bool header = false, int plainRowsBefore = 0)
    {
        var table = new TableElement { DefaultCellStyle = Courier10, Caption = Cap(), CaptionPlacement = placement };
        table.SetColumnWidths(200);
        if (header) table.AddRow(true).AddCell("HDR");
        for (var i = 0; i < plainRowsBefore; i++) table.AddRow().AddCell("r" + i.ToString(CultureInfo.InvariantCulture));
        table.AddRow().AddCell(new Cell(text) { Padding = new EdgeInsets(padding, 6, padding, 6) });
        return table;
    }

    private static Document Of(TableElement table)
    {
        var doc = Doc();
        doc.Add(table);
        return doc;
    }

    public static TheoryData<CaptionPlacement> Placements() =>
        new() { CaptionPlacement.Before, CaptionPlacement.After };

    /// <summary>
    /// A row that fits an empty page whole counts whole. Three lines at padding 103 are 242 pt and
    /// fit with the 18 pt caption; at 103.5 they do not. At 112 the row is 260 pt, which fits an
    /// empty page and not with the caption, and it is refused and not cut.
    /// </summary>
    [Theory]
    [MemberData(nameof(Placements))]
    public void ARowThatFitsAnEmptyPageWholeMustFitWholeWithTheCaption(CaptionPlacement placement)
    {
        using var fits = Of(Padded(ThreeLines, 103, placement));
        Assert.Equal(1, PageCount(fits));

        using var over = Of(Padded(ThreeLines, 103.5, placement));
        Assert.Contains("The table's caption and its gap take 18.0pt", Refusal(over), StringComparison.Ordinal);

        using var exactPage = Of(Padded(ThreeLines, 112, placement));
        Assert.Contains("The table's caption and its gap take 18.0pt", Refusal(exactPage), StringComparison.Ordinal);
    }

    /// <summary>
    /// A row that does not fit an empty page whole is cut between its lines, and counts as its
    /// padding and first line: 261 pt whole is cut and saves, and a first line and padding of 242
    /// pt fits with the caption where 243 does not.
    /// </summary>
    [Theory]
    [MemberData(nameof(Placements))]
    public void ARowTallerThanAnEmptyPageCountsAsItsPaddingAndFirstLine(CaptionPlacement placement)
    {
        var pages = placement == CaptionPlacement.Before ? 2 : 3;
        using var cut = Of(Padded(ThreeLines, 112.5, placement));
        Assert.Equal(pages, PageCount(cut));

        using var fits = Of(Padded(ThreeLines, 115, placement));
        Assert.Equal(pages, PageCount(fits));

        using var over = Of(Padded(ThreeLines, 115.5, placement));
        Assert.Contains("The table's caption and its gap take 18.0pt", Refusal(over), StringComparison.Ordinal);
    }

    /// <summary>A one-line row is 242 pt at padding 115 and fits with the caption; 243 does not.</summary>
    [Theory]
    [MemberData(nameof(Placements))]
    public void AOneLineRowFillsThePageWithItsCaptionAtTheBoundary(CaptionPlacement placement)
    {
        using var fits = Of(Padded("one", 115, placement));
        Assert.Equal(1, PageCount(fits));

        using var over = Of(Padded("one", 115.5, placement));
        Assert.Contains("caption", Refusal(over), StringComparison.Ordinal);
    }

    /// <summary>
    /// The repeated header counts: 20 pt of header and a row of 222 fit with the caption, 223 do
    /// not, for a whole row and for a cut one.
    /// </summary>
    [Theory]
    [MemberData(nameof(Placements))]
    public void TheRepeatedHeaderCountsWithTheCaption(CaptionPlacement placement)
    {
        using var whole = Of(Padded("one", 105, placement, header: true));
        Assert.Equal(1, PageCount(whole));
        using var wholeOver = Of(Padded("one", 105.5, placement, header: true));
        Assert.Contains("caption", Refusal(wholeOver), StringComparison.Ordinal);

        using var cut = Of(Padded(ThreeLines, 105, placement, header: true));
        Assert.Equal(placement == CaptionPlacement.Before ? 2 : 3, PageCount(cut));
        using var cutOver = Of(Padded(ThreeLines, 105.5, placement, header: true));
        Assert.Contains("caption", Refusal(cutOver), StringComparison.Ordinal);
    }

    /// <summary>
    /// A caption placed after the rows needs the last row with it, whatever the rows before: five
    /// rows of 20 pt, then a last row of 242 pt, fit as two pages, and 243 is refused.
    /// </summary>
    [Fact]
    public void AnAfterCaptionNeedsTheLastRowAndNotTheFirst()
    {
        using var fits = Of(Padded(ThreeLines, 103, CaptionPlacement.After, plainRowsBefore: 5));
        Assert.Equal(2, PageCount(fits));

        using var over = Of(Padded(ThreeLines, 103.5, CaptionPlacement.After, plainRowsBefore: 5));
        Assert.Contains("The table's caption and its gap take 18.0pt", Refusal(over), StringComparison.Ordinal);

        // The same last row with the caption before the rows needs only the first row beside it.
        using var before = Of(Padded(ThreeLines, 103.5, CaptionPlacement.Before, plainRowsBefore: 5));
        Assert.Equal(2, PageCount(before));
    }

    /// <summary>
    /// A caption of 21 lines (252 pt) is placed and the element does not fit beside it; 22 lines
    /// (264 pt) are taller than the 260 pt content height, which has its own message.
    /// </summary>
    [Fact]
    public void ACaptionOfTwentyTwoLinesIsTallerThanTheContentHeight()
    {
        using var fits = Doc();
        fits.Add(Table(1, new Caption(Lines(21), Courier10)));
        Assert.Contains("The table's caption and its gap take 258.0pt", Refusal(fits), StringComparison.Ordinal);

        using var tall = Doc();
        tall.Add(Table(1, new Caption(Lines(22), Courier10)));
        Assert.Contains("The table's caption does not fit the content height of an empty page.", Refusal(tall), StringComparison.Ordinal);

        using var list = Doc();
        list.Add(List(1, new Caption(Lines(21), Courier10)));
        Assert.Contains("The list's caption and its first item do not fit", Refusal(list), StringComparison.Ordinal);
        using var listTall = Doc();
        listTall.Add(List(1, new Caption(Lines(22), Courier10)));
        Assert.Contains("The list's caption does not fit the content height of an empty page.", Refusal(listTall), StringComparison.Ordinal);

        using var image = Doc();
        image.Add(Image(10, 10, new Caption(Lines(21), Courier10), width: 4));
        Assert.Contains("The caption and its gap take 258pt", Refusal(image), StringComparison.Ordinal);
        using var imageTall = Doc();
        imageTall.Add(Image(10, 10, new Caption(Lines(22), Courier10), width: 4));
        Assert.Contains("The image's caption does not fit the content height of an empty page.", Refusal(imageTall), StringComparison.Ordinal);
    }

    // ── What a list and its caption need on an empty page ────────────────────

    private static Document ListOf(double spacing, int firstItemLines)
    {
        var list = new ListElement(ListStyle.Unordered)
        {
            DefaultStyle = Courier10,
            Caption = new Caption("List 1", Courier10) { Spacing = spacing },
        };
        list.Add(Lines(firstItemLines));
        var doc = Doc();
        doc.Add(list);
        return doc;
    }

    /// <summary>
    /// The caption (12), its gap and the first line of the first item (12) fill the 260 pt box at a
    /// gap of 236, and a gap of 236.5 does not, whether the first item is one line or forty. A first
    /// item that does not fit what is left is split, not refused.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(40)]
    public void AListNeedsItsCaptionAndTheFirstLineOfItsFirstItem(int firstItemLines)
    {
        using var fits = ListOf(236, firstItemLines);
        Assert.Equal(firstItemLines == 1 ? 1 : 3, PageCount(fits));

        using var over = ListOf(236.5, firstItemLines);
        Assert.Contains("The list's caption and its first item do not fit", Refusal(over), StringComparison.Ordinal);
    }

    // ── The values the members take ──────────────────────────────────────────

    [Fact]
    public void AnUndefinedAlignmentIsRefusedWhereItIsSet()
    {
        var bad = Assert.Throws<ArgumentOutOfRangeException>(() => new Caption("a") { Alignment = (HorizontalAlignment)99 });
        Assert.Equal("Alignment", bad.ParamName);
        Assert.Equal((HorizontalAlignment)99, bad.ActualValue);

        foreach (var value in Enum.GetValues<HorizontalAlignment>())
            Assert.Equal(value, new Caption("a") { Alignment = value }.Alignment);
    }

    [Fact]
    public void ARefusedGapNamesTheSpacingProperty()
    {
        foreach (var gap in new[] { -1, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            var ex = Assert.Throws<ArgumentOutOfRangeException>(() => new Caption("a") { Spacing = gap });
            Assert.Equal("Spacing", ex.ParamName);
            Assert.Contains("Spacing", ex.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The rule is char.IsWhiteSpace over every run: a caption of white space of any category it
    /// names is refused, and a character that shows nothing but is not white space (U+200B, which
    /// is a format character) is accepted and tagged.
    /// </summary>
    [Fact]
    public void ACaptionIsBlankByCharIsWhiteSpaceAndByNothingElse()
    {
        foreach (var code in new[] { 0x20, 0x09, 0x0A, 0x85, 0xA0, 0x2003, 0x2028, 0x3000 })
        {
            var text = ((char)code).ToString();
            Assert.True(char.IsWhiteSpace((char)code));
            Assert.Equal("Caption", Assert.Throws<ArgumentException>(() => new TableElement { Caption = new Caption(text) }).ParamName);
            Assert.Equal("Caption", Assert.Throws<ArgumentException>(() => new ListElement { Caption = new Caption(text) }).ParamName);
            var image = ImageFitToPageTests.Image(4, 4).Image;
            Assert.Equal("Caption", Assert.Throws<ArgumentException>(() => new LayoutImage(image) { Caption = new Caption(text) }).ParamName);
        }

        Assert.False(char.IsWhiteSpace((char)0x200B));
        var zero = new Caption(Zwsp, Courier10);
        using var doc = Doc();
        doc.Add(Table(1, zero));
        doc.Add(List(1, zero));
        doc.Add(Image(4, 4, zero, width: 40));
        Assert.Equal(
            "Document(Table(Caption(P),TR(TD(P))),L(Caption(P),LI(Lbl(P),LBody(P))),Figure,Caption(P))",
            Tree(Save(doc)));
    }

    // ── Reading a list caption and an image caption before the layout ────────

    private static readonly TextStyle LinkTo = new() { Font = Standard14.Courier, FontSize = 10, LinkAnchor = "target" };

    private static Caption LinkCaption() => new([new TextRun("see ", Courier10), new TextRun("it", LinkTo)]);

    /// <summary>
    /// A link in a list caption and in an image caption is refused before any layout under PDF/UA-1,
    /// naming the element and its caption, and the retry without the claim saves with the link.
    /// </summary>
    [Fact]
    public void ALinkInAListCaptionAndInAnImageCaptionIsRefusedBeforeTheLayout()
    {
        using var list = Doc();
        list.Conformance = PdfConformance.PdfUA1;
        list.Add(List(1, LinkCaption()));
        list.Add(new Paragraph("here", Courier10) { Anchor = "target" });
        var listMessage = Refusal(list);
        Assert.Contains("List 0 (caption)", listMessage, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", listMessage, StringComparison.Ordinal);
        list.Conformance = PdfConformance.None;
        var listPdf = Save(list);
        Assert.Equal("Document(L(Caption(P),LI(Lbl(P),LBody(P))),P)", Tree(listPdf));
        Assert.Contains("/Subtype /Link", System.Text.Encoding.Latin1.GetString(listPdf), StringComparison.Ordinal);

        using var image = Doc();
        image.Conformance = PdfConformance.PdfUA1;
        image.Add(Image(10, 10, LinkCaption(), width: 40));
        image.Add(new Paragraph("here", Courier10) { Anchor = "target" });
        var imageMessage = Refusal(image);
        Assert.Contains("Image 0 (caption)", imageMessage, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", imageMessage, StringComparison.Ordinal);
        image.Conformance = PdfConformance.None;
        var imagePdf = Save(image);
        Assert.Equal("Document(Figure,Caption(P),P)", Tree(imagePdf));
        Assert.Contains("/Subtype /Link", System.Text.Encoding.Latin1.GetString(imagePdf), StringComparison.Ordinal);
    }

    /// <summary>A page reference in a list caption and in an image caption resolves to the page of its target.</summary>
    [Fact]
    public void APageReferenceInAListCaptionAndInAnImageCaptionResolves()
    {
        static Caption Reference() => new([new TextRun("on page ", Courier10), TextRun.PageReference("later", Courier10)]);

        foreach (var kind in new[] { "list", "image" })
        {
            using var doc = Doc();
            if (kind == "list") doc.Add(List(1, Reference()));
            else doc.Add(Image(10, 10, Reference(), width: 40));
            doc.Add(new PageBreak());
            doc.Add(new Paragraph("target", Courier10) { Anchor = "later" });
            var first = PageTexts(Save(doc))[0];
            var at = first.IndexOf("on page ");
            Assert.True(at >= 0, kind);
            Assert.Equal("2", first[at + 1]);
        }
    }

    /// <summary>
    /// A link to the anchor of a run in a list caption and in an image caption lands on that run.
    /// The list caption is at the top of the list, as a paragraph there would be; the image caption
    /// is 6 pt below a 40 pt image, under a 12 pt line: 20 + 12 + 40 + 6 = 78 pt from the top of the
    /// page, so the destination is at 300 - 78 = 222.
    /// </summary>
    [Fact]
    public void ALinkToTheAnchorOfARunInAListCaptionAndInAnImageCaptionLandsOnIt()
    {
        var go = new TextStyle { Font = Standard14.Courier, FontSize = 10, LinkAnchor = "cap" };
        static Caption Anchored() => new([new TextRun("Caption 1", Courier10) { Anchor = "cap" }]);

        using var list = Doc();
        list.Add(new Paragraph([new TextRun("go", go)]));
        list.Add(List(1, Anchored()));
        var listDest = Dests(Save(list))["cap"];

        using var reference = Doc();
        reference.Add(new Paragraph([new TextRun("go", go)]));
        reference.Add(new Paragraph([new TextRun("Caption 1", Courier10) { Anchor = "cap" }]));
        Assert.Equal(Dests(Save(reference))["cap"].Top, listDest.Top, 3);
        Assert.Equal(0, listDest.Page);

        using var image = Doc();
        image.Add(new Paragraph([new TextRun("go", go)]));
        image.Add(Image(10, 10, Anchored(), width: 40));
        var imageDest = Dests(Save(image))["cap"];
        Assert.Equal(0, imageDest.Page);
        Assert.Equal(222, imageDest.Top, 3);
    }

    /// <summary>
    /// The caption of a list is laid out inside the list's margins: right-aligned in a list with
    /// margins of 30 pt on the left and 50 on the right, its text ends at 300 - 20 - 50 = 230, so a
    /// 36 pt caption starts at 194, and not at the content box's right edge less 36, which is 244.
    /// </summary>
    [Fact]
    public void AListCaptionIsLaidOutInsideTheMarginsOfTheList()
    {
        var list = new ListElement(ListStyle.Unordered)
        {
            DefaultStyle = Courier10,
            Margins = new EdgeInsets(0, 50, 0, 30),
            Caption = new Caption("List 1", Courier10) { Alignment = HorizontalAlignment.Right },
        };
        list.Add("one");
        using var doc = Doc();
        doc.Add(list);
        Assert.Equal("194", TmPositions(Assert.Single(PageContents(Save(doc))))[0].Split(' ')[0]);
    }

    // ── A list entry whose marker and text differ in height ──────────────────

    private static readonly TextStyle Courier20 = new() { Font = Standard14.Courier, FontSize = 20 };

    /// <summary>The first entry is 24 pt tall in its marker or its text and 12 pt tall in the other.</summary>
    private static Document BigEntryList(
        bool textBig, double gap, ListStyle style = ListStyle.OrderedDecimal, bool caption = true, int linesBefore = 0)
    {
        var list = new ListElement(style)
        {
            DefaultStyle = Courier10,
            Caption = caption ? new Caption("List 1", Courier10) { Spacing = gap } : null,
        };
        list.Add(textBig
            ? new ListItem([new TextRun("FIRSTITEM", Courier20)]) { Style = Courier10 }
            : new ListItem([new TextRun("FIRSTITEM", Courier10)]) { Style = Courier20 });
        list.Add("second");
        var doc = Doc();
        if (linesBefore > 0) doc.Add(new Paragraph(Lines(linesBefore), Courier10));
        doc.Add(list);
        return doc;
    }

    private static bool Dropped(Document doc) =>
        doc.Diagnostics.Any(d => d.Code == LayoutDiagnosticCode.ListEntryPartDropped);

    /// <summary>
    /// The caption (12), its gap and the taller of the marker line and the text line (24) fill the
    /// 260 pt box at a gap of 224. At 224.5 the taller part no longer fits under the caption, and the
    /// save refuses the list and does not draw the entry without that part. A retry of the same
    /// list with a shorter gap saves with the marker and the text drawn.
    /// </summary>
    [Theory]
    [InlineData(true, ListStyle.OrderedDecimal)]
    [InlineData(false, ListStyle.OrderedDecimal)]
    [InlineData(true, ListStyle.Unordered)]
    [InlineData(false, ListStyle.Unordered)]
    public void AListEntryWhoseTallerPartDoesNotFitUnderTheCaptionIsRefusedAndNotDropped(bool textBig, ListStyle style)
    {
        using var fits = BigEntryList(textBig, 224, style);
        var pages = PageTexts(Save(fits));
        Assert.False(Dropped(fits));
        Assert.Contains("FIRSTITEM", pages[0]);
        if (style == ListStyle.OrderedDecimal) Assert.Contains("1.", pages[0]);

        foreach (var gap in new[] { 224.5, 230, 236 })
        {
            using var over = BigEntryList(textBig, gap, style);
            var message = Refusal(over);
            Assert.Contains("The list's caption and its first item do not fit", message, StringComparison.Ordinal);
            Assert.Contains("marker and the first line of its text", message, StringComparison.Ordinal);
            Assert.False(Dropped(over));
        }

        using var retry = BigEntryList(textBig, 200, style);
        Assert.Contains("FIRSTITEM", PageTexts(Save(retry))[0]);
    }

    /// <summary>
    /// Without a caption the same entry is not lost: after 20 lines (240 pt) it moves whole to the
    /// next page, as it did before captions, and nothing is reported.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSameEntryWithoutACaptionMovesWhole(bool textBig)
    {
        using var doc = BigEntryList(textBig, 0, caption: false, linesBefore: 20);
        var pages = PageTexts(Save(doc));
        Assert.False(Dropped(doc));
        Assert.Equal(2, pages.Count);
        Assert.DoesNotContain("FIRSTITEM", pages[0]);
        Assert.Contains("FIRSTITEM", pages[1]);
    }

    // ── The root statement, at its boundaries, with margins ──────────────────

    private static TableElement Tabled(
        string text, double padding, CaptionPlacement placement, EdgeInsets? margins = null, bool header40 = false)
    {
        var table = new TableElement
        {
            DefaultCellStyle = Courier10,
            Caption = Cap(),
            CaptionPlacement = placement,
            Margins = margins ?? EdgeInsets.Zero,
        };
        table.SetColumnWidths(200);
        if (header40) table.AddRow(true).AddCell(new Cell("HDR") { Padding = new EdgeInsets(14, 6, 14, 6) });
        table.AddRow().AddCell(new Cell(text) { Padding = new EdgeInsets(padding, 6, padding, 6) });
        return table;
    }

    /// <summary>
    /// The element's own vertical margins count: with 30 pt of margin above or below, a one-line row
    /// of 212 pt fits with the 18 pt caption (30 + 18 + 212 = 260) and 213 pt does not.
    /// </summary>
    [Theory]
    [MemberData(nameof(Placements))]
    public void ATableCountsItsOwnVerticalMargins(CaptionPlacement placement)
    {
        foreach (var margins in new[] { new EdgeInsets(30, 0, 0, 0), new EdgeInsets(0, 0, 30, 0) })
        {
            using var fits = Of(Tabled("one", 100, placement, margins));
            Assert.Equal(1, PageCount(fits));
            using var over = Of(Tabled("one", 100.5, placement, margins));
            Assert.Contains("caption", Refusal(over), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Whether a row is whole is judged in the empty page less the table's margins: with 30 pt above,
    /// a 3-line row of 235 pt fits 260 but not 230, so it is cut and the table saves, where a row of
    /// 230 fits whole and, with the caption, is refused.
    /// </summary>
    [Theory]
    [MemberData(nameof(Placements))]
    public void ARowIsWholeInThePageLessTheTableMargins(CaptionPlacement placement)
    {
        var margins = new EdgeInsets(30, 0, 0, 0);
        using var cut = Of(Tabled(ThreeLines, 99.5, placement, margins));
        Assert.True(PageCount(cut) >= 2);
        using var whole = Of(Tabled(ThreeLines, 97, placement, margins));
        Assert.Contains("caption", Refusal(whole), StringComparison.Ordinal);
    }

    /// <summary>With a 30 pt margin above or below, a gap of 206 fits the caption and one line, and 206.5 does not.</summary>
    [Fact]
    public void AListCountsItsOwnVerticalMargins()
    {
        foreach (var margins in new[] { new EdgeInsets(30, 0, 0, 0), new EdgeInsets(0, 0, 30, 0) })
        {
            foreach (var (gap, saves) in new[] { (206.0, true), (206.5, false) })
            {
                var list = new ListElement(ListStyle.Unordered)
                {
                    DefaultStyle = Courier10,
                    Margins = margins,
                    Caption = new Caption("List 1", Courier10) { Spacing = gap },
                };
                list.Add("one");
                using var doc = Doc();
                doc.Add(list);
                if (saves) Assert.Equal(1, PageCount(doc));
                else Assert.Contains("The list's caption and its first item do not fit", Refusal(doc), StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    /// A fitted image with 20 pt above and below it takes what the caption, the gap and the 40 pt of
    /// margins leave: a gap of 207.9 saves, 208 leaves nothing and is refused.
    /// </summary>
    [Fact]
    public void AFittedImageCountsItsOwnVerticalMargins()
    {
        foreach (var (gap, saves) in new[] { (207.9, true), (208.0, false) })
        {
            var source = ImageFitToPageTests.Image(4, 4).Image;
            using var doc = Doc();
            doc.Add(new LayoutImage(source)
            {
                FitToPage = true,
                Margins = new EdgeInsets(20, 0),
                Caption = new Caption("Figure 1", Courier10) { Spacing = gap },
                AltText = "A square",
            });
            if (saves) Assert.Equal(1, PageCount(doc));
            else Assert.Contains("leaves no height for the image", Refusal(doc), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A caption is taller than the page when its lines exceed the content height less the element's
    /// vertical margins: with 10 pt above and below, 20 lines (240) are placed and 21 (252) are not.
    /// </summary>
    [Fact]
    public void TheCaptionLinesAreMeasuredInThePageLessTheElementMargins()
    {
        var margins = new EdgeInsets(10, 0);
        var source = ImageFitToPageTests.Image(4, 4).Image;
        foreach (var (lines, tall) in new[] { (20, false), (21, true) })
        {
            var caption = new Caption(Lines(lines), Courier10);

            using var table = Doc();
            table.Add(new TableElement { DefaultCellStyle = Courier10, Margins = margins, Caption = caption }.With(1));
            using var list = Doc();
            list.Add(new ListElement { DefaultStyle = Courier10, Margins = margins, Caption = caption }.With(1));
            using var image = Doc();
            image.Add(new LayoutImage(source) { Width = 4, Margins = margins, Caption = caption, AltText = "A" });

            foreach (var doc in new[] { table, list, image })
            {
                var message = Refusal(doc);
                Assert.Equal(tall, message.Contains("does not fit the content height of an empty page.", StringComparison.Ordinal));
            }
        }
    }

    /// <summary>
    /// With a 40 pt repeated header, a row is whole when it fits an empty page under the header: 220
    /// pt fits (40 + 220 = 260), so the header, the row and the caption need 278 and the table is
    /// refused. At 220.5 the row does not fit under the header, it is cut, and counts as its padding
    /// and first line. A cut row whose padding and first line leave 40 + 12 + 190 + 18 = 260 saves.
    /// </summary>
    [Theory]
    [MemberData(nameof(Placements))]
    public void ARowIsWholeWhenItFitsAnEmptyPageUnderTheRepeatedHeader(CaptionPlacement placement)
    {
        using var whole = Of(Tabled(ThreeLines, 92, placement, header40: true));
        Assert.Contains("caption", Refusal(whole), StringComparison.Ordinal);

        using var cut = Of(Tabled(ThreeLines, 92.25, placement, header40: true));
        Assert.True(PageCount(cut) >= 2);

        using var cutFits = Of(Tabled(ThreeLines, 95, placement, header40: true));
        Assert.True(PageCount(cutFits) >= 2);
        using var cutOver = Of(Tabled(ThreeLines, 95.5, placement, header40: true));
        Assert.Contains("caption", Refusal(cutOver), StringComparison.Ordinal);
    }

    /// <summary>Without a header, the same row of 3 lines at padding 103 is whole (242), and 103.5 is not.</summary>
    [Theory]
    [MemberData(nameof(Placements))]
    public void WithoutAHeaderTheRowIsWholeWhenItFitsAnEmptyPage(CaptionPlacement placement)
    {
        using var fits = Of(Tabled(ThreeLines, 103, placement));
        Assert.Equal(1, PageCount(fits));
        using var over = Of(Tabled(ThreeLines, 103.5, placement));
        Assert.Contains("caption", Refusal(over), StringComparison.Ordinal);
    }

    // ── The values just inside and just outside what a member takes ──────────

    [Fact]
    public void AGapJustBelowZeroIsRefused()
    {
        foreach (var gap in new[] { -0.5, -0.001, -double.Epsilon })
            Assert.Equal("Spacing", Assert.Throws<ArgumentOutOfRangeException>(() => new Caption("a") { Spacing = gap }).ParamName);
        Assert.Equal(0.001, new Caption("a") { Spacing = 0.001 }.Spacing);
    }

    [Fact]
    public void TheFirstValueAfterTheLastAlignmentIsRefused()
    {
        var last = Enum.GetValues<HorizontalAlignment>().Max();
        foreach (var value in new[] { (int)last + 1, -1 })
            Assert.Equal("Alignment", Assert.Throws<ArgumentOutOfRangeException>(() => new Caption("a") { Alignment = (HorizontalAlignment)value }).ParamName);
        Assert.Equal(last, new Caption("a") { Alignment = last }.Alignment);
    }
}
