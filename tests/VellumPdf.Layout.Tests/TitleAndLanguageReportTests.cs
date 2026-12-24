// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Fonts;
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
        int? Index = 0,
        bool NoElementLanguage = false)
    {
        public override string ToString() => Name;
    }

    private static Case Reported(string name, LayoutElementKind kind, int? index, Action<Document, TextStyle> add, bool plain = false) =>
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
        // Every heading writes an outline entry, a text string, which has no language of its own.
        yield return Reported("heading with its own language, whose bookmark has none", LayoutElementKind.Heading, 0,
            (d, s) => d.Add(new Heading("h", s) { Language = "de" }));
        yield return Reported("declared paragraph, then an undeclared one", LayoutElementKind.Paragraph, 1,
            (d, s) => { d.Add(P("a", s, "fr")); d.Add(P("b", s)); });
        // The first element is the one named, not the last.
        yield return Reported("two undeclared paragraphs", LayoutElementKind.Paragraph, 0,
            (d, s) => { d.Add(P("a", s)); d.Add(P("b", s)); });
        yield return Reported("undeclared heading, then an undeclared table", LayoutElementKind.Heading, 0,
            (d, s) =>
            {
                d.Add(new Heading("h", s));
                var t = new TableElement { DefaultCellStyle = s }.SetColumnWidths(100);
                t.AddRow().AddCell("c");
                d.Add(t);
            });
        yield return NotReported("declared paragraph and cell, with a line separator",
            (d, s) =>
            {
                d.Add(P("a", s, "en"));
                var t = new TableElement { DefaultCellStyle = s }.SetColumnWidths(100);
                t.AddRow().AddCell(new Cell("c") { Language = "en" });
                d.Add(t);
                d.Add(new LineSeparator());
            });
        // A running band is an artifact, and veraPDF reads artifact text as text.
        yield return Reported("running header beside a declared paragraph", LayoutElementKind.Header, null,
            (d, s) =>
            {
                d.Header = new RunningBand("band text", s);
                d.Add(P("a", s, "en"));
            });
        yield return Reported("running footer of the page number beside a declared paragraph", LayoutElementKind.Footer, null,
            (d, s) =>
            {
                d.Footer = new RunningBand("{page}", s);
                d.Add(P("a", s, "en"));
            });
        yield return NotReported("running band of white space beside a declared paragraph",
            (d, s) =>
            {
                d.Header = new RunningBand(" ", s);
                d.Add(P("a", s, "en"));
            });
        // The marker is a Lbl with no /Lang of its own; the item's Language goes on the content paragraph only.
        yield return Reported("list item that declares its language, whose marker does not", LayoutElementKind.List, 0,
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
        // A marker drawn as a path, or not drawn, is no text (#302). Helvetica has no U+25AA, so the
        // square is a path in it, and the DejaVu of s draws it as a character.
        yield return NotReported("declared items with path markers",
            (d, s) => d.Add(PathList(ListStyle.UnorderedSquare, new ListItem("i", Helvetica) { Language = "en" })));
        yield return NotReported("declared items with no markers",
            (d, s) => d.Add(new ListElement(ListStyle.UnorderedNone, [new ListItem("i", s) { Language = "en" }])));
        yield return NotReported("item with no language, no text and a path marker",
            (d, s) => d.Add(PathList(ListStyle.UnorderedSquare, new ListItem(" ", Helvetica))));
        yield return Reported("item with no language and a path marker", LayoutElementKind.List, 0,
            (d, s) => d.Add(PathList(ListStyle.UnorderedSquare, new ListItem("i", Helvetica))));
        yield return Reported("item of runs with no language and no marker", LayoutElementKind.List, 0,
            (d, s) => d.Add(new ListElement(ListStyle.UnorderedNone, [new ListItem([new TextRun("i", s)])])));
        yield return Reported("child with no language under a path marker", LayoutElementKind.List, 0,
            (d, s) =>
            {
                var item = new ListItem("i", Helvetica) { Language = "en" };
                item.AddChild(new ListItem("child", Helvetica));
                d.Add(PathList(ListStyle.UnorderedSquare, item));
            });
        yield return Reported("declared child that draws its marker as a character", LayoutElementKind.List, 0,
            (d, s) =>
            {
                var item = new ListItem("i", Helvetica) { Language = "en" };
                item.AddChild(new ListItem("child", s) { Language = "en" });
                d.Add(PathList(ListStyle.UnorderedSquare, item));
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
        yield return NotReported("caption with its own language on a table with declared cells",
            (d, s) =>
            {
                var t = new TableElement { DefaultCellStyle = s, Caption = new Caption("caption", s) { Language = "nl-NL" } }.SetColumnWidths(100);
                t.AddRow().AddCell(new Cell("a") { Language = "en" });
                d.Add(t);
            });
        yield return Reported("caption whose language is white space", LayoutElementKind.Table, 0,
            (d, s) =>
            {
                var t = new TableElement { DefaultCellStyle = s, Caption = new Caption("caption", s) { Language = " " } }.SetColumnWidths(100);
                t.AddRow().AddCell(new Cell("a") { Language = "en" });
                d.Add(t);
            });
        yield return NotReported("list with a caption and items that declare theirs, with a path marker",
            (d, s) => d.Add(new ListElement(ListStyle.UnorderedSquare, [new ListItem("i", Helvetica) { Language = "en" }])
            {
                DefaultStyle = Helvetica,
                Caption = new Caption("caption", s) { Language = "nl-NL" },
            }));
        yield return Reported("image whose caption declares its language, whose alternate text cannot", LayoutElementKind.Image, 0,
            (d, s) => d.Add(new LayoutImage(ImageFixtures.Png()) { Caption = new Caption("caption", s) { Language = "nl-NL" } }));
        yield return NotReported("note block of declared paragraphs",
            (d, s) => d.Add(new NoteBlock().Add(P("n", s, "en")).Add(P("m", s, "en"))));
        yield return Reported("note block with an undeclared paragraph", LayoutElementKind.NoteBlock, 0,
            (d, s) => d.Add(new NoteBlock().Add(P("n", s, "en")).Add(P("m", s))));
        yield return NotReported("anchored block of a declared paragraph",
            (d, s) => d.Add(new AnchoredBlock(100).Add(P("a", s, "en"))));
        // An artifact block has no structure element, so its paragraph carries no /Lang whatever it declares.
        yield return Reported("artifact anchored block of a declared paragraph", LayoutElementKind.AnchoredBlock, 0,
            (d, s) => d.Add(new AnchoredBlock(100) { IsArtifact = true }.Add(P("a", s, "en"))));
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

    private static TextStyle Helvetica => new() { FontRef = Standard14.Helvetica, FontSize = 12 };

    private static ListElement PathList(ListStyle style, ListItem item) => new(style, [item]) { DefaultStyle = Helvetica };

    public static TheoryData<Case> CaseData() => [.. Cases()];

    // An item below the second level is written only with every level drawn (#771).
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public void AnUndeclaredItemBelowTheDrawnLevelsIsNotReported(bool every, int reports)
    {
        var doc = TitleAndLanguage(null, null, (d, s) =>
        {
            d.DrawNestedListLevels = every;
            var third = new ListItem("three", Helvetica);
            var second = new ListItem("two", Helvetica) { Language = "en" };
            second.AddChild(third);
            var first = new ListItem("one", Helvetica) { Language = "en" };
            first.AddChild(second);
            d.Add(PathList(ListStyle.UnorderedSquare, first));
        });

        Save(doc);

        Assert.Equal(reports, doc.Diagnostics.Count(IsLanguage));
    }

    [Theory]
    [MemberData(nameof(CaseData))]
    public void WithoutACatalogLang_theLanguageIsReportedExactlyWhenSomeTextHasNoLanguageOfItsOwn(Case c)
    {
        // No title, so only the elements decide; the title's own part is the theory below.
        var doc = TitleAndLanguage(null, null, c.Add);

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

        // The file holds no /Lang for a document whose elements declare none: the report points at a gap in the file.
        if (c.NoElementLanguage) Assert.False(HasLangKey(bytes));
    }

    // The title and the subject are text with no language of their own: dc:title and dc:description are
    // written as rdf:Alt with xml:lang="x-default", which is no language, and veraPDF's 7.2-33 refuses an
    // x-default entry without a catalog /Lang. Every paragraph here declares its language, so the title
    // and the subject alone decide. The file ties the verdict to the mechanism: a report exactly when the
    // saved file holds an x-default entry.
    [Theory]
    [InlineData(null, null, false)]
    [InlineData("", "", false)]
    [InlineData("Title", null, true)]
    [InlineData(null, "Subject", true)]
    [InlineData("Title", "Subject", true)]
    [InlineData(" ", null, true)]
    [InlineData("", "Subject", true)]
    public void WithoutACatalogLang_aWrittenTitleOrSubjectIsReported_evenWhenEveryParagraphDeclaresALanguage(
        string? title, string? subject, bool reported)
    {
        var doc = TitleAndLanguage(title, null, (d, s) => d.Add(P("text", s, "nl")));
        doc.Info.Subject = subject;

        var bytes = Save(doc);

        var items = doc.Diagnostics.Where(IsLanguage).ToList();
        Assert.Equal(reported, items.Count == 1);
        Assert.Equal(reported, System.Text.Encoding.Latin1.GetString(bytes).Contains("xml:lang=\"x-default\"", StringComparison.Ordinal));
        // The title is also missing when it is null or empty, and its own report is not the language's.
        Assert.Equal(string.IsNullOrEmpty(title), doc.Diagnostics.Any(IsTitle));
        if (!reported) return;
        var item = Assert.Single(items);
        Assert.Equal(LayoutElementKind.Document, item.ElementKind);
        Assert.Null(item.ElementIndex);
        Assert.Equal("ISO 14289-1:2014, 7.2", item.Clause);
        Assert.Contains("title or subject", item.Message);

        // Strict mode refuses the same document before any layout.
        var strict = TitleAndLanguage(title, null, (d, s) => d.Add(P("text", s, "nl")), strict: true);
        strict.Info.Subject = subject;
        var ex = Assert.Throws<InvalidOperationException>(() => Save(strict));
        // The first error names the code, and a missing title comes before the language.
        Assert.Contains(string.IsNullOrEmpty(title) ? "MissingDocumentTitle" : "MissingDocumentLanguage", ex.Message);
    }

    [Fact]
    public void WithoutACatalogLang_aTitleAndAnUndeclaredParagraphAreOneItem_onTheParagraph()
    {
        var doc = TitleAndLanguage("Title", null, (d, s) => d.Add(P("text", s)));

        Save(doc);

        var item = Assert.Single(doc.Diagnostics, IsLanguage);
        Assert.Equal(LayoutElementKind.Paragraph, item.ElementKind);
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
