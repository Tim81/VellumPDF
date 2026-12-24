// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The documents of the byte-identity corpus for #789. Each is built from members that existed before
/// page-label ranges could carry bands, and none holds a range band or the token <c>{rangepages}</c>
/// switched on, so a build that predates the feature and one that has it must save the same file,
/// raise the same exception and report the same diagnostics for every index, except the #583 items, which
/// the test counts. The corpus is read by
/// <see cref="RangeBandByteIdentityTests"/>, which pins the digest of a build without the feature, and
/// by a probe that runs two builds side by side.
/// </summary>
/// <remarks>
/// Shapes: string and zoned bands in a header, a footer or both, with heights that are unset, 24, 40,
/// zero, negative, NaN and infinite; templates with the tokens, with a literal <c>{rangepages}</c>
/// and with <c>ChapterToken</c> on or off; label ranges on the document and on breaks, a labelled
/// break on the first page, two labelled breaks on one page and recto breaks; every element kind;
/// no claim, PDF/A-2b, 2u, 2a and PDF/UA-1; strict mode with a cut band; an empty document; and a
/// renderer that replaces its header while it draws.
/// </remarks>
internal static class RangeBandCorpus
{
    internal const int Count = 1_040;

    private static readonly string[] Templates =
    [
        "{page}",
        "Page {page} of {pages}",
        "A long band template that cannot fit inside the narrow content box of this page at all {page}",
        "",
        "{chapter} | {page}",
        "total {pages}",
        "{rangepages} of {pages}",
        "range {rangepages}",
    ];

    private static readonly HorizontalAlignment[] Alignments =
        [HorizontalAlignment.Left, HorizontalAlignment.Center, HorizontalAlignment.Right, HorizontalAlignment.Justify];

    private static readonly double?[] Heights = [null, 24, 40];
    private static readonly double[] EdgeHeights = [0, -10, double.NaN, double.PositiveInfinity, double.NegativeInfinity];

    private static readonly PdfPageLabelStyle[] LabelStyles =
        [PdfPageLabelStyle.Decimal, PdfPageLabelStyle.LowerRoman, PdfPageLabelStyle.UpperRoman, PdfPageLabelStyle.UpperLetters, PdfPageLabelStyle.None];

    // A hash of the index and a salt, reduced to n values. Stable on every runtime.
    private static int H(int i, int salt, int n) =>
        (int)(((ulong)(uint)(i * 7919 + salt * 104729) * 2654435761UL >> 7) % (ulong)n);

    private static PageLabelRange Range(int i, int salt) =>
        new(LabelStyles[H(i, salt, LabelStyles.Length)], H(i, salt + 1, 3) == 0 ? "p." : null, 1 + H(i, salt + 2, 4) * 2);

    internal static Document Build(int i, string dejaVuPath, byte[] png)
    {
        var claim = H(i, 1, 10) switch
        {
            < 4 => PdfConformance.None,
            < 6 => PdfConformance.PdfA2b,
            < 7 => PdfConformance.PdfA2u,
            < 9 => PdfConformance.PdfA2a,
            _ => PdfConformance.PdfUA1,
        };
        var (width, height) = H(i, 2, 3) switch { 0 => (260.0, 300.0), 1 => (300.0, 200.0), _ => (400.0, 300.0) };
        var doc = new Document
        {
            PageSize = new PdfRectangle(0, 0, width, height),
            Margins = new EdgeInsets(20, 30, 20, 50),
            MirrorMargins = H(i, 3, 3) == 0,
            Conformance = claim,
            Timestamp = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero),
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
        };
        if (claim != PdfConformance.None)
        {
            doc.Language = "en-US";
            doc.Info.Title = "Corpus";
        }

        if (claim is PdfConformance.PdfA2a or PdfConformance.PdfUA1 || H(i, 4, 8) == 0)
            doc.Tagged = true;

        var embed = claim != PdfConformance.None ? H(i, 5, 5) != 0 : H(i, 5, 7) == 0;
        var size = 8 + H(i, 6, 4);
        var font = embed
            ? doc.LoadTrueTypeFont(dejaVuPath)
            : new FontReference(H(i, 7, 3) == 0 ? Standard14.Courier : Standard14.Helvetica);
        var style = new TextStyle { FontRef = font, FontSize = size };

