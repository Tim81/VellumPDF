// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Samples.Manual;

/// <summary>The title page, its reverse with the colophon, and the contents.</summary>
public static class FrontMatter
{
    /// <summary>Adds the front matter, which the document numbers i, ii and iii.</summary>
    /// <param name="doc">The document to fill.</param>
    /// <param name="s">The styles to draw with.</param>
    public static void Write(LayoutDocument doc, ManualStyles s)
    {
        TitlePage(doc, s);
        Colophon(doc, s);
        Contents(doc, s);
    }

    // The title page is two blocks placed against the content area, so no gap on it is a top margin
    // and the blocks take no room in the flow. The first hangs from the top, the second stands on
    // the bottom.
    private static void TitlePage(LayoutDocument doc, ManualStyles s)
    {
        var head = new AnchoredBlock(PageGeometry.TextWidth)
        {
            RelativeTo = AnchorFrame.ContentArea,
            Position = AnchorPosition.TopLeft,
            OffsetY = 120,
        };
        head.Add(new Paragraph("AEROLITH", s.TitleLine) { SpaceAfter = 6 });
        head.Add(new Paragraph("AL-5", s.TitleName) { SpaceAfter = 4 });
        head.Add(new Paragraph("Air purifier", s.TitleKind) { SpaceAfter = 18 });
        head.Add(new LineSeparator
        {
            Color = ManualStyles.Brand,
            LineWidth = 2.5,
            Margins = new EdgeInsets(0, 0, 0, 0),
            SpaceAfter = 18,
        });
        head.Add(new Paragraph("User manual", s.TitleKind));
        doc.Add(head);

        var foot = new AnchoredBlock(PageGeometry.TextWidth)
        {
            RelativeTo = AnchorFrame.ContentArea,
            Position = AnchorPosition.BottomLeft,
        };
        foot.Add(new Paragraph("Models AL-5 and AL-5W", s.TitleLine) { SpaceAfter = 3 });
        foot.Add(new Paragraph("Firmware 3.2 and later", s.TitleLine) { SpaceAfter = 3 });
        foot.Add(new Paragraph("Edition 4, November 2026", s.TitleLine) { SpaceAfter = 90 });
        foot.Add(new Paragraph(
            "Aerolith is a fictitious product. This manual is a sample document, built to show what a " +
            "long, structured PDF/A document looks like when it is made with the VellumPdf Layout API.",
            s.Small));
        doc.Add(foot);
    }

    // The colophon stands at the bottom of the reverse of the title page. The break sets no label,
    // so the page is ii and has no band, like the title page.
    private static void Colophon(LayoutDocument doc, ManualStyles s)
    {
        doc.Add(new PageBreak());
        var block = new AnchoredBlock(PageGeometry.TextWidth)
        {
            RelativeTo = AnchorFrame.ContentArea,
            Position = AnchorPosition.BottomLeft,
        };
        block.Add(new Paragraph("Colophon", s.Subsection) { SpaceAfter = 6 });
        block.Add(new Paragraph(
            "Copyright 2026 Aerolith Appliances, a fictitious company. All names, models, figures and " +
            "addresses in this manual are invented. Do not rely on them.", s.Small)
        { SpaceAfter = 6 });
        block.Add(new Paragraph(
            "The text is set in Liberation Serif, Liberation Sans and Liberation Mono. The file " +
            "conforms to PDF/A-2u, so every font is embedded and all text can be searched and copied.",
            s.Small)
        { SpaceAfter = 6 });

        // The one external link in the manual. Three runs share a line: the text before the
        // address, the address as a link, and the text after it.
        var line = ManualDocument.ColophonLine;
        var at = line.IndexOf(ManualDocument.ColophonAddress, StringComparison.Ordinal);
        var link = ManualStyles.Copy(s.Small, ManualStyles.LinkBlue, ManualDocument.ColophonAddress);
        block.Add(new Paragraph(
        [
            new TextRun(line[..at], s.Small),
            new TextRun(ManualDocument.ColophonAddress, link),
            new TextRun(line[(at + ManualDocument.ColophonAddress.Length)..], s.Small),
        ]));
        doc.Add(block);
    }

    // The contents draw the page label alone. A range with other bands cannot go on counting, so its
    // first number, iii, is typed: the title page and its reverse are two pages.
    private static void Contents(LayoutDocument doc, ManualStyles s)
    {
        doc.Add(new PageBreak
        {
            Recto = true,
            PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman, firstNumber: 3)
            {
                NoHeader = true,
                Footer = new RunningBand("{page}", s.Small),
            },
        });
        // This heading titles the list and is not a chapter, so it takes no number and no line.
        doc.Add(new Heading("Contents", s.Chapter)
        {
            Level = 0,
            Anchor = "contents",
            KeepWithNext = true,
            SpaceAfter = 10,
            Numbered = false,
            InContents = false,
        });
        doc.Add(new TableOfContents
        {
            Depth = 2,
            EntryStyle = s.Body,
            LevelStyles = [s.Bold, s.Body],
            IndentPerLevel = 18,
            EntrySpacing = 2.5,
        });
    }
}
