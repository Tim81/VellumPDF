// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The language of a tagged link and of the text it prints (ISO 14289-1, 7.2): a reference prints a
/// label, so an element that holds only one writes text.
/// </summary>
public sealed class TaggedLinkLanguageReportTests
{
    private static byte[] Save(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static Document Build(string holder, string reference, string? language, string? title, out LayoutElementKind kind)
    {
        var doc = NewDocument(PdfConformance.PdfUA1);
        doc.Language = null;
        doc.Info.Title = title;
        doc.HeadingNumbering = new HeadingNumbering();
        doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Table" } };
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 11 };
        TextRun[] Runs() =>
        [
            reference switch
            {
                "page" => TextRun.PageReference("target", style),
                "heading" => TextRun.HeadingReference("head", style),
                _ => TextRun.CaptionReference("cap", style),
            },
        ];

        kind = LayoutElementKind.Paragraph;
        switch (holder)
        {
            case "paragraph":
                doc.Add(new Paragraph(Runs()) { Language = language });
                break;
            case "note":
                kind = LayoutElementKind.NoteBlock;
                doc.Add(new NoteBlock().Add(new Paragraph(Runs()) { Language = language }));
                break;
            case "anchored":
                kind = LayoutElementKind.AnchoredBlock;
                doc.Add(new AnchoredBlock(100).Add(new Paragraph(Runs()) { Language = language }));
                break;
            case "table caption":
                kind = LayoutElementKind.Table;
                var table = new TableElement { Caption = new Caption(Runs()) { Language = language } };
                table.AddRow().AddCell(new Cell("x") { Style = style, Language = "en-US" });
                doc.Add(table);
                break;
            case "cell":
                kind = LayoutElementKind.Table;
                var holding = new TableElement();
                holding.AddRow().AddCell(new Cell(Runs()) { Language = language });
                doc.Add(holding);
                break;
            case "list caption":
                kind = LayoutElementKind.List;
                doc.Add(new ListElement { Caption = new Caption(Runs()) { Language = language } });
                break;
        }

        // The targets come after, so that the holder is the first element with text.
        if (reference == "page")
            doc.Add(new Paragraph("target", style) { Anchor = "target", Language = "en-US" });
        if (reference == "heading")
            doc.Add(new Heading("Head", style) { Anchor = "head", Language = "en-US" });
        if (reference == "caption")
        {
            var cap = new TableElement { Anchor = "cap", Caption = new Caption([new TextRun("cap", style)]) };
            cap.AddRow().AddCell(new Cell("c") { Style = style, Language = "en-US" });
            doc.Add(cap);
        }

        return doc;
    }

    public static TheoryData<string, string, bool> Holders()
    {
        var data = new TheoryData<string, string, bool>();
        foreach (var holder in new[] { "paragraph", "note", "anchored", "cell", "table caption", "list caption" })
            foreach (var reference in new[] { "page", "heading", "caption" })
                foreach (var titled in new[] { false, true })
                    data.Add(holder, reference, titled);
        return data;
    }

