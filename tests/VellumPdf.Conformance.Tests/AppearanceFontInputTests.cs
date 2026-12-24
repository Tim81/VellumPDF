// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Conformance.Tests.Oracle;

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// Which fonts of a page and of an annotation appearance are reported, on hand-built files (#882):
/// ISO 14289-1:2014, 7.21.4.1 and 7.21.7, and ISO 19005-2:2011, 6.2.11.4.1.
/// </summary>
[Collection("veraPDF")]
public sealed class AppearanceFontInputTests
{
    private const string Embedding = "ISO14289-1:7.21.4.1-1";
    private const string Mapping = "ISO14289-1:7.21.7-1";
    private const string PdfAEmbedding = "ISO19005-2:6.2.11.4.1-font-embedding";

    private const string Helvetica = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>";
    private const string ZapfDingbats = "<< /Type /Font /Subtype /Type1 /BaseFont /ZapfDingbats >>";

    [Theory]
    [InlineData("page ZapfDingbats", true, true, true)]
    [InlineData("page ZapfDingbats with ToUnicode", true, false, true)]
    [InlineData("appearance in mode 3", false, false, false)]
    [InlineData("appearance in an embedded font", false, false, false)]
    [InlineData("appearance ZapfDingbats with ToUnicode", true, false, true)]
    [InlineData("stamp", true, false, true)]
    [InlineData("font in the resources and not shown", false, false, false)]
    [InlineData("page and appearance", true, true, true)]
    public void BothToolsAreAsked(string input, bool unembedded, bool unmapped, bool unembeddedPdfA)
    {
        var bytes = Built(input);

        var ua = Found(bytes, PdfConformance.PdfUA1);
        var pdfA = Found(bytes, PdfConformance.PdfA2B);

        Assert.Equal(unembedded, ua.Any(a => a.RuleId == Embedding));
        Assert.Equal(unmapped, ua.Any(a => a.RuleId == Mapping));
        Assert.Equal(unembeddedPdfA, pdfA.Any(a => a.RuleId == PdfAEmbedding));

        VeraPdf.EnsureAvailable();
        // veraPDF's CLI shim on CI mounts /tmp into its container, so the file must be there.
        var dir = !OperatingSystem.IsWindows() && Directory.Exists("/tmp") ? "/tmp" : Path.GetTempPath();
        var path = Path.Combine(dir, $"vellum-oracle-882b-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, bytes);
        try
        {
            var report = VeraPdf.Report(path, "ua1");
            Assert.Contains("profileName=\"PDF/UA-1 validation profile\"", report, StringComparison.Ordinal);
            Assert.Equal(unembedded, Failed(report, "7.21.4.1"));
            Assert.Equal(unmapped, Failed(report, "7.21.7"));

            report = VeraPdf.Report(path, "2b");
            Assert.Contains("profileName=\"PDF/A-2b validation profile\"", report, StringComparison.Ordinal);
            Assert.Equal(unembeddedPdfA, Failed(report, "6.2.11.4.1"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("page and appearance", "")]
    [InlineData("two appearances with the font written in shared resources", " in an appearance")]
    public void AFontGivesOneFinding(string input, string appearance)
    {
        var bytes = Built(input);

        var ua = Assert.Single(Found(bytes, PdfConformance.PdfUA1), a => a.RuleId == Embedding);
        var pdfA = Assert.Single(Found(bytes, PdfConformance.PdfA2B), a => a.RuleId == PdfAEmbedding);

        Assert.Equal(appearance.Length == 0 ? PageUaMessage("ZapfDingbats") : UaMessage("Helvetica", 1), ua.Message);
        Assert.Equal(
            appearance.Length == 0
                ? "The font /ZapfDingbats is not embedded; PDF/A requires every font to embed its font program."
                : PdfAMessage("Helvetica", 1),
            pdfA.Message);
    }

    [Theory]
    [InlineData("damaged Flate data")]
    [InlineData("unknown filter")]
    [InlineData("broken appearance dictionary")]
    [InlineData("damaged ToUnicode")]
    public void ADamagedAppearanceIsSkipped(string input)
    {
        var bytes = Built(input);

        var ua = Found(bytes, PdfConformance.PdfUA1);
        var pdfA = Found(bytes, PdfConformance.PdfA2B);

        Assert.Equal(UaMessage("ZapfDingbats", 2), Assert.Single(ua, a => a.RuleId == Embedding).Message);
        Assert.Equal(
            "A character code (0x34) used to render text with a simple font in the appearance of an annotation on "
            + "page 2 has no Unicode value: its glyph name is not in the Adobe Glyph List and the font has no "
            + "/ToUnicode entry that maps the code. PDF/UA-1 §7.21.7 requires every used character code to map to "
            + "a Unicode value. Add a /ToUnicode entry for the code to that font, or remove the PDF/UA-1 claim.",
            Assert.Single(ua, a => a.RuleId == Mapping).Message);
        Assert.Equal(PdfAMessage("ZapfDingbats", 2), Assert.Single(pdfA, a => a.RuleId == PdfAEmbedding).Message);
    }

    [Theory]
    [InlineData("annotation first listed at a generation that does not exist", true)]
    [InlineData("one annotation listed by two pages", true)]
    [InlineData("state first listed at a generation that does not exist", true)]
    [InlineData("broken font shown before an unembedded one", true)]
    [InlineData("appearance with no Font resources", false)]
    [InlineData("font in the rollover and down appearances only", false)]
    public void PreflightReadsTheNormalAppearance(string input, bool reported)
    {
        var bytes = Built(input);

        var ua = Found(bytes, PdfConformance.PdfUA1).Where(a => a.RuleId == Embedding).Select(a => a.Message);
        var pdfA = Found(bytes, PdfConformance.PdfA2B).Where(a => a.RuleId == PdfAEmbedding).Select(a => a.Message);

        Assert.Equal(reported ? [UaMessage("Helvetica", 1)] : [], ua);
        Assert.Equal(reported ? [PdfAMessage("Helvetica", 1)] : [], pdfA);
    }

    [Theory]
    [InlineData("damaged ToUnicode on a page", true, false)]
    [InlineData("damaged ToUnicode in an appearance", false, false)]
    [InlineData("damaged ToUnicode on a page before a finding", true, true)]
    public void ADamagedToUnicodeMap(string input, bool failed, bool finding)
    {
        var mapping = Found(Built(input), PdfConformance.PdfUA1)
            .Where(a => a.RuleId == Mapping)
            .Select(a => a.Message)
            .ToList();

        Assert.Equal((failed ? 1 : 0) + (finding ? 1 : 0), mapping.Count);
        Assert.Equal(failed, mapping.Any(m => m.StartsWith("Rule evaluation failed: ", StringComparison.Ordinal)));
        Assert.Equal(finding, mapping.Any(m => m.StartsWith("A character code (0x34)", StringComparison.Ordinal)));
    }

    private static string PageUaMessage(string font) =>
        $"The font /{font} is a non-embedded simple font drawn with a visible text rendering mode. "
        + "PDF/UA-1 §7.21.4.1 requires a simple font either to embed its font program "
        + "or to be used only with text rendering mode 3 (invisible text).";

    private static string UaMessage(string font, int page) =>
        $"The font /{font}, in the appearance of an annotation on page {page}, is a non-embedded simple font drawn "
        + "with a visible text rendering mode. PDF/UA-1 §7.21.4.1 requires a simple font either to embed its font "
        + "program or to be used only with text rendering mode 3 (invisible text). Embed the font used by that "
        + "appearance, or remove the PDF/UA-1 claim.";

    private static string PdfAMessage(string font, int page) =>
        $"The font /{font}, in the appearance of an annotation on page {page}, is not embedded; PDF/A requires every "
        + "font to embed its font program (ISO 19005-2, 6.2.11.4.1). Embed the font used by that appearance, or "
        + "remove the PDF/A claim.";

    private static List<PreflightAssertion> Found(byte[] bytes, PdfConformance level)
        => [.. PdfPreflight.Validate(bytes, level).Assertions];

    private static bool Failed(string report, string clause)
        => report.Contains($"clause=\"{clause}\" testNumber=\"1\" status=\"failed\"", StringComparison.Ordinal);

    private static byte[] Built(string input)
    {
        var file = new HandFile();
        switch (input)
        {
            case "page ZapfDingbats":
                file.Page(file.Add(ZapfDingbats), "4");
                break;
            case "page ZapfDingbats with ToUnicode":
                file.Page(Mapped(file), "4");
                break;
            case "appearance in mode 3":
                file.Page(annots: [file.Stamp(file.Add(Helvetica), "A", mode: 3)]);
                break;
            case "appearance in an embedded font":
                file.Page(annots: [file.Stamp(Embedded(file), "A")]);
                break;
            case "appearance ZapfDingbats with ToUnicode":
                file.Page(annots: [file.Stamp(Mapped(file), "4")]);
                break;
            case "stamp":
                file.Page(annots: [file.Stamp(file.Add(Helvetica), "A")]);
                break;
            case "page and appearance":
                var shared = file.Add(ZapfDingbats);
                file.Page(shared, "4", [file.Stamp(shared, "4")]);
                break;
            case "two appearances with the font written in shared resources":
                var resources = file.Add($"<< /Font << /F {Helvetica} >> >>");
                file.Page(annots: [file.StampWith(resources, "A"), file.StampWith(resources, "B")]);
                break;
            case "font in the resources and not shown":
                var two = file.Add($"<< /Font << /F {Embedded(file)} 0 R /G {file.Add(Helvetica)} 0 R >> >>");
                file.Page(annots: [file.StampWith(two, "A")]);
                break;
            case "damaged ToUnicode on a page":
                file.Page(DamagedMap(file), "A");
                break;
            case "damaged ToUnicode in an appearance":
                file.Page(annots: [file.Stamp(DamagedMap(file), "A")]);
                break;
            case "damaged ToUnicode on a page before a finding":
                file.Page(DamagedMap(file), "A");
                file.Page(file.Add(ZapfDingbats), "4");
                break;
            case "annotation first listed at a generation that does not exist":
                var stamp = file.Stamp(file.Add(Helvetica), "A");
                file.PageListing($"{stamp} 1 R {stamp} 0 R");
                break;
            case "one annotation listed by two pages":
                var listed = file.Stamp(file.Add(Helvetica), "A");
                file.Page(annots: [listed]);
                file.Page(annots: [listed]);
                break;
            case "state first listed at a generation that does not exist":
                var form = file.Form($"<< /Font << /F {file.Add(Helvetica)} 0 R >> >>", "A", 0);
                file.Page(annots:
                [
                    file.Add(
                        "<< /Type /Annot /Subtype /Stamp /Rect [10 10 100 40] /F 4 "
                        + $"/AP << /N << /Off {form} 1 R /On {form} 0 R >> >> >>"),
                ]);
                break;
            case "broken font shown before an unembedded one":
                var broken = file.Add("<< /Type /Font 5 /Subtype >>");
                var both = file.AddStream(
                    "/Type /XObject /Subtype /Form /BBox [0 0 90 30] "
                    + $"/Resources << /Font << /F {broken} 0 R /G {file.Add(Helvetica)} 0 R >> >>",
                    "BT /F 12 Tf 2 2 Td (A) Tj /G 12 Tf (A) Tj ET"u8.ToArray());
                file.Page(annots: [file.Annotation(both)]);
                break;
            case "appearance with no Font resources":
                file.Page(annots: [file.StampWith(file.Add("<< >>"), "A")]);
                break;
            case "font in the rollover and down appearances only":
                var normal = file.Form($"<< /Font << /F {Embedded(file)} 0 R >> >>", "A", 0);
                var other = file.Form($"<< /Font << /F {file.Add(Helvetica)} 0 R >> >>", "A", 0);
                file.Page(annots:
                [
                    file.Add(
                        "<< /Type /Annot /Subtype /Stamp /Rect [10 10 100 40] /F 4 "
                        + $"/AP << /N {normal} 0 R /R {other} 0 R /D {other} 0 R >> >>"),
                ]);
                break;
            default:
                Damaged(file, input);
                file.Page(annots: [file.Stamp(file.Add(ZapfDingbats), "4")]);
                break;
        }

        return file.ToBytes();
    }

    // A first page whose one stamp is damaged in the named way.
    private static void Damaged(HandFile file, string input)
    {
        switch (input)
        {
            case "broken appearance dictionary":
                file.Page(annots: [file.Annotation(file.Add("<< /Type /XObject 5 /Subtype >>"))]);
                break;
            case "damaged ToUnicode":
                file.Page(annots: [file.Stamp(DamagedMap(file), "A")]);
                break;
            default:
                var filter = input == "unknown filter" ? "/NoSuchFilter" : "/FlateDecode";
                var damaged = file.AddStream(
                    $"/Type /XObject /Subtype /Form /BBox [0 0 90 30] /Resources << /Font << /F {file.Add(Helvetica)} 0 R >> >> "
                    + $"/Filter {filter}",
                    "not compressed"u8.ToArray());
                file.Page(annots: [file.Annotation(damaged)]);
                break;
        }
    }

    // An embedded font whose ToUnicode map does not decode.
    private static int DamagedMap(HandFile file)
    {
        var map = file.AddStream("/Filter /FlateDecode", "not compressed"u8.ToArray());
        return Embedded(file, $" /ToUnicode {map} 0 R");
    }

    // ZapfDingbats with a ToUnicode map for the one code the files show, "4".
    private static int Mapped(HandFile file)
    {
        var map = file.AddStream(
            "",
            Encoding.ASCII.GetBytes(
                "/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CMapName /Adobe-Identity-UCS def "
                + "/CMapType 2 def 1 begincodespacerange <00> <FF> endcodespacerange 1 beginbfchar <34> <2714> "
                + "endbfchar endcmap CMapName currentdict /CMap defineresource pop end end"));
        return file.Add($"<< /Type /Font /Subtype /Type1 /BaseFont /ZapfDingbats /ToUnicode {map} 0 R >>");
    }

    private static int Embedded(HandFile file, string entries = "")
    {
        using var asset = typeof(OracleCorpus).Assembly.GetManifestResourceStream("DejaVuSans.ttf")!;
        using var program = new MemoryStream();
        asset.CopyTo(program);
        var fontFile = file.AddStream(
            string.Create(CultureInfo.InvariantCulture, $"/Length1 {program.Length}"), program.ToArray());
        var descriptor = file.Add(
            "<< /Type /FontDescriptor /FontName /DejaVuSans /Flags 32 /FontBBox [-1021 -463 1793 1232] "
            + $"/ItalicAngle 0 /Ascent 928 /Descent -236 /CapHeight 928 /StemV 80 /FontFile2 {fontFile} 0 R >>");
        return file.Add(
            "<< /Type /Font /Subtype /TrueType /BaseFont /DejaVuSans /Encoding /WinAnsiEncoding "
            + $"/FirstChar 65 /LastChar 65 /Widths [684] /FontDescriptor {descriptor} 0 R{entries} >>");
    }

    // Objects 1 and 2 are the catalog and the page tree; the rest are numbered as they are added.
    internal sealed class HandFile
    {
        private readonly List<byte[]> _objects = [[], []];
        private readonly List<int> _pages = [];

        public int Add(string body) => AddBytes(Encoding.Latin1.GetBytes(body));

        public int AddStream(string entries, byte[] data)
        {
            byte[] head = Encoding.Latin1.GetBytes($"<< {entries} /Length {data.Length} >>\nstream\n");
            return AddBytes([.. head, .. data, .. "\nendstream"u8]);
        }

        public int Stamp(int font, string text, int mode = 0)
            => Annotation(Form($"<< /Font << /F {font} 0 R >> >>", text, mode));

        public int StampWith(int resources, string text) => Annotation(Form($"{resources} 0 R", text, 0));

        public int Annotation(int appearance, int flags = 4) => Add(
            $"<< /Type /Annot /Subtype /Stamp /Rect [10 10 100 40] /F {flags} /AP << /N {appearance} 0 R >> >>");

        public void Page(int? font = null, string? text = null, int[]? annots = null)
        {
            var entries = "";
            if (font is { } number)
            {
                var content = AddStream("", Encoding.ASCII.GetBytes($"BT /F 12 Tf 100 500 Td ({text}) Tj ET"));
                entries = $" /Resources << /Font << /F {number} 0 R >> >> /Contents {content} 0 R";
            }

            if (annots is not null)
                entries += $" /Annots [{string.Join(' ', annots.Select(a => $"{a} 0 R"))}]";
            _pages.Add(Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792]{entries} >>"));
        }

        public void PageShowing(
            int? font, string operators, int[]? annots = null, int? form = null, string fonts = "",
            string resources = "")
        {
            var draw = form is null ? "" : " /X Do";
            var text = font is null ? "" : $"BT /F 12 Tf 100 500 Td {operators} ET";
            var content = AddStream("", Encoding.ASCII.GetBytes(text + draw));
            var selected = font is null ? "" : $" /Font << /F {font} 0 R {fonts} >>";
            var xObjects = form is null ? "" : $" /XObject << /X {form} 0 R >>";
            var listed = annots is null ? "" : $" /Annots [{string.Join(' ', annots.Select(a => $"{a} 0 R"))}]";
            _pages.Add(Add(
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] "
                + $"/Resources <<{selected}{xObjects} {resources} >> /Contents {content} 0 R{listed} >>"));
        }

        public void PageShowingWith(string resources, string operators)
        {
            var content = AddStream("", Encoding.ASCII.GetBytes(operators));
            _pages.Add(Add(
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] "
                + $"/Resources {resources} /Contents {content} 0 R >>"));
        }

        public void PageWithContents(int font, int[] contents) => _pages.Add(Add(
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] "
            + $"/Resources << /Font << /F {font} 0 R >> >> "
            + $"/Contents [{string.Join(' ', contents.Select(c => $"{c} 0 R"))}] >>"));

        public void PageListing(string annots)
            => _pages.Add(Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Annots [{annots}] >>"));

        public byte[] ToBytes()
        {
            _objects[0] = "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray();
            _objects[1] = Encoding.Latin1.GetBytes(
                $"<< /Type /Pages /Kids [{string.Join(' ', _pages.Select(p => $"{p} 0 R"))}] /Count {_pages.Count} >>");

            using var ms = new MemoryStream();
            void Write(string s) => ms.Write(Encoding.Latin1.GetBytes(s));
            Write("%PDF-1.7\n%\u00E2\u00E3\u00CF\u00D3\n");
            var offsets = new List<long>();
            for (var i = 0; i < _objects.Count; i++)
            {
                offsets.Add(ms.Position);
                Write($"{i + 1} 0 obj\n");
                ms.Write(_objects[i]);
                Write("\nendobj\n");
            }

            var xref = ms.Position;
            Write($"xref\n0 {_objects.Count + 1}\n0000000000 65535 f \n");
            foreach (var offset in offsets)
                Write(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Write($"trailer\n<< /Size {_objects.Count + 1} /Root 1 0 R /ID [<00> <00>] >>\nstartxref\n{xref}\n%%EOF\n");
            return ms.ToArray();
        }

        public int Form(string resources, string text, int mode) => AddStream(
            $"/Type /XObject /Subtype /Form /BBox [0 0 90 30] /Resources {resources}",
            Encoding.ASCII.GetBytes($"BT {mode} Tr /F 12 Tf 2 2 Td ({text}) Tj ET"));

        private int AddBytes(byte[] body)
        {
            _objects.Add(body);
            return _objects.Count;
        }
    }
}
