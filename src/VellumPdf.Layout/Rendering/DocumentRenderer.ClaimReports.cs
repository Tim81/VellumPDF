// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Document;
using VellumPdf.Layout.Elements;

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
}
