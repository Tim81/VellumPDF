// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering.Table;

namespace VellumPdf.Layout.Rendering;

// What the elements and the document's own settings alone say about a conformance claim the file
// would break. Like the band tokens, it is decided before any layout, so it runs once per save and
// a strict save that stops here costs no layout.
public sealed partial class DocumentRenderer
{
    // Longest heading text a message quotes, as NavigationPlan.Describe cuts it.
    private const int QuotedHeadingLimit = 40;

    // Every report this claim makes before the layout, in the order the codes are listed in
    // Document.Diagnostics. Returns whether anything was reported.
    private bool ReportClaimGaps()
    {
        var reported = false;
        _sink.CurrentIndex = null;
        _sink.CurrentPage = null;
        reported |= ReportMissingTitleAndLanguage();
        reported |= ReportHeadingLevels();
        _sink.CurrentKind = LayoutElementKind.Document;
        _sink.CurrentIndex = null;
        return reported;
    }

    // ISO 14289-1:2014, 7.4.2, for a document that is not strongly structured: H1 is the first
    // heading, and a descent never skips a level. The only heading writer is HeadingRenderer, which
    // Document.Add(Heading) creates at the top level, so the headings are the HeadingRenderer
    // entries of the renderer list, in the order they are drawn. A list item, a table cell, a band,
    // an anchored block, a note block and a generated table of contents hold no Heading and write
    // no Hn. The tag is the one HeadingRenderer chooses. With HeadingNumbering set, the walk of
    // NavigationPlan refuses the same two cases before this runs, so a document that reaches here
    // with numbering has none to report.
    private bool ReportHeadingLevels()
    {
        if (_pdf.Conformance != PdfConformance.PdfUA1) return false;

        var reported = false;
        var previous = -1;
        for (var i = 0; i < _renderers.Count; i++)
        {
            if (_renderers[i] is not HeadingRenderer { Element: var heading }) continue;

            var tag = HeadingRenderer.TagIndex(heading.Level);
            var first = previous < 0;
            if (first ? tag != 0 : tag > previous + 1)
            {
                _sink.CurrentKind = LayoutElementKind.Heading;
                _sink.CurrentIndex = i;
                var text = heading.Text.Length > QuotedHeadingLimit ? heading.Text[..QuotedHeadingLimit] + "..." : heading.Text;
                var inv = CultureInfo.InvariantCulture;
                _sink.Report(
                    LayoutDiagnosticCode.HeadingLevelNotAllowedByPdfUa,
                    i,
                    string.Create(
                        inv,
                        $"The heading \"{text}\" (level {heading.Level}) is tagged H{tag + 1}") +
                    (first
                        ? ", but the first heading of a PDF/UA-1 document must be H1."
                        : string.Create(inv, $" after H{previous + 1}, and a descent may not skip a heading level.")),
                    clause: LayoutDiagnosticSink.ClauseFor(LayoutDiagnosticCode.HeadingLevelNotAllowedByPdfUa, _pdf.Conformance));
                reported = true;
            }

            previous = tag;
        }

        return reported;
    }

