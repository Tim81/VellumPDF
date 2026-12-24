// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #598: one document that holds known and unknown brace tokens in every band position: the
/// document's header (zoned) and footer (a string), and a header and a footer of a
/// <see cref="Document.PageLabel"/> range and of a labelled <see cref="PageBreak"/> range. It uses
/// only members that exist without the report, so the same file builds on a tree that has none.
/// </summary>
internal static class UnknownBandTokenFixture
{
    private static readonly TextStyle Plain = new() { Font = Standard14.Helvetica, FontSize = 12 };

    internal static Document NewDoc(double width = 300, double height = 300) => new()
    {
        PageSize = new PdfRectangle(0, 0, width, height),
        Margins = new EdgeInsets(20),
    };

    internal static RunningBand Band(string template) => new(template, Plain);

    internal static BandZone Zone(string text) => new(text, Plain);

    internal static Paragraph Tall(string text) =>
        new(text, Plain) { Margins = new EdgeInsets(150, 0, 0, 0) };

    /// <summary>Five pages, each with a known and an unknown token somewhere in a band.</summary>
    internal static Document EveryPosition(bool strict)
    {
        var doc = NewDoc();
        doc.StrictDiagnostics = strict;
        doc.Timestamp = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        doc.DocumentId = new byte[16];
        doc.Header = new RunningBand(Zone("{page}"), Zone("{total} of {pages}"), Zone("{ page }"));
        doc.Footer = Band("Pagina {page} van {total}");
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman)
        {
            Header = new RunningBand(Zone("{Page}"), Zone("{pages}"), Zone("")),
            Footer = Band("range {page} {pages} {chapter}"),
        };
        doc.Add(Tall("one"));
        doc.Add(new PageBreak());
        doc.Add(Tall("two"));
        doc.Add(new PageBreak
        {
            PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal)
            {
                Header = Band("{count} {page}"),
                Footer = new RunningBand(Zone("{x}"), Zone("{pages}"), Zone("{rangepages}")),
            },
        });
        doc.Add(Tall("three"));
        doc.Add(new PageBreak());
        doc.Add(Tall("four"));
        return doc;
    }
}
