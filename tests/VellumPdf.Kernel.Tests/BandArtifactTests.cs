// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG3Support;
using LayoutDocument = VellumPdf.Layout.Document;
using TextRun = VellumPdf.Layout.Elements.TextRun;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// What the artifacts of running bands say (ISO 14289-1, 7.8). veraPDF has no rule for that clause, so these
/// read every artifact of every page.
/// </summary>
public sealed class BandArtifactTests
{
    private const string Header = "/Type /Pagination /Subtype /Header";
    private const string Footer = "/Type /Pagination /Subtype /Footer";

    // Each artifact of each page as "<property list>|<operators>", the property list empty for BMC.
    private static List<string[]> Artifacts(byte[] bytes, int leftOpen = 0)
    {
        using var pdf = new Pdf(bytes);
        var scan = ScanPages(pdf);
        Assert.Equal(leftOpen, scan.Problems.Count);
        Assert.All(scan.Problems, problem => Assert.Contains("never closed", problem, StringComparison.Ordinal));
        return [.. Enumerable.Range(0, pdf.Reader.PageCount).Select(page => scan.Sequences
            .Where(s => s.Page == page && s.Artifact)
            .Select(s =>
            {
                Assert.Equal(s.IsBdc, s.Properties.Length > 0);
                return s.Properties.Trim('<', '>', ' ') + "|" + string.Join(',', s.Ops);
            })
            .ToArray())];
    }

    private static TextStyle Style(EmbeddedFontHandle font, double size = 9) => new() { FontRef = font, FontSize = size };

    private static (LayoutDocument Doc, EmbeddedFontHandle Font) Start(PdfConformance claim, bool? tagged = null)
    {
        var doc = G3Fixtures.NewDocument(claim, tagged);
        return (doc, doc.UseTrueTypeFont(DejaVuBytes));
    }