        var chapters = H(i, 8, 3) == 0;
        var literalToken = H(i, 9, 3) == 0;
        var headerKind = H(i, 10, 4);
        var footerKind = H(i, 11, 4);
        if (headerKind != 0) doc.Header = MakeBand(i, 20, headerKind == 3, style, chapters, literalToken);
        if (footerKind != 0) doc.Footer = MakeBand(i, 30, footerKind == 3, style, chapters, literalToken);

        if (H(i, 12, 11) == 0)
        {
            doc.StrictDiagnostics = true;
            doc.Footer = new RunningBand(new string('W', 300) + " {page}", style) { Height = 24 };
        }

        if (i % 97 == 0)
            return doc;

        if (H(i, 13, 3) == 0) doc.PageLabel = Range(i, 40);

        var body = new TextStyle { FontRef = font, FontSize = 10 };
        for (var c = 0; c < 3; c++)
        {
            switch (H(i, 50 + c, 9))
            {
                case 0: doc.Add(new PageBreak()); break;
                case 1: doc.Add(new PageBreak { Recto = true }); break;
                case 2: doc.Add(new PageBreak { PageLabel = Range(i, 60 + c) }); break;
                case 3: doc.Add(new PageBreak { Recto = true, PageLabel = Range(i, 70 + c) }); break;
                case 4:
                    doc.Add(new PageBreak { PageLabel = Range(i, 80 + c) });
                    doc.Add(new PageBreak { PageLabel = Range(i, 90 + c) });
                    break;
            }

            doc.Add(new Heading($"Chapter {c + 1}", body) { Level = 0, BreakBefore = c > 0 && H(i, 100 + c, 2) == 0 ? PageBreakMode.Page : PageBreakMode.None });
            for (var p = 0; p < 2 + H(i, 110 + c, 5); p++)
                doc.Add(new Paragraph(Text(c * 7 + p), body));
            AddExtra(doc, H(i, 120 + c, 10), body, png);
        }

