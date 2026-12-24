// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Annotations;
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Forms;

namespace VellumPdf.Kernel.Tests;

/// <summary>Whole refusal messages: what is refused, why, and what to pass instead.</summary>
public sealed class RefusalMessageTests
{
    private static readonly PdfRectangle Box = new(10, 10, 110, 30);

    private const string Unfixable =
        " Nothing was written, and the document is unchanged. No member removes a kid from an element or an element from the document, so build a new document.";

    private const string Fixable =
        " Nothing was written, and the document is unchanged: fix it and save again; a Layout Document has to be built again.";

    private static string Argument(string message, string parameter) => $"{message} (Parameter '{parameter}')";

    // 39 characters and a surrogate pair: the cut steps back before the pair.
    private static readonly string Long = new string('t', 39) + "\U0001F600 and more";
    private static readonly string Cut = new string('t', 39) + "...";

    [Fact]
    public void AnOutlineEntryForAPageOfAnotherDocument()
    {
        using var other = new PdfDocument();
        var foreign = other.AddPage();
        using var doc = new PdfDocument();

        var ex = Assert.Throws<ArgumentException>(
            () => doc.AddOutlineEntry(new PdfOutlineEntry { Title = Long, DestPage = foreign }));

        Assert.Equal(
            Argument(
                $"The destination page of the outline entry '{Cut}' was not returned by this document's AddPage. " +
                "A destination names its page by an indirect reference to a page object (ISO 32000-2, 12.3.2.2), and this " +
                "document's file holds no object for that page. Create the entry with a DestPage that this document's " +
                "AddPage returned, and add that one.",
                "entry"),
            ex.Message);
    }

    [Fact]
    public void ANamedDestinationForAPageOfAnotherDocument()
    {
        using var other = new PdfDocument();
        var foreign = other.AddPage();
        using var doc = new PdfDocument();

        var ex = Assert.Throws<ArgumentException>(() => doc.AddNamedDestination("a", foreign, 0, 0));

        Assert.Equal(
            Argument(
                "The page was not returned by this document's AddPage. A destination names its page by an indirect " +
                "reference to a page object (ISO 32000-2, 12.3.2.2), and this document's file holds no object for that " +
                "page. Pass a page that this document's AddPage returned.",
                "page"),
            ex.Message);
    }

    [Fact]
    public void AStructureKidOnAPageBuiltWithTheConstructor()
    {
        var ex = Assert.Throws<ArgumentException>(
            () => new PdfStructElem("P").AddMarkedContent(new PdfPage(PageSize.A4), 0));

        Assert.Equal(
            Argument(
                "The page was built with the PdfPage constructor, so it belongs to no document. A structure element names " +
                "the page of its content by an indirect reference to a page object (ISO 32000-2, Table 357 and Table " +
                "358), and no file holds this page. Pass a page that PdfDocument.AddPage returned.",
                "page"),
            ex.Message);
    }