    // Four pages: a zoned header with a rule and a logo and a string footer with a rule; then a range with its own
    // header and no footer; then a range with no header. Margins are mirrored. The body holds other artifacts.
    private static byte[] ManyPages(PdfConformance claim, bool? tagged = null)
    {
        var (doc, font) = Start(claim, tagged);
        doc.Margins = new EdgeInsets(40, 40, 40, 60);
        doc.MirrorMargins = true;
        var logo = new LayoutImage(VellumPdf.Images.BmpImageLoader.Load(TinyBmp())) { Width = 20 };
        doc.Header = new RunningBand(
            BandZone.Logo(logo), new BandZone("Zoned", Style(font)), new BandZone("{page}", Style(font)))
        {
            Height = 28,
            Rule = new BandRule(BandRulePosition.Below),
            MirrorZones = true,
        };
        doc.Footer = new RunningBand("page {page}", Style(font)) { Rule = new BandRule(BandRulePosition.Above) };

        doc.Add(new Paragraph([new TextRun("one", Style(font))]));
        doc.Add(new LineSeparator());
        doc.Add(new PageBreak());
        doc.Add(new NoteBlock { Background = new ColorRgb(0.9, 0.9, 1), BorderWidth = 1 }.Add("note", Style(font)));
        doc.Add(new PageBreak
        {
            PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal)
            {
                Header = new RunningBand("Range header", Style(font)),
                NoFooter = true,
            },
        });
        doc.Add(new Paragraph([new TextRun("three", Style(font))]));
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { NoHeader = true } });
        doc.Add(new Paragraph([new TextRun("four", Style(font))]));
        return Save(doc);
    }

    [Fact]
    public void UnderPdfUa1EveryBandArtifactOnEveryPageSaysWhichItIs()
    {
        var pages = Artifacts(ManyPages(PdfConformance.PdfUA1));

        string[] zoned = [Header + "|S,Do,Tj,Tj"];
        string[] footer = [Footer + "|S", Footer + "|Tj"];
        Assert.Equal(4, pages.Count);
        Assert.Equal(["|S", .. zoned, .. footer], pages[0]);
        Assert.Equal(["|f,f", .. zoned, .. footer], pages[1]);
        Assert.Equal([Header + "|Tj"], pages[2]);
        Assert.Equal(footer, pages[3]);
    }

    public static TheoryData<string> Variants() =>
    [
        "empty-template", "empty-template-rule", "zoned-empty", "zoned-rule-only", "zoned-logo-only",
        "nothing-fits", "nothing-fits-rule", "open-path", "open-sequence",
    ];

    private static (RunningBand? Band, string[] Expected) Variant(string name, EmbeddedFontHandle font, string type)
    {
        var rule = new BandRule(BandRulePosition.Above);
        string Typed(string ops) => type + "|" + ops;
        return name switch
        {
            "empty-template" => (new RunningBand("", Style(font)), []),
            "empty-template-rule" => (new RunningBand("", Style(font)) { Rule = rule }, [Typed("S")]),
            "zoned-empty" => (new RunningBand(BandZone.Empty, BandZone.Empty, BandZone.Empty) { Height = 20 }, []),
            "zoned-rule-only" => (
                new RunningBand(BandZone.Empty, BandZone.Empty, BandZone.Empty) { Height = 20, Rule = rule },
                [Typed("S")]),
            "zoned-logo-only" => (
                new RunningBand(
                    BandZone.Logo(new LayoutImage(VellumPdf.Images.BmpImageLoader.Load(TinyBmp())) { Width = 10 }),
                    BandZone.Empty, BandZone.Empty)
                { Height = 20 },
                [Typed("Do")]),
            "nothing-fits" => (new RunningBand("WWWW", Style(font, 330)), []),
            "nothing-fits-rule" => (new RunningBand("WWWW", Style(font, 330)) { Rule = rule }, [Typed("S")]),
            _ => (new RunningBand("f", Style(font)), [Typed("Tj")]),
        };
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void UnderPdfUa1ABandIsTypedWhateverItPaints(string name)
    {
        foreach (var header in new[] { true, false })
        {
            var (doc, font) = Start(PdfConformance.PdfUA1);
            var (band, expected) = Variant(name, font, header ? Header : Footer);
            if (header)
                doc.Header = band;
            else
                doc.Footer = band;

            if (name is "open-path" or "open-sequence")
                doc.Add(new LeftOpen(name == "open-path"));
            else
                doc.Add(new Paragraph([new TextRun("body", Style(font))]));

            // The sequence a caller left open is the one thing the scan may report.
            Assert.Equal(expected, Assert.Single(Artifacts(Save(doc), name == "open-sequence" ? 1 : 0)));
        }
    }

    // A caller's renderer that leaves a path or a sequence open when its page's bands are drawn. The save succeeds.
    private sealed class LeftOpen(bool path) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => LayoutResult.Full(context.Area.WithHeight(20));

        public void Draw(DrawContext context)
        {
            if (path)
                context.Canvas.Rectangle(10, 10, 5, 5);
            else
                context.Canvas.BeginSpanMarkedContent("en");
        }
    }

    // ── Every other save keeps its bytes ───────────────────────────────────────────────────────

    private static string ContentHash(byte[] bytes)
    {
        using var pdf = new Pdf(bytes);
        var content = string.Concat(
            Enumerable.Range(0, pdf.Reader.PageCount).SelectMany(page => ContentStreams(pdf, page)));
        return Convert.ToHexString(SHA256.HashData(Encoding.Latin1.GetBytes(content)));
    }

    // Recorded before the bands were typed.
    // #588: the tagged rows re-recorded; a tagged file ends the last word of a line with a space.
    [Theory]
    [InlineData(PdfConformance.None, false, "81A212587F31A1C7F474EEC823223BBC920AA40501D40861C5C6DDF7447716F0")]
    [InlineData(PdfConformance.None, true, "A4D66291CD32D15175BFAF0F6C87DBE29700406411E8C2BFD6835515DE422382")]
    [InlineData(PdfConformance.PdfA2b, true, "A4D66291CD32D15175BFAF0F6C87DBE29700406411E8C2BFD6835515DE422382")]
    [InlineData(PdfConformance.PdfA2u, true, "A4D66291CD32D15175BFAF0F6C87DBE29700406411E8C2BFD6835515DE422382")]
    [InlineData(PdfConformance.PdfA2a, true, "A4D66291CD32D15175BFAF0F6C87DBE29700406411E8C2BFD6835515DE422382")]
    public void WithoutAPdfUaClaimABandedDocumentKeepsItsBytes(PdfConformance claim, bool tagged, string expected) =>
        Assert.Equal(expected, ContentHash(ManyPages(claim, tagged)));

    // #588: re-recorded for the space that ends the last word of a line.
    [Fact]
    public void UnderPdfUa1ADocumentWithNoBandKeepsItsBytes()
    {
        var (doc, font) = Start(PdfConformance.PdfUA1);
        doc.Add(new Paragraph([new TextRun("body", Style(font))]));
        doc.Add(new LineSeparator());
        doc.Add(new NoteBlock { BorderWidth = 1 }.Add("note", Style(font)));
        var table = new TableElement { DefaultCellStyle = Style(font) }.SetColumnWidths(100);
        table.AddRow().AddCell("cell");
        doc.Add(table);

        Assert.Equal("1C40AD7D9650947EBABDAFF2BA4213DACEFF2472BB2F80F6C2A389E7BC66E4E3", ContentHash(Save(doc)));
    }

    // ── Oracles ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void VeraPdfAndQpdfAcceptTheTypedBands()
    {
        var bytes = ManyPages(PdfConformance.PdfUA1);
        Assert.Contains(Artifacts(bytes).SelectMany(p => p), a => a.StartsWith(Header, StringComparison.Ordinal));

        Assert.Empty(VeraPdfFailures("ua1", bytes));
        QpdfChecks(bytes);
    }
}
