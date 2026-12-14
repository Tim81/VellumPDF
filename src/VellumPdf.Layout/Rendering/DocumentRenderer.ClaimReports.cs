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

    // Longest language value a message quotes.
    private const int QuotedLanguageLimit = 40;

    // Every report this claim makes before the layout, in the order the codes are listed in
    // Document.Diagnostics. Returns whether anything was reported.
    private bool ReportClaimGaps()
    {
        var reported = false;
        _sink.CurrentIndex = null;
        _sink.CurrentPage = null;
        reported |= ReportMissingTitleAndLanguage();
        reported |= ReportLanguageTags();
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
    // own, so it is reported only when some text has none. The title and the subject are such text:
    // XmpMetadataWriter writes dc:title and dc:description as rdf:Alt with xml:lang="x-default" only,
    // which names no language, and Info /Title and /Subject are text strings with none, so what is
    // written falls back on the catalog /Lang. veraPDF's rule 7.2-33 refuses an x-default entry
    // without one.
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

        if (string.IsNullOrWhiteSpace(_pdf.Language))
        {
            var undeclared = FirstUndeclaredText();
            if (undeclared is not null || !string.IsNullOrEmpty(_pdf.Info.Title) || !string.IsNullOrEmpty(_pdf.Info.Subject))
            {
                var (kind, index) = undeclared ?? (LayoutElementKind.Document, 0);
                _sink.CurrentKind = kind;
                _sink.CurrentIndex = undeclared is null ? null : index;
                _sink.Report(
                    LayoutDiagnosticCode.MissingDocumentLanguage,
                    0,
                    undeclared is null
                        ? "The document sets no Language, so the catalog has no /Lang, and the title or subject written to the file has no language of its own; ISO 14289-1:2014, 7.2 requires the natural language to be declared. Set Document.Language."
                        : string.Create(
                            CultureInfo.InvariantCulture,
                            $"The document sets no Language, so the catalog has no /Lang, and the text of the {kind} at position {index} has no language of its own; ISO 14289-1:2014, 7.2 requires the natural language to be declared. Set Document.Language."),
                    clause: LayoutDiagnosticSink.ClauseFor(LayoutDiagnosticCode.MissingDocumentLanguage, _pdf.Conformance));
                reported = true;
            }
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

    // ISO 19005-2:2011, 6.7.4 (level A) and ISO 14289-1:2014, 7.2: where /Lang is present, its value
    // is a language identifier, which ISO 32000-1:2008, 14.9.2.2 defines as the empty string or a
    // Language-Tag as RFC 3066 defines it; see LanguageTags. The value read is the one the writer
    // writes, which is the string after Trim, and a value that trims to nothing is not written, so
    // it is not read. Every Language member of Layout is read: the document's, and those of
    // Paragraph, Heading, ListItem and Cell, reached through the elements Document.Add creates.
    private bool ReportLanguageTags()
    {
        if (_pdf.Conformance is not (PdfConformance.PdfUA1 or PdfConformance.PdfA2a)) return false;

        var reported = false;
        var ordinal = 0L;
        void Check(LayoutElementKind kind, int? index, string? language)
        {
            var written = language?.Trim();
            if (string.IsNullOrEmpty(written) || LanguageTags.IsLanguageTag(written)) return;
            _sink.CurrentKind = kind;
            _sink.CurrentIndex = index;
            var quoted = written.Length > QuotedLanguageLimit ? written[..QuotedLanguageLimit] + "..." : written;
            _sink.Report(
                LayoutDiagnosticCode.LanguageNotATag,
                ordinal++,
                kind == LayoutElementKind.Document
                    ? $"The document's Language \"{quoted}\" is not a language tag, so the catalog /Lang is written as given. A tag is letters, digits and hyphens: a first subtag of 1 to 8 letters, then subtags of 1 to 8 letters or digits, each after a hyphen (ISO 32000-1, 14.9.2.2, RFC 3066 section 2.1)."
                    : string.Create(
                        CultureInfo.InvariantCulture,
                        $"The Language \"{quoted}\" of the {kind} at position {index} is not a language tag, so the structure element's /Lang is written as given. A tag is letters, digits and hyphens: a first subtag of 1 to 8 letters, then subtags of 1 to 8 letters or digits, each after a hyphen (ISO 32000-1, 14.9.2.2, RFC 3066 section 2.1)."),
                perElement: true,
                clause: LayoutDiagnosticSink.ClauseFor(LayoutDiagnosticCode.LanguageNotATag, _pdf.Conformance));
            reported = true;
        }

        Check(LayoutElementKind.Document, null, _pdf.Language);
        for (var i = 0; i < _renderers.Count; i++)
        {
            var kind = KindOf(_renderers[i]);
            foreach (var language in LanguagesOf(_renderers[i]))
                Check(kind, i, language);
        }

        _sink.CurrentKind = LayoutElementKind.Document;
        _sink.CurrentIndex = null;
        return reported;
    }

    // Every Language the element and what it holds carry, in document order. A running band has none.
    private static IEnumerable<string?> LanguagesOf(IRenderer renderer)
    {
        switch (renderer)
        {
            case ParagraphRenderer p:
                yield return p.ElementLanguage;
                break;
            case HeadingRenderer h:
                yield return h.Element.Language;
                break;
            case ListRenderer l:
                foreach (var language in ItemLanguages(l.Element.Items))
                    yield return language;
                break;
            case TableRenderer t:
                foreach (var row in t.Element.Rows)
                {
                    foreach (var cell in row.Cells)
                        yield return cell.Language;
                }

                break;
            case NoteBlockRenderer n:
                foreach (var paragraph in n.Element.Paragraphs)
                    yield return paragraph.Language;
                break;
            case AnchoredBlockRenderer a:
                foreach (var content in a.Element.Content)
                {
                    if (content is Paragraph paragraph)
                        yield return paragraph.Language;
                }

                break;
        }
    }

    private static IEnumerable<string?> ItemLanguages(IReadOnlyList<ListItem>? items)
    {
        foreach (var item in items ?? [])
        {
            if (item is null) continue;
            yield return item.Language;
            foreach (var child in ItemLanguages(item.Children))
                yield return child;
        }
    }
}
