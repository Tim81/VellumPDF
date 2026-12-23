// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Images;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Documents for #847: an element whose height is the content height of an A4 page plus a chosen
/// excess. 72 pt margins at the sides and the bottom.
/// </summary>
internal static class FitExactSupport
{
    internal const double PageHeight = 841.89;

    internal static double ContentHeight(double top) => PageHeight - (top + 72);

    internal static Document NewDocument(double top = 72) => new()
    {
        PageSize = new PdfRectangle(0, 0, 595.28, PageHeight),
        Margins = new EdgeInsets(top, 72, 72, 72),
        Timestamp = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero),
        DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
    };

    internal static TextStyle Style(double leading) =>
        new() { Font = Standard14.Helvetica, FontSize = 10, Leading = leading };

    internal static string Lines(int n) => string.Join('\n', Enumerable.Repeat("x", n));

    internal static byte[] Save(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    // The number of times "(x)" is shown, over the whole file.
    internal static int Shown(byte[] pdf) =>
        System.Text.RegularExpressions.Regex.Matches(Normalise(pdf), @"\(x\) Tj").Count;

    private static byte[] Bmp()
    {
        var b = new byte[54 + 16];
        b[0] = (byte)'B';
        b[1] = (byte)'M';
        BitConverter.GetBytes(b.Length).CopyTo(b, 2);
        BitConverter.GetBytes(54).CopyTo(b, 10);
        BitConverter.GetBytes(40).CopyTo(b, 14);
        BitConverter.GetBytes(2).CopyTo(b, 18);
        BitConverter.GetBytes(2).CopyTo(b, 22);
        BitConverter.GetBytes((short)1).CopyTo(b, 26);
        BitConverter.GetBytes((short)24).CopyTo(b, 28);
        BitConverter.GetBytes(16).CopyTo(b, 34);
        return b;
    }

    // Adds one element of the named kind that is `height` tall. `lines` is used by the text kinds.
    internal static void Add(Document doc, string kind, double height, int lines = 2)
    {
        var style = Style(height / lines);
        switch (kind)
        {
            case "paragraph":
                doc.Add(new Paragraph(Lines(lines), style) { Margins = EdgeInsets.Zero });
                break;
            case "heading":
                doc.Add(new Heading(Lines(lines), style) { Margins = EdgeInsets.Zero });
                break;
            case "preformatted":
                doc.Add(new Preformatted(Lines(lines), style) { Margins = EdgeInsets.Zero });
                break;
            case "preformatted line":
                doc.Add(new Preformatted("x", Style(height)) { Margins = EdgeInsets.Zero });
                break;
            // Helvetica has no disc, so the marker of each item is drawn as a path (#302).
            case "list disc":
                var discs = new ListElement(ListStyle.UnorderedDisc) { Margins = EdgeInsets.Zero };
                for (var i = 0; i < lines; i++) discs.Add("x", style);
                doc.Add(discs);
                break;
            case "list":
                var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero };
                for (var i = 0; i < lines; i++) list.Add("x", style);
                doc.Add(list);
                break;
            case "note":
                var note = new NoteBlock { BorderWidth = 0, Padding = EdgeInsets.Zero };
                note.Add(new Paragraph(Lines(lines), style) { Margins = EdgeInsets.Zero });
                doc.Add(note);
                break;
            case "anchored":
                var block = new AnchoredBlock(300) { RelativeTo = AnchorFrame.Page };
                block.Add(new Paragraph(Lines(lines), Style(height / lines)) { Margins = EdgeInsets.Zero });
                doc.Add(block);
                break;
            case "pie":
                doc.Add(new PieChart
                {
                    Slices = [new PieSlice(1, ColorRgb.Black)],
                    Diameter = height,
                    Margins = EdgeInsets.Zero,
                });
                break;
            case "separator":
                doc.Add(new LineSeparator { LineWidth = height, Margins = EdgeInsets.Zero });
                break;
            case "image":
                doc.Add(new LayoutImage(BmpImageLoader.Load(Bmp())) { Width = 10, Height = height });
                break;
            case "table":
                var table = new TableElement { DefaultCellStyle = style, Margins = EdgeInsets.Zero };
                for (var i = 0; i < lines; i++) table.AddRow().AddCell(new Cell("x") { Padding = EdgeInsets.Zero });
                doc.Add(table);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "No such kind.");
        }
    }

    // The page count, or "refused" when the save throws InvalidOperationException.
    internal static string Outcome(Document doc)
    {
        try
        {
            return PageCount(Save(doc)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (InvalidOperationException)
        {
            return "refused";
        }
    }
}