    // ISO 14289-1:2014, 7.1: the catalog's metadata stream has a dc:title. XmpMetadataWriter writes
    // one exactly when Info.Title is neither null nor empty, so a title of only white space is
    // written and is not reported here. 7.2: natural language is declared "as discussed in ISO
    // 32000-1:2008, 14.9.2 and/or as described in ISO 32000-1:2008, 7.9.2". The catalog /Lang is the
    // default of 14.9.2.3, and PdfDocument.ApplyLanguage writes none for a null, empty or
    // white-space value. Without one, the language is declared when each piece of text carries its
    // own, so it is reported only when some text has none.
    private bool ReportMissingTitleAndLanguage()
    {
        if (_pdf.Conformance != PdfConformance.PdfUA1) return false;

        var reported = false;
        _sink.CurrentKind = LayoutElementKind.Document;
        _sink.CurrentIndex = null;
        if (string.IsNullOrEmpty(_pdf.Info.Title))
        {
            _sink.Report(
                LayoutDiagnosticCode.MissingDocumentTitle,
                0,
                "The document has no title, so the file has no dc:title in its metadata stream, which ISO 14289-1:2014, 7.1 requires of a PDF/UA-1 file. Set Info.Title.",
                clause: LayoutDiagnosticSink.ClauseFor(LayoutDiagnosticCode.MissingDocumentTitle, _pdf.Conformance));
            reported = true;
        }

        if (string.IsNullOrWhiteSpace(_pdf.Language) && FirstUndeclaredText() is var (kind, index))
        {
            _sink.CurrentKind = kind;
            _sink.CurrentIndex = index;
            _sink.Report(
                LayoutDiagnosticCode.MissingDocumentLanguage,
                0,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The document sets no Language, so the catalog has no /Lang, and the text of the {kind} at position {index} has no language of its own; ISO 14289-1:2014, 7.2 requires the natural language to be declared. Set Document.Language, or a Language on every element that holds text."),
                clause: LayoutDiagnosticSink.ClauseFor(LayoutDiagnosticCode.MissingDocumentLanguage, _pdf.Conformance));
            reported = true;
        }

        _sink.CurrentKind = LayoutElementKind.Document;
        _sink.CurrentIndex = null;
        return reported;
    }

    // The first element, in the order added, that holds text with no language declared on it. The
    // elements are the ones Document.Add creates; a renderer of the caller's is not read. A running
    // band is an artifact and holds no text a structure element carries.
    private (LayoutElementKind Kind, int Index)? FirstUndeclaredText()
    {
        for (var i = 0; i < _renderers.Count; i++)
        {
            if (HoldsUndeclaredText(_renderers[i]))
                return (KindOf(_renderers[i]), i);
        }

        return null;
    }

    private static bool Has(string? text) => !string.IsNullOrWhiteSpace(text);

    private static bool Declares(string? language) => !string.IsNullOrWhiteSpace(language);

    private static bool HoldsUndeclaredText(IRenderer renderer) => renderer switch
    {
        ParagraphRenderer p => Has(p.Paragraph.Text) && !Declares(p.ElementLanguage),
        HeadingRenderer h => Has(h.Element.Text) && !Declares(h.Element.Language),
        ListRenderer l => ListHoldsUndeclaredText(l.Element.Items) || l.Element.Caption is { } lc && Has(lc.Text),
        TableRenderer t => TableHoldsUndeclaredText(t.Element),
        NoteBlockRenderer n => n.Element.Paragraphs.Any(p => Has(p.Text) && !Declares(p.Language)),
        AnchoredBlockRenderer a => a.Element.Content.Any(c => c switch
        {
            Paragraph p => Has(p.Text) && !Declares(p.Language),
            LayoutImage => true,
            _ => false,
        }),
        PreformattedRenderer pre => Has(pre.Element.Text),
        // The Figure's alternate text is written whether or not AltText is set ("Figure" when not).
        LayoutImageRenderer => true,
        PieChartRenderer => true,
        _ => false,
    };

    private static bool ListHoldsUndeclaredText(IReadOnlyList<ListItem>? items)
    {
        if (items is null) return false;
        foreach (var item in items)
        {
            if (item is null) continue;
            if (Has(item.Text) && !Declares(item.Language)) return true;
            if (ListHoldsUndeclaredText(item.Children)) return true;
        }

        return false;
    }

    private static bool TableHoldsUndeclaredText(TableElement table)
    {
        if (table.Caption is { } caption && Has(caption.Text)) return true;
        foreach (var row in table.Rows)
        {
            foreach (var cell in row.Cells)
            {
                if (Has(cell.Content) && !Declares(cell.Language)) return true;
            }
        }

        return false;
    }
}
