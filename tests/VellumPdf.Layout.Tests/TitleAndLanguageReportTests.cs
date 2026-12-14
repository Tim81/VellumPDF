// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.ClaimReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The reports of a PDF/UA-1 document with no title (ISO 14289-1:2014, 7.1) or no language (7.2)
/// (#748). 7.1: "The Metadata stream in the document's catalog dictionary shall contain a dc:title
/// entry". 7.2: "Natural language shall be declared as discussed in ISO 32000-1:2008, 14.9.2 and/or
/// as described in ISO 32000-1:2008, 7.9.2." A catalog /Lang is the default of 14.9.2.3 and an
/// element's /Lang overrides it, so a document without a catalog /Lang is reported only when some
/// text has no language of its own.
/// </summary>
public sealed class TitleAndLanguageReportTests
{
    private static bool IsTitle(LayoutDiagnostic d) => d.Code == LayoutDiagnosticCode.MissingDocumentTitle;

    private static bool IsLanguage(LayoutDiagnostic d) => d.Code == LayoutDiagnosticCode.MissingDocumentLanguage;

    private static Paragraph P(string text, TextStyle style, string? language = null) =>
        new(text, style) { Language = language };

    public sealed record Case(
        string Name,
        Action<Document, TextStyle> Add,
        LayoutElementKind? Kind,
        int Index = 0,
        bool NoElementLanguage = false)
    {
        public override string ToString() => Name;
    }

    private static Case Reported(string name, LayoutElementKind kind, int index, Action<Document, TextStyle> add, bool plain = false) =>
        new(name, add, kind, index, plain);

    private static Case NotReported(string name, Action<Document, TextStyle> add) => new(name, add, null);

