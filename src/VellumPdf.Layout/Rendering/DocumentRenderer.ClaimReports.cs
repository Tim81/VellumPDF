// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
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
    // Longest heading text a message quotes.
    private const int QuotedHeadingLimit = 40;

    // Longest language value a message quotes.
    private const int QuotedLanguageLimit = 40;

    // Every report this claim makes before the layout: the title and the language, then the language
    // tags, then the heading levels; the list of codes in the Document.Diagnostics remarks is ordered
    // differently. Returns whether anything was reported.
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
                var text = Cut(heading.Text, QuotedHeadingLimit);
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
            var metadata = !string.IsNullOrEmpty(_pdf.Info.Title) || !string.IsNullOrEmpty(_pdf.Info.Subject);
            if (undeclared is not null || metadata)
            {
                var (kind, index, what) = undeclared ?? (LayoutElementKind.Document, null, "the title or subject written to the file");
                _sink.CurrentKind = kind;
                _sink.CurrentIndex = index;
                _sink.Report(
                    LayoutDiagnosticCode.MissingDocumentLanguage,
                    0,
                    $"The document sets no Language, so the catalog has no /Lang, and {what} has no language of its own; ISO 14289-1:2014, 7.2 requires the natural language to be declared. Set Document.Language.",
                    clause: LayoutDiagnosticSink.ClauseFor(LayoutDiagnosticCode.MissingDocumentLanguage, _pdf.Conformance));
                reported = true;
            }
        }

        _sink.CurrentKind = LayoutElementKind.Document;
        _sink.CurrentIndex = null;
        return reported;
    }

    // The first thing, in the order the save writes it, that is text with no language declared on it
    // or on a structure ancestor. "Text the save writes" is read from what the renderers write, not
    // from the element types: a heading always writes an outline entry, a text string with no
    // language (veraPDF 7.2-2); a list item's marker written as characters is in a Lbl with no /Lang
    // of its own (7.2-34), and one drawn as a path or not drawn is no text; an image or a chart writes a Figure with alternate text; a running band is an
    // artifact, and veraPDF reads artifact text too (7.2-34). The elements are the ones Document.Add
    // creates; a renderer of the caller's is not read.
    private (LayoutElementKind Kind, int? Index, string What)? FirstUndeclaredText()
    {
        _titlesWithALanguage = [.. _renderers.OfType<HeadingRenderer>()
            .Select(h => h.Element)
            .Where(h => h.Anchor is not null && h.Language?.Trim() is { Length: > 0 } tag && Rfc5646.IsWellFormed(tag))
            .Select(h => h.Anchor!)];
        _captionWordsWithALanguage = [.. _renderers.SelectMany(CaptionNumberTable.CaptionsOf)
            .Where(c => c.Placement.Caption is { Label.Length: > 0 } caption && Declares(caption.Language))
            .Select(c => AnchorOf(c.Placement.Element))
            .OfType<string>()];

        for (var i = 0; i < _renderers.Count; i++)
        {
            if (UndeclaredTextOf(_renderers[i]) is { } what)
                return (KindOf(_renderers[i]), i, $"{what} of the {KindOf(_renderers[i])} at position {i}");
        }

        if (BandHoldsText(Header)) return (LayoutElementKind.Header, null, "the text of the header band");
        if (BandHoldsText(Footer)) return (LayoutElementKind.Footer, null, "the text of the footer band");
        if (_rangeBands is { } set)
        {
            foreach (var site in set.Sites)
            {
                if (BandHoldsText(site.Band))
                    return (site.Kind == RunningBandKind.Header ? LayoutElementKind.Header : LayoutElementKind.Footer, null, $"the text of {site.Subject}");
            }
        }

        return null;
    }

    private static bool Has(string? text) => !string.IsNullOrWhiteSpace(text);

    // The anchors of the headings whose title a reference declares in the heading's language (#957).
    private HashSet<string> _titlesWithALanguage = [];

    // The anchors of the captioned elements whose caption has a word and a language of its own,
    // which a reference to them declares when it prints the word (#1056).
    private HashSet<string> _captionWordsWithALanguage = [];

    private static string? AnchorOf(object captioned) => captioned switch
    {
        TableElement table => table.Anchor,
        ListElement list => list.Anchor,
        LayoutImage image => image.Anchor,
        _ => null,
    };

    // A reference run has no text before the layout and prints a label all the same. A label with the
    // title of a heading that has a language, or with a caption's own word and language, is not text
    // without one.
    private bool HasText(string text, IReadOnlyList<TextRun> runs) =>
        Has(text) || runs.Any(r => r is { IsReference: true }
            && !(r.IncludesTitle && _titlesWithALanguage.Contains(r.ReferenceAnchor!))
            && !(r.ReferencesCaption && r.IncludesLabel && _captionWordsWithALanguage.Contains(r.ReferenceAnchor!)));

    private static bool Declares(string? language) => !string.IsNullOrWhiteSpace(language);

    private static bool BandHoldsText(RunningBand? band)
    {
        if (band is null) return false;
        if (!band.IsZoned) return Has(band.Template);
        foreach (var zone in new[] { band.Left, band.Center, band.Right })
        {
            if (zone is not null && zone.Runs.Any(r => Has(r.Text))) return true;
        }

        return false;
    }

    // What the renderer writes that has no language, as a noun phrase, or null when it writes none.
    private string? UndeclaredTextOf(IRenderer renderer) => renderer switch
    {
        ParagraphRenderer p => HasText(p.Paragraph.Text, p.Paragraph.Runs) && !Declares(p.ElementLanguage) ? "the text" : null,
        // The outline entry is written for every heading, with the heading's text or its BookmarkTitle.
        HeadingRenderer => "the bookmark title",
        ListRenderer l => ListWritesText(l.Element) ? "the item markers or text" : null,
        TableRenderer t => TableHoldsUndeclaredText(t.Element) ? "the text" : null,
        NoteBlockRenderer n => n.Element.Paragraphs.Any(p => HasText(p.Text, p.Runs) && !Declares(p.Language)) ? "the text" : null,
        AnchoredBlockRenderer a => AnchoredBlockHoldsUndeclaredText(a.Element) ? "the text" : null,
        PreformattedRenderer pre => Has(pre.Element.Text) ? "the text" : null,
        // The Figure's alternate text is written whether or not AltText is set ("Figure" when not).
        LayoutImageRenderer => "the alternate text",
        PieChartRenderer => "the alternate text",
        _ => null,
    };

    // An artifact block writes no structure element, so its paragraphs carry no /Lang whatever they
    // declare, and its text is still text to veraPDF; an image in it is an artifact with no text.
    private bool AnchoredBlockHoldsUndeclaredText(AnchoredBlock block) => block.Content.Any(c => c switch
    {
        Paragraph p => HasText(p.Text, p.Runs) && (block.IsArtifact || !Declares(p.Language)),
        LayoutImage => !block.IsArtifact,
        _ => false,
    });

    // Whether the list writes text with no language: its caption, a marker written as characters,
    // whose Lbl has no /Lang, or the text of an item that declares none. The Language of an item is
    // on its own paragraph only, so a child does not take it. The levels read are those LanguagesOf
    // reads. An item is expanded once: every item read without returning has a marker that is a
    // path or not drawn, so what its children take from its style is the same on every visit.
    private bool ListWritesText(ListElement list)
    {
        if (list.Caption is { } caption && CaptionHoldsUndeclaredText(caption)) return true;

        var marker = list.FormatMarker(1);
        var defaultStyle = list.DefaultStyle ?? TextStyle.Default;
        var stack = new Stack<(ListItem? Item, TextStyle Inherited, int Level)>();
        foreach (var item in list.Items)
            stack.Push((item, defaultStyle, 0));

        var expanded = new HashSet<ListItem>(ReferenceEqualityComparer.Instance);
        while (stack.Count > 0)
        {
            var (item, inherited, level) = stack.Pop();
            if (item is null) continue;

            var style = item.Style ?? inherited;
            // The question the renderer asks, so the two agree on what is a character.
            if (ListRenderer.MarkerShape(list.Style, style, marker) is null) return true;
            if (!Declares(item.Language) && HasText(item.Text, item.OwnRuns ?? [])) return true;
            if ((level == 0 || DrawNestedListLevels) && item.Children is { } children && expanded.Add(item))
            {
                foreach (var child in children)
                    stack.Push((child, style, level + 1));
            }
        }

        return false;
    }

    // A counted caption draws its number in its own P, so without a Language it has undeclared text
    // even when all the runs of the caller declare theirs (#1056). The walk has numbered by now.
    private bool CaptionHoldsUndeclaredText(Caption caption) =>
        !Declares(caption.Language)
        && (_navigation.CaptionNumbers?.NumberOf(caption) is not null || HasText(caption.Text, caption.Runs));

    private bool TableHoldsUndeclaredText(TableElement table)
    {
        if (table.Caption is { } caption && CaptionHoldsUndeclaredText(caption)) return true;
        foreach (var row in table.Rows)
        {
            foreach (var cell in row.Cells)
            {
                if (HasText(cell.Content, cell.Runs ?? []) && !Declares(cell.Language)) return true;
            }
        }

        return false;
    }

    // ISO 19005-2:2011, 6.2.11.4.1 and ISO 14289-1:2014, 7.21.4.1: only a font program that is
    // legally embeddable for unlimited, universal rendering. Neither names fsType; the two values
    // reported are the ones by which a font states that it is not (OpenType, OS/2, fsType).
    private void ReportRestrictedFonts()
    {
        if (_pdf.Conformance == PdfConformance.None) return;

        const FontEmbeddingRestrictions Reported =
            FontEmbeddingRestrictions.RestrictedLicense | FontEmbeddingRestrictions.BitmapOnly;
        var fonts = _pdf.EmbeddedFontHandles;
        HashSet<string>? used = null;
        for (var i = 0; i < fonts.Count; i++)
        {
            var restrictions = fonts[i].EmbeddingRestrictions & Reported;
            if (restrictions == 0) continue;
            used ??= _pdf.UsedEmbeddedFontNames();
            if (!used.Contains(fonts[i].ResourceName)) continue;

            var states = restrictions == Reported
                ? "Restricted License embedding and bitmap-only embedding"
                : restrictions == FontEmbeddingRestrictions.RestrictedLicense
                    ? "Restricted License embedding"
                    : "bitmap-only embedding";
            var clause = LayoutDiagnosticSink.ClauseFor(LayoutDiagnosticCode.FontEmbeddingRestricted, _pdf.Conformance);
            _sink.Report(
                LayoutDiagnosticCode.FontEmbeddingRestricted,
                i,
                $"The font {Cut(fonts[i].PostScriptName, QuotedLanguageLimit)} ({fonts[i].ResourceName}) states {states} in its OS/2 fsType and is embedded all the same. The document claims {FallbackChecks.ClaimName(_pdf.Conformance)}, and {clause} allows only a font that may legally be embedded for unlimited, universal rendering. Use another font. If your licence permits this embedding, keep StrictDiagnostics off. A document that needs no claim can set Conformance to None.",
                clause: clause);
        }
    }

    // ISO 19005-2:2011, 6.7.4 (level A) and ISO 14289-1:2014, 7.2: where /Lang is present, its value
    // is a language identifier, which ISO 32000-1:2008, 14.9.2.2 defines as the empty string or a
    // Language-Tag as RFC 3066 defines it; see LanguageTags. The value read is the one the writer
    // writes, which is the string after Trim, and a value that trims to nothing is not written, so
    // it is not read. Every Language member of Layout is read except Caption.Language, which refuses
    // a bad value: the document's, and those of Paragraph, Heading, ListItem and Cell, reached
    // through the elements Document.Add creates.
    private bool ReportLanguageTags()
    {
        if (_pdf.Conformance is not (PdfConformance.PdfUA1 or PdfConformance.PdfA2a)) return false;

        var reported = false;
        // One item per element and value as written. The subject numbers the value, the whole of it
        // and not what the message quotes, and the key holds the element's kind and position.
        Dictionary<string, long>? values = null;
        void Check(LayoutElementKind kind, int? index, string? language)
        {
            var written = language?.Trim();
            if (string.IsNullOrEmpty(written) || LanguageTags.IsLanguageTag(written)) return;
            _sink.CurrentKind = kind;
            _sink.CurrentIndex = index;
            values ??= new Dictionary<string, long>(StringComparer.Ordinal);
            if (!values.TryGetValue(written, out var value))
                values.Add(written, value = values.Count);
            // The message is built only for a new item.
            _sink.Report(
                LayoutDiagnosticCode.LanguageNotATag,
                value,
                _ => LanguageMessage(kind, index, written),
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

    private static string LanguageMessage(LayoutElementKind kind, int? index, string written)
    {
        var quoted = Cut(written, QuotedLanguageLimit);
        return kind == LayoutElementKind.Document
            ? $"The document's Language \"{quoted}\" is not a language tag, so the catalog /Lang is written as given. A tag is ASCII letters, digits and hyphens: a first subtag of 1 to 8 ASCII letters, then subtags of 1 to 8 ASCII letters or digits, each after a hyphen (ISO 32000-1, 14.9.2.2, RFC 3066 section 2.1)."
            : string.Create(
                CultureInfo.InvariantCulture,
                $"The Language \"{quoted}\" of the {kind} at position {index} is not a language tag, so the structure element's /Lang is written as given. A tag is ASCII letters, digits and hyphens: a first subtag of 1 to 8 ASCII letters, then subtags of 1 to 8 ASCII letters or digits, each after a hyphen (ISO 32000-1, 14.9.2.2, RFC 3066 section 2.1).");
    }

    // Every Language the save writes for the element and what it holds, in document order. A running
    // band has none, an artifact block writes no structure element, and a list level the layout does
    // not draw writes nothing. Caption.Language is written and not read here: its init accessor
    // refuses every value that this check would report.
    private IEnumerable<string?> LanguagesOf(IRenderer renderer)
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
                foreach (var language in new ListLanguageWalk().Languages(l.Element.Items, DrawNestedListLevels))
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
            case AnchoredBlockRenderer a when !a.Element.IsArtifact:
                foreach (var content in a.Element.Content)
                {
                    if (content is Paragraph paragraph)
                        yield return paragraph.Language;
                }

                break;
        }
    }

    // The first limit UTF-16 units of the text, without a lone high surrogate at the cut.
    private static string Cut(string text, int limit)
    {
        if (text.Length <= limit) return text;
        var end = char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit;
        return text[..end] + "...";
    }
}