    [Theory]
    [MemberData(nameof(Holders))]
    public void ATextThatIsOnlyAReference_isReportedAsTextWithNoLanguage(string holder, string reference, bool titled)
    {
        using var doc = Build(holder, reference, null, titled ? "t" : null, out var kind);
        var bytes = Save(doc);

        var found = Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.MissingDocumentLanguage);
        Assert.Equal((kind, 0), (found.ElementKind, found.ElementIndex));
        Assert.Contains("7.2-34", FailedRules(VeraPdf("ua1", bytes)));
    }

    [Theory]
    [InlineData("paragraph")]
    [InlineData("note")]
    [InlineData("anchored")]
    [InlineData("cell")]
    [InlineData("table caption")]
    [InlineData("list caption")]
    public void AReferenceInAnElementWithALanguage_isNotReported(string holder)
    {
        using var doc = Build(holder, "page", "nl", "t", out var kind);
        Save(doc);

        Assert.DoesNotContain(
            doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.MissingDocumentLanguage && d.ElementKind == kind);
    }

    // veraPDF 7.2-24 reads the language of an annotation's Contents from the element that holds it.
    [Theory]
    [InlineData("paragraph")]
    [InlineData("heading")]
    [InlineData("list item")]
    [InlineData("note")]
    [InlineData("cell of runs")]
    public void ALinkTakesTheLanguageOfItsElement(string holder)
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.Language = null;
        doc.Info.Title = "t";
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        var style = new TextStyle { FontRef = font, FontSize = 11 };
        TextRun[] Runs() =>
        [
            new("see ", style),
            new("here", new TextStyle { FontRef = font, FontSize = 11, LinkUri = "https://example.com/a" }),
            new(" and ", style),
            new("there", new TextStyle { FontRef = font, FontSize = 11, LinkAnchor = "target" }),
            TextRun.PageReference("target", style),
        ];

        switch (holder)
        {
            case "paragraph": doc.Add(new Paragraph(Runs()) { Language = "nl" }); break;
            case "heading": doc.Add(new Heading(Runs()) { Level = 0, Language = "nl" }); break;
            case "list item": doc.Add(new ListElement().Add(new ListItem(Runs()) { Language = "nl" })); break;
            case "note": doc.Add(new NoteBlock().Add(new Paragraph(Runs()) { Language = "nl" })); break;
            case "cell of runs":
                var table = new TableElement();
                table.AddRow().AddCell(new Cell(Runs()) { Language = "nl" });
                doc.Add(table);
                break;
        }

        doc.Add(new Paragraph("target", style) { Anchor = "target", Language = "nl" });
        var failed = FailedRules(VeraPdf("ua1", Save(doc)));

        Assert.DoesNotContain("7.2-24", failed);
    }

    // An item whose only run is a reference prints a label, at both levels and with or without a
    // language on the item: a Language is on the item's paragraph, not on its marker.
    [Theory]
    [MemberData(nameof(ItemHolders))]
    public void AnItemThatIsOnlyAReference_isReportedUnlessItHasALanguageAndNoMarker(
        string reference, bool nested, string? language, bool marker)
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.Language = null;
        doc.Info.Title = "t";
        doc.HeadingNumbering = new HeadingNumbering();
        doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Table" } };
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 11 };
        var item = new ListItem(
        [
            reference switch
            {
                "page" => TextRun.PageReference("target", style),
                "heading" => TextRun.HeadingReference("head", style),
                _ => TextRun.CaptionReference("cap", style),
            },
        ])
        { Language = language };
        var list = new ListElement(marker ? ListStyle.Unordered : ListStyle.UnorderedNone) { DefaultStyle = style };
        list.Add(nested ? new ListItem("", style).AddChild(item) : item);
        doc.Add(list);
        doc.Add(new Heading("Head", style) { Anchor = "head", Language = "en-US" });
        doc.Add(new Paragraph("target", style) { Anchor = "target", Language = "en-US" });
        var cap = new TableElement { Anchor = "cap", Caption = new Caption([new TextRun("cap", style)]) };
        cap.AddRow().AddCell(new Cell("c") { Style = style, Language = "en-US" });
        doc.Add(cap);
        var bytes = Save(doc);

        var named = doc.Diagnostics.Any(d => d.Code == LayoutDiagnosticCode.MissingDocumentLanguage && d.ElementIndex == 0);
        Assert.Equal(marker || language is null, named);
        if (named) Assert.Contains("7.2-34", FailedRules(VeraPdf("ua1", bytes)));
    }

    public static TheoryData<string, bool, string?, bool> ItemHolders()
    {
        var data = new TheoryData<string, bool, string?, bool>();
        foreach (var reference in new[] { "page", "heading", "caption" })
            foreach (var nested in new[] { false, true })
                foreach (var language in new[] { null, "nl" })
                    foreach (var marker in new[] { false, true })
                        data.Add(reference, nested, language, marker);
        return data;
    }
}