    // Each row says whether a document with no catalog /Lang meets 7.2, and which element is the first
    // that holds text with no language of its own. Written from the clause and 14.9.2.3, not read off
    // the renderer.
    public static IEnumerable<Case> Cases()
    {
        yield return Reported("paragraph with no language", LayoutElementKind.Paragraph, 0, (d, s) => d.Add(P("text", s)), plain: true);
        yield return NotReported("paragraph with its own language", (d, s) => d.Add(P("text", s, "nl-NL")));
        yield return Reported("paragraph whose language is white space", LayoutElementKind.Paragraph, 0, (d, s) => d.Add(P("text", s, "  ")));
        yield return Reported("paragraph whose language is empty", LayoutElementKind.Paragraph, 0, (d, s) => d.Add(P("text", s, "")));
        yield return NotReported("paragraph of white space only", (d, s) => d.Add(P(" ", s)));
        yield return Reported("string added to the document", LayoutElementKind.Paragraph, 0, (d, s) => d.Add("text", s), plain: true);
        yield return Reported("heading with no language", LayoutElementKind.Heading, 0, (d, s) => d.Add(new Heading("h", s)), plain: true);
        yield return NotReported("heading with its own language", (d, s) => d.Add(new Heading("h", s) { Language = "de" }));
        yield return Reported("declared paragraph, then an undeclared one", LayoutElementKind.Paragraph, 1,
            (d, s) => { d.Add(P("a", s, "fr")); d.Add(P("b", s)); });
        yield return NotReported("declared heading, paragraph, list item and cell",
            (d, s) =>
            {
                d.Add(new Heading("h", s) { Language = "en" });
                d.Add(P("a", s, "en"));
                d.Add(new ListElement(ListStyle.Unordered, [new ListItem("i", s) { Language = "en" }]) { DefaultStyle = s });
                var t = new TableElement { DefaultCellStyle = s }.SetColumnWidths(100);
                t.AddRow().AddCell(new Cell("c") { Language = "en" });
                d.Add(t);
            });
        yield return NotReported("line separator and a running band beside a declared paragraph",
            (d, s) =>
            {
                d.Header = new RunningBand("band text", s);
                d.Add(P("a", s, "en"));
                d.Add(new LineSeparator());
            });
        yield return NotReported("list item declared",
            (d, s) => d.Add(new ListElement(ListStyle.Unordered, [new ListItem("i", s) { Language = "en" }]) { DefaultStyle = s }));
        yield return Reported("list item with no language", LayoutElementKind.List, 0,
            (d, s) => d.Add(new ListElement(ListStyle.Unordered, [new ListItem("i", s)]) { DefaultStyle = s }), plain: true);
        // The Language of an item is written on its own paragraph, so a child item does not inherit it.
        yield return Reported("declared item with an undeclared child", LayoutElementKind.List, 0,
            (d, s) =>
            {
                var item = new ListItem("i", s) { Language = "en" };
                item.AddChild(new ListItem("child", s));
                d.Add(new ListElement(ListStyle.Unordered, [item]) { DefaultStyle = s, });
            });
        yield return Reported("cell with no language", LayoutElementKind.Table, 0,
            (d, s) =>
            {
                var t = new TableElement { DefaultCellStyle = s }.SetColumnWidths(100, 100);
                t.AddRow().AddCell(new Cell("a") { Language = "en" }).AddCell("b");
                d.Add(t);
            }, plain: false);
        yield return Reported("caption of a table with declared cells", LayoutElementKind.Table, 0,
            (d, s) =>
            {
                var t = new TableElement { DefaultCellStyle = s, Caption = new Caption("caption", s) }.SetColumnWidths(100);
                t.AddRow().AddCell(new Cell("a") { Language = "en" });
                d.Add(t);
            });
        yield return NotReported("note block of declared paragraphs",
            (d, s) => d.Add(new NoteBlock().Add(P("n", s, "en")).Add(P("m", s, "en"))));
        yield return Reported("note block with an undeclared paragraph", LayoutElementKind.NoteBlock, 0,
            (d, s) => d.Add(new NoteBlock().Add(P("n", s, "en")).Add(P("m", s))));
        yield return NotReported("anchored block of a declared paragraph",
            (d, s) => d.Add(new AnchoredBlock(100).Add(P("a", s, "en"))));
        yield return Reported("anchored block with an undeclared paragraph", LayoutElementKind.AnchoredBlock, 0,
            (d, s) => d.Add(new AnchoredBlock(100).Add(P("a", s))));
        yield return Reported("preformatted block, which has no Language", LayoutElementKind.Preformatted, 0,
            (d, s) => d.Add(new Preformatted("code", s)), plain: true);
        yield return NotReported("preformatted block of white space",
            (d, s) => d.Add(new Preformatted(" ", s)));
        // An image's Figure always carries alternate text, "Figure" when AltText is null.
        yield return Reported("image without alternate text", LayoutElementKind.Image, 0,
            (d, s) => d.Add(new LayoutImage(ImageFixtures.Png())), plain: true);
        yield return Reported("image with alternate text", LayoutElementKind.Image, 0,
            (d, s) => d.Add(new LayoutImage(ImageFixtures.Png()) { AltText = "a red square" }), plain: true);
        yield return Reported("pie chart", LayoutElementKind.PieChart, 0,
            (d, s) => d.Add(new PieChart { Slices = [new PieSlice(1, new ColorRgb(1, 0, 0), "a")] }), plain: true);
    }

    public static TheoryData<Case> CaseData() => [.. Cases()];

    [Theory]
    [MemberData(nameof(CaseData))]
    public void WithoutACatalogLang_theLanguageIsReportedExactlyWhenSomeTextHasNoLanguageOfItsOwn(Case c)
    {
        var doc = TitleAndLanguage("Title", null, c.Add);

        var bytes = Save(doc);

        var items = doc.Diagnostics.Where(IsLanguage).ToList();
        if (c.Kind is not { } kind)
        {
            Assert.Empty(items);
            return;
        }

        var item = Assert.Single(items);
        Assert.Equal(LayoutDiagnosticSeverity.Error, item.Severity);
        Assert.Equal("ISO 14289-1:2014, 7.2", item.Clause);
        Assert.Equal(kind, item.ElementKind);
        Assert.Equal(c.Index, item.ElementIndex);
        Assert.Contains("7.2", item.Message);
        Assert.Contains("/Lang", item.Message);

        // The file holds no /Lang for a document whose elements declare none: the report is of a real gap.
        if (c.NoElementLanguage) Assert.False(HasLangKey(bytes));
        Assert.DoesNotContain(doc.Diagnostics, IsTitle);
    }