    [Fact]
    public void AnMcidOutOfRange()
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => new PdfStructElem("P").AddMarkedContent(page, -1));

        Assert.Equal(
            Argument(
                "An MCID must be between 0 and 1000000. An MCID is a zero-based index into its page's array in the parent " +
                "tree (ISO 32000-2, 14.7.5.4), so it is not negative, and this library limits that array to 1000001 " +
                "entries. Pass the MCID that BeginMarkedContent returned.",
                "mcid") + Environment.NewLine + "Actual value was -1.",
            ex.Message);
    }

    [Fact]
    public void AnMcidAddedTwice()
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        var element = new PdfStructElem("P").AddMarkedContent(page, 3);

        var ex = Assert.Throws<ArgumentException>(() => element.AddMarkedContent(page, 3));

        Assert.Equal(
            Argument(
                "This P structure element already holds MCID 3 on that page. An MCID identifies one marked-content " +
                "sequence of its content stream (ISO 32000-2, 14.7.5.2), so a second kid would put the same content in " +
                "the element twice. Add each sequence once.",
                "mcid"),
            ex.Message);
    }

    [Fact]
    public void ALinkReferenceOnAnElementThatIsNotALink()
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        var link = new PdfLinkAnnotation { Rect = Box, Uri = "https://example.com/" };

        var ex = Assert.Throws<InvalidOperationException>(() => new PdfStructElem("P").AddLinkReference(page, link));

        Assert.Equal(
            "AddLinkReference needs a Link structure element, and this one is P. ISO 32000-2, Table 368 associates a " +
            "link annotation with a Link element, and this library accepts no other type. Call it on a new " +
            "PdfStructElem(\"Link\").",
            ex.Message);
    }

    [Fact]
    public void ALinkAddedTwice()
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        var link = new PdfLinkAnnotation { Rect = Box, Uri = "https://example.com/" };
        var element = new PdfStructElem("Link").AddLinkReference(page, link);

        var ex = Assert.Throws<ArgumentException>(() => element.AddLinkReference(page, link));

        Assert.Equal(
            Argument(
                "This Link structure element already holds a reference to that link on that page. An annotation has one " +
                "entry in the parent tree (ISO 32000-2, 14.7.5.4), so one reference to it is enough. Add each link once.",
                "link"),
            ex.Message);
    }

    [Fact]
    public void AFieldReferenceOnAnElementThatIsNotAForm()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new PdfStructElem("P").AddFormFieldReference("t"));

        Assert.Equal(
            "AddFormFieldReference needs a Form structure element, and this one is P. ISO 32000-2, Table 368 associates " +
            "a widget annotation with a Form element, and this library accepts no other type. Call it on a new " +
            "PdfStructElem(\"Form\").",
            ex.Message);
    }

    [Fact]
    public void AFieldReferenceAddedTwice()
    {
        const string Tail =
            ". A widget annotation has one entry in the parent tree (ISO 32000-2, 14.7.5.4), so one reference to it is " +
            "enough. Add each widget once.";
        var field = new PdfStructElem("Form").AddFormFieldReference(Long);
        var button = new PdfStructElem("Form").AddFormFieldReference("g", Long);

        var ofField = Assert.Throws<ArgumentException>(() => field.AddFormFieldReference(Long));
        var ofButton = Assert.Throws<ArgumentException>(() => button.AddFormFieldReference("g", Long));

        Assert.Equal(
            Argument($"This Form structure element already holds a reference to the form field '{Cut}'{Tail}", "fieldName"),
            ofField.Message);
        Assert.Equal(
            Argument(
                "This Form structure element already holds a reference to the radio button with export value " +
                $"'{Cut}' of the form field 'g'{Tail}",
                "fieldName"),
            ofButton.Message);
    }

    [Fact]
    public void AListNumberingThatIsNotOneOfTheNine()
    {
        var ex = Assert.Throws<ArgumentException>(() => new PdfStructElem("L") { ListNumbering = Long });

        Assert.Equal(
            Argument(
                $"'{Cut}' is not a ListNumbering value of ISO 32000-1 Table 347 that this setter takes. Pass None, Disc, " +
                "Circle, Square, Decimal, UpperRoman, LowerRoman, UpperAlpha or LowerAlpha, spelled exactly so (ISO " +
                "32000-2, Table 382 lists them too), or null to write no attribute.",
                "value"),
            ex.Message);
    }

    // The save call, for a reference that names no widget. "t" is a text field, "g" a radio group and
    // "f" a text field on another document's page.
    [Theory]
    [InlineData("missing", null,
        "the form field 'missing', which names no field of this document. An object reference points at an object in " +
        "the file (ISO 32000-2, Table 358), and this document has no widget under that name. Call AddTextField or the " +
        "method for its kind." + Fixable)]
    [InlineData("g", null,
        "the form field 'g', which is a radio group, which has one widget per button. Pass the export value of the " +
        "button too. An object reference points at one object (ISO 32000-2, Table 358). In a new document, use " +
        "AddFormFieldReference(fieldName, exportValue) on one Form element for each button." + Unfixable)]
    [InlineData("g", "no",
        "the radio button with export value 'no' of the form field 'g', which has no radio button with that export " +
        "value. An object reference points at an object in the file (ISO 32000-2, Table 358), and the group writes no " +
        "widget for that value. In a new document, pass the ExportValue of one of the group's RadioOption entries." +
        Unfixable)]
    [InlineData("t", "a",
        "the radio button with export value 'a' of the form field 't', which is not a radio group, so it has no export " +
        "value to choose a button by. Only a radio group has a widget for each export value. In a new document, use " +
        "AddFormFieldReference(fieldName) without one." + Unfixable)]
    [InlineData("f", null,
        "the form field 'f', which is on a page that is not one of this document's pages. The object reference names " +
        "the widget's page by an indirect reference (ISO 32000-2, Table 358), and that page is not in this file. A " +
        "field cannot be moved: in a new document, add it to a page that its AddPage returned." + Unfixable)]
    public void AFieldReferenceThatNamesNoWidget(string field, string? export, string expected)
    {
        using var other = new PdfDocument();
        var foreign = other.AddPage();
        using var doc = new PdfDocument { Tagged = true };
        var page = doc.AddPage();
        doc.AddTextField(page, "t", Box);
        doc.AddTextField(foreign, "f", Box);
        doc.AddRadioButtonGroup("g", [new RadioOption(page, new PdfRectangle(10, 50, 30, 70), "a")]);
        var form = new PdfStructElem("Form");
        doc.RegisterStructElem(export is null ? form.AddFormFieldReference(field) : form.AddFormFieldReference(field, export));

        var ex = Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));

        Assert.Equal("The Form structure element references " + expected, ex.Message);
    }

    [Fact]
    public void TwoResourceNamesThatAreOneKey()
    {
        using var doc = new PdfDocument();
        var canvas = new PdfCanvas(doc.AddPage());
        canvas.SetFont(new PdfFontResource(Standard14.Helvetica, "F\u4E00"), 12);

        var ex = Assert.Throws<ArgumentException>(
            () => canvas.SetFont(new PdfFontResource(Standard14.Courier, "F\u4E01"), 12));

        Assert.Equal(
            Argument(
                "The name 'F\u4E01' is written as the same bytes as 'F\u4E00' for this font resource on this canvas, " +
                "because a character above U+00FF is written as one Latin-1 byte, and a dictionary holds one entry per " +
                "key (ISO 32000-2, 7.3.7). Use only characters up to U+00FF in both names.",
                "font"),
            ex.Message);
    }

    [Fact]
    public void ANameWithTheNullCharacter()
    {
        var ex = Assert.Throws<ArgumentException>(() => new PdfStructElem("TH") { TableHeaderScope = "a\0b" });

        Assert.Equal(
            Argument(
                "The name 'a\\0b' holds the null character, which a PDF name cannot hold (ISO 32000-2, 7.3.5). Pass a " +
                "name without it.",
                "value"),
            ex.Message);
    }
}
