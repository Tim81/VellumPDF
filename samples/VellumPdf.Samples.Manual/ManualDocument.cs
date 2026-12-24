// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Samples.Manual;

/// <summary>
/// Builds the user manual of a made-up air purifier, the Aerolith AL-5, as a PDF/A-2u document
/// with the Layout API alone.
/// </summary>
public static class ManualDocument
{
    /// <summary>The address named in the colophon.</summary>
    public const string ColophonAddress = "https://celestium.nl";

    /// <summary>The colophon sentence as it reads on the page, address included.</summary>
    public const string ColophonLine =
        $"Typeset with VellumPdf. Sample text courtesy of the Celestium team ({ColophonAddress}).";

    /// <summary>
    /// The issue date of the edition, used as the document date unless the caller passes another.
    /// </summary>
    public static readonly DateTimeOffset IssueDate = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The document ID of the edition, used unless the caller passes another.</summary>
    public static byte[] DefaultDocumentId() => Convert.FromHexString("A3011E5000000000000000000000A105");

    /// <summary>
    /// Builds the manual. The caller saves it and disposes it.
    /// </summary>
    /// <param name="timestamp">The creation and modification date written to the file.</param>
    /// <param name="documentId">The file identifier, 16 bytes.</param>
    /// <returns>The document, ready to save.</returns>
    public static LayoutDocument Build(DateTimeOffset? timestamp = null, byte[]? documentId = null)
    {
        var doc = new LayoutDocument
        {
            PageSize = PageSize.A4,
            Margins = new EdgeInsets(PageGeometry.Top, PageGeometry.Outer, PageGeometry.Bottom, PageGeometry.Inner),
            MirrorMargins = true,
            Conformance = PdfConformance.PdfA2u,
            Tagged = true,
            Language = "en-US",
            Timestamp = timestamp ?? IssueDate,
            DocumentId = documentId ?? DefaultDocumentId(),
            // An error the layout would only report, such as a character with no glyph, stops the save.
            StrictDiagnostics = true,
            // Every level of a nested list is drawn, a long address breaks after a slash or a
            // hyphen, and a block that fills a page exactly stays on it.
            DrawNestedListLevels = true,
            BreakLongWordsAtPlaces = true,
            FitExactHeights = true,
        };
        doc.Info.Title = "Aerolith AL-5 User Manual";
        doc.Info.Author = "Aerolith Appliances (a fictitious company)";
        doc.Info.Subject = "Operating and maintenance instructions for the Aerolith AL-5 air purifier";
        doc.Info.Keywords = "air purifier, user manual, sample document, PDF/A-2u";

        var styles = ManualStyles.Create(doc);
        SetNumbering(doc);
        SetBands(doc, styles);

        // The front matter is numbered i, ii, iii. The title page and its reverse carry no band, and
        // the contents carry only the page label. The body restarts at 1 where the first chapter
        // begins and draws the document's bands, with its own page count.
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman) { NoHeader = true, NoFooter = true };
        FrontMatter.Write(doc, styles, new RunningBand("{page}", styles.Header));
        doc.Add(new PageBreak { Recto = true, PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) });

        WriteBody(new ManualWriter(doc, styles));
        return doc;
    }

    // The document counts the chapters, sections, tables and figures. The text of a heading or a
    // caption holds no number, and a reference asks for it by anchor. The no-break space keeps a
    // label and its number on one line.
    private static void SetNumbering(LayoutDocument doc)
    {
        doc.HeadingNumbering = new HeadingNumbering();
        doc.CaptionNumbering = new CaptionNumbering
        {
            Tables = new CaptionCounter { Label = "Table", LabelSeparator = "\u00A0", Suffix = "." },
            Figures = new CaptionCounter { Label = "Figure", LabelSeparator = "\u00A0", Suffix = "." },
        };
    }

    // The running header holds the product name and the chapter title, the footer the document and
    // the page of the pages in the body. Both swap sides on a left-hand page, so the chapter title
    // and the page number always stand at the outer edge.
    private static void SetBands(LayoutDocument doc, ManualStyles styles)
    {
        doc.Header = new RunningBand(
            new BandZone("Aerolith AL-5", styles.Header), BandZone.Empty, new BandZone("{chapter}", styles.Header))
        {
            ChapterToken = true,
            MirrorZones = true,
            Rule = new BandRule(BandRulePosition.Below, 0.5, ManualStyles.Grey),
        };
        doc.Footer = new RunningBand(
            new BandZone("User manual", styles.Header),
            BandZone.Empty,
            new BandZone("Page {page} of {rangepages}", styles.Header))
        {
            RangePagesToken = true,
            MirrorZones = true,
            Rule = new BandRule(BandRulePosition.Above, 0.5, ManualStyles.Grey),
        };
    }

    private static void WriteBody(ManualWriter w)
    {
        Introduction.Write(w);
        Safety.Write(w);
        Installation.Write(w);
        DailyUse.Write(w);
        Network.Write(w);
        Care.Write(w);
        Troubleshooting.Write(w);
        Specifications.Write(w);
        Appendices.Write(w);
    }
}