    [Theory]
    [MemberData(nameof(CaseData))]
    public void WithACatalogLang_nothingIsReportedWhateverTheElementsDeclare(Case c)
    {
        var doc = TitleAndLanguage("Title", "en-US", c.Add);

        Save(doc);

        Assert.DoesNotContain(doc.Diagnostics, IsLanguage);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData(" ", true)]
    [InlineData("\t", true)]
    [InlineData(" ", true)]
    [InlineData(" ", true)]
    [InlineData("nl", false)]
    public void ALanguageThatIsNullEmptyOrWhiteSpace_isNotWritten_andSoIsReportedWhenSomeTextIsUndeclared(string? language, bool reported)
    {
        var doc = TitleAndLanguage("Title", language, (d, s) => d.Add(P("text", s)));

        var bytes = Save(doc);

        Assert.Equal(reported, doc.Diagnostics.Any(IsLanguage));
        Assert.Equal(!reported, HasLangKey(bytes));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    // A title of white space only is written to dc:title as given, so the clause's entry is present.
    [InlineData(" ", false)]
    [InlineData("\t\n", false)]
    [InlineData(" ", false)]
    [InlineData("T", false)]
    public void ATitleThatIsNullOrEmpty_hasNoDcTitle_andIsReported_whereOneOfWhiteSpaceIsWrittenAndIsNot(string? title, bool reported)
    {
        var doc = TitleAndLanguage(title, "en-US", (d, s) => d.Add(P("text", s)));

        var bytes = Save(doc);

        var item = doc.Diagnostics.SingleOrDefault(IsTitle);
        Assert.Equal(reported, item is not null);
        Assert.Equal(!reported, HasDcTitle(bytes));
        if (item is null) return;
        Assert.Equal(LayoutDiagnosticSeverity.Error, item.Severity);
        Assert.Equal("ISO 14289-1:2014, 7.1", item.Clause);
        Assert.Equal(LayoutElementKind.Document, item.ElementKind);
        Assert.Null(item.ElementIndex);
        Assert.Contains("7.1", item.Message);
        Assert.Contains("dc:title", item.Message);
    }

    [Fact]
    public void ADocumentWithNeitherIsReportedOncePerGap_andStrictRefusesItBeforeAnyLayout()
    {
        var lax = TitleAndLanguage(null, null, (d, s) => d.Add(P("text", s)));
        var bytes = Save(lax);
        Assert.Equal(
            [LayoutDiagnosticCode.MissingDocumentTitle, LayoutDiagnosticCode.MissingDocumentLanguage],
            lax.Diagnostics.Select(d => d.Code));
        Assert.False(HasDcTitle(bytes));
        Assert.False(HasLangKey(bytes));

        var strict = TitleAndLanguage(null, null, (d, s) => d.Add(P("text", s)), strict: true);
        var ex = Assert.Throws<InvalidOperationException>(() => Save(strict));
        Assert.Contains("MissingDocumentTitle (ISO 14289-1:2014, 7.1)", ex.Message);
        Assert.Contains("1 further error item(s)", ex.Message);
        Assert.Equal(2, strict.Diagnostics.Count);

        // The refusal came before any layout, so the document saves once the switch is off.
        strict.StrictDiagnostics = false;
        Assert.Equal(Sha256(bytes), Sha256(Save(strict)));
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2a)]
    public void WithoutAPdfUa1Claim_neitherIsReported(PdfConformance claim)
    {
        var doc = FontReportSupport.NewDocument(claim);
        doc.StrictDiagnostics = true;
        doc.Add(P("text", new TextStyle { FontRef = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 12 }));

        Save(doc);

        Assert.DoesNotContain(doc.Diagnostics, d => IsTitle(d) || IsLanguage(d));
    }
}
