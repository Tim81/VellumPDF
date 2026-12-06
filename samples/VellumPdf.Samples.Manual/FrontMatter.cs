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
    /// <param name="footer">The footer of the contents pages: the page label alone.</param>
    public static void Write(LayoutDocument doc, ManualStyles s, RunningBand footer)
    {
        TitlePage(doc, s);
        Colophon(doc, s);
        Contents(doc, s, footer);
    }

    // The title page is two blocks placed against the content area, so no gap on it is a top margin
    // and the blocks take no room in the flow. The first hangs from the top, the second stands on
    // the bottom.
    private static void TitlePage(LayoutDocument doc, ManualStyles s)
    {
        var width = ContentWidth(doc);
        var head = new AnchoredBlock(width) { RelativeTo = AnchorFrame.ContentArea, Position = AnchorPosition.TopLeft, OffsetY = 120 };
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

        var foot = new AnchoredBlock(width) { RelativeTo = AnchorFrame.ContentArea, Position = AnchorPosition.BottomLeft };
        foot.Add(new Paragraph("Models AL-5 and AL-5W", s.TitleLine) { SpaceAfter = 3 });
        foot.Add(new Paragraph("Firmware 3.2 and later", s.TitleLine) { SpaceAfter = 3 });
        foot.Add(new Paragraph("Edition 4, November 2026", s.TitleLine) { SpaceAfter = 90 });
        foot.Add(new Paragraph(
            "Aerolith is a fictitious product. This manual is a sample document, built to show what a " +
            "long, structured PDF/A document looks like when it is made with the VellumPdf Layout API.",
            s.Small));
        doc.Add(foot);
    }

    // The colophon stands at the bottom of the reverse of the title page, as a colophon does.
    private static void Colophon(LayoutDocument doc, ManualStyles s)
    {
        doc.Add(new PageBreak
        {
            PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman, null, 2) { NoHeader = true, NoFooter = true },
        });
        var block = new AnchoredBlock(ContentWidth(doc))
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
        var link = ManualStyles.WithLink(s.Small, ManualDocument.ColophonAddress);
        block.Add(new Paragraph(
        [
            new TextRun(line[..at], s.Small),
            new TextRun(ManualDocument.ColophonAddress, link),
            new TextRun(line[(at + ManualDocument.ColophonAddress.Length)..], s.Small),
        ])
        { SpaceAfter = 14 });
        block.Add(new Paragraph(
            "Placeholder: the gaps in the body of this manual are top margins, because a bottom margin " +
            "adds no space (#704). The title page and this page use SpaceAfter.", s.Small));
        doc.Add(block);
    }

    private static void Contents(LayoutDocument doc, ManualStyles s, RunningBand footer)
    {
        doc.Add(new PageBreak
        {
            Recto = true,
            PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman, null, 3) { NoHeader = true, Footer = footer },
        });
        // The contents are not in the list of headings they print, and a heading is numbered unless
        // it says it is not.
        doc.Add(new Heading("Contents", s.Chapter)
        {
            Level = 0,
            Anchor = "contents",
            KeepWithNext = true,
            SpaceAfter = 10,
            Numbered = false,
            InContents = false,
        });
        doc.Add(new Paragraph(
            "Placeholder: the lines below print each title and its page and leave out the number the " +
            "heading carries (#809).",
            s.Small)
        { KeepWithNext = true, SpaceAfter = 6 });
        doc.Add(new TableOfContents
        {
            Depth = 2,
            EntryStyle = s.Body,
            LevelStyles = [s.Bold, s.Body],
            IndentPerLevel = 18,
            EntrySpacing = 2.5,
        });
    }

    private static double ContentWidth(LayoutDocument doc) =>
        doc.PageSize.Width - doc.Margins.Left - doc.Margins.Right;
}