        return doc;
    }

    private static string Text(int n) =>
        $"Paragraph {n}: the quick brown fox jumps over the lazy dog, again and again, over a line that wraps and wraps until it ends on this page or the next.";

    private static RunningBand MakeBand(int i, int salt, bool zoned, TextStyle style, bool chapters, bool literalToken)
    {
        double? height = H(i, salt, 12) == 0 ? EdgeHeights[H(i, salt + 1, EdgeHeights.Length)] : Heights[H(i, salt + 2, Heights.Length)];
        var template = Templates[H(i, salt + 3, literalToken ? Templates.Length : 6)];
        if (zoned)
        {
            if (height is { } h && (!double.IsFinite(h) || h < 24)) height = null;
            return new RunningBand(
                new BandZone("L {page}", style),
                new BandZone(template, style),
                new BandZone("{pages}", style))
            {
                Height = height,
                ChapterToken = chapters,
                MirrorZones = H(i, salt + 4, 2) == 0,
            };
        }

        return new RunningBand(template, style, Alignments[H(i, salt + 5, 4)]) { Height = height, ChapterToken = chapters };
    }

    private static void AddExtra(Document doc, int kind, TextStyle body, byte[] png)
    {
        switch (kind)
        {
            case 0:
                var table = new TableElement { DefaultCellStyle = body };
                for (var r = 0; r < 12; r++)
                {
                    var row = table.AddRow();
                    row.AddCell($"Row {r} A");
                    row.AddCell($"Row {r} B with some more text to wrap in the column");
                }

                doc.Add(table);
                break;
            case 1:
                var list = new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = body };
                for (var r = 0; r < 9; r++) list.Add(new ListItem($"Item {r} of the list with enough words to wrap on this page.", body));
                doc.Add(list);
                break;
            case 2:
                doc.Add(new LayoutImage(LayoutImage.FromBytes(png).Image) { Width = 40, Height = 30 });
                break;
            case 3:
                doc.Add(new LineSeparator());
                break;
            case 4:
                doc.Add(new PieChart { Diameter = 60, Slices = [new PieSlice(1, new ColorRgb(0, 0, 1)), new PieSlice(2, new ColorRgb(1, 0, 0))] });
                break;
            case 5:
                doc.Add(new Preformatted("line one\nline two\n\tline three", body));
                break;
            case 6:
                doc.Add(new NoteBlock().Add("A note with its own paragraph that wraps once or twice.", body));
                break;
        }
    }

    /// <summary>A renderer that puts a taller header in place while it draws, as a caller's can.</summary>
    private sealed class Swapper(DocumentRenderer owner, RunningBand replacement) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) =>
            LayoutResult.Full(new LayoutBox(context.Area.X, context.Area.Y, context.Area.Width, 10));

        public void Draw(DrawContext context) => owner.Header = replacement;
    }

    private static string RendererVariant(int i, Func<byte[], string> hash)
    {
        var pdf = new PdfDocument
        {
            Timestamp = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero),
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
        };
        var style = new TextStyle { Font = Standard14.Helvetica, FontSize = 10 };
        var first = new RunningBand("one {page}", style) { Height = EdgeHeightOrNull(i) };
        var renderer = new DocumentRenderer(pdf, new PdfRectangle(0, 0, 260, 300), new EdgeInsets(20)) { Header = first };
        renderer.Add(new ParagraphRenderer(new Paragraph(Text(1), style)));
        renderer.Add(new Swapper(renderer, new RunningBand("two {page}", style) { Height = 40 }));
        renderer.Add(new ParagraphRenderer(new Paragraph(Text(2), style)));
        using var ms = new MemoryStream();
        renderer.Render(ms);
        return hash(ms.ToArray());
    }

    private static double? EdgeHeightOrNull(int i) => H(i, 1, 3) == 0 ? null : H(i, 2, 3) == 0 ? 30 : EdgeHeights[H(i, 3, EdgeHeights.Length)];

    /// <summary>
    /// One line per document: the SHA-256 of the whole file, or the exception's type and message, then
    /// the diagnostics and band reports the save left. Equal lines mean equal behaviour, except the #583
    /// items, which are left out of the line and handed to <paramref name="figure"/> with the document's
    /// claim and whether it is tagged.
    /// </summary>
    internal static string Outcome(
        int i, string dejaVuPath, byte[] png, Func<byte[], string> hash,
        Action<PdfConformance, bool, LayoutDiagnosticCode>? figure = null)
    {
        var sb = new StringBuilder();
        sb.Append(i).Append(' ');
        if (i % 53 == 1)
        {
            try { sb.Append(RendererVariant(i, hash)); }
            catch (Exception e) { sb.Append("EX ").Append(e.GetType().FullName).Append(": ").Append(e.Message); }
            return sb.ToString();
        }

        Document? doc = null;
        try
        {
            doc = Build(i, dejaVuPath, png);
            using var ms = new MemoryStream();
            doc.Save(ms);
            sb.Append(hash(ms.ToArray()));
        }
        catch (Exception e)
        {
            sb.Append("EX ").Append(e.GetType().FullName).Append(": ").Append(e.Message);
        }

        if (doc is not null)
        {
            sb.Append(" | ");
            foreach (var d in doc.Diagnostics)
            {
                if (d.Code is LayoutDiagnosticCode.FigureWithoutAltText or LayoutDiagnosticCode.FigureWithPlaceholderAltText)
                {
                    // These report what the documents already wrote, so they stay out of the line and the
                    // pin keeps proving that the bytes and every earlier report are unchanged.
                    figure?.Invoke(doc.Conformance, doc.Tagged, d.Code);
                    continue;
                }

                sb.Append(d.Code).Append('/').Append(d.ElementKind).Append('/').Append(d.ElementIndex).Append('/').Append(d.PageNumber)
                    .Append('/').Append(d.Count).Append('/').Append(d.Message).Append(';');
            }

            sb.Append(" | ");
            foreach (var w in doc.BandTruncations) sb.Append(w).Append(';');
            doc.Dispose();
        }

        return sb.ToString();
    }
}
