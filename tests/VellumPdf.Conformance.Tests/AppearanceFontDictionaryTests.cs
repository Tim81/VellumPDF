// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Conformance.Rules.Fonts;
using VellumPdf.Conformance.Tests.Oracle;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Forms;
using HandFile = VellumPdf.Conformance.Tests.AppearanceFontInputTests.HandFile;

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// The nine rules that judge a font dictionary also judge a font that only an annotation appearance
/// shows (#952). One violating font per rule, on hand-built files.
/// </summary>
[Collection("veraPDF")]
public sealed class AppearanceFontDictionaryTests
{
    public static TheoryData<string> Fonts =>
    [
        "no Type",
        "Identity with no ToUnicode",
        "CIDSystemInfo",
        "CMap name",
        "no CIDToGIDMap",
        "CIDSet",
        "CharSet",
        "MacExpertEncoding",
        "symbolic with Encoding",
    ];

    [Theory]
    [MemberData(nameof(Fonts))]
    public void AFontOfAnAppearanceIsJudgedAsAPageFontIs(string font)
    {
        var rule = Rule(font);
        var onPage = Built(font, (file, number) => file.Page(number, "AA"));
        var inStamp = Built(font, (file, number) => file.Page(annots: [file.Stamp(number, "AA")]));

        var page = Assert.Single(Found(onPage, rule.Level), a => a.RuleId == rule.Id);
        var appearance = Assert.Single(Found(inStamp, rule.Level), a => a.RuleId == rule.Id);

        Assert.Equal(page.Message + Suffix(1, appearance.Clause), appearance.Message);
        Assert.True(VeraPdfFails(inStamp, rule));
    }

    [Theory]
    [MemberData(nameof(Fonts))]
    public void AHiddenAnnotationIsRead(string font)
    {
        var rule = Rule(font);
        var bytes = Built(font, (file, number) => file.Page(annots:
        [
            file.Annotation(file.Form($"<< /Font << /F {number} 0 R >> >>", "AA", 0), flags: 2),
        ]));

        Assert.Single(Found(bytes, rule.Level), a => a.RuleId == rule.Id);
        Assert.True(VeraPdfFails(bytes, rule));
    }

    // Preflight judges an appearance font where a glyph is referenced. veraPDF also judges one selected
    // for an empty string (D13); its mapping rule asks each glyph, so it has nothing to ask there.
    [Theory]
    [MemberData(nameof(Fonts))]
    public void AFontSelectedForAnEmptyStringIsNotJudged(string font)
    {
        var rule = Rule(font);
        var bytes = Built(font, (file, number) => file.Page(annots: [file.Stamp(number, "")]));

        Assert.DoesNotContain(Found(bytes, rule.Level), a => a.RuleId == rule.Id);
        Assert.Equal(font != "Identity with no ToUnicode", VeraPdfFails(bytes, rule));
    }

    // Rendering mode 3 shows glyphs, so the font is referenced.
    [Theory]
    [MemberData(nameof(Fonts))]
    public void AFontShownInModeThreeIsJudged(string font)
    {
        var rule = Rule(font);
        var bytes = Built(font, (file, number) => file.Page(annots: [file.Stamp(number, "AA", mode: 3)]));

        Assert.Single(Found(bytes, rule.Level), a => a.RuleId == rule.Id);
        Assert.True(VeraPdfFails(bytes, rule));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2U)]
    [InlineData(PdfConformance.PdfUA1)]
    public void AConformingFontOfAnAppearanceGetsNoFinding(PdfConformance level)
    {
        var file = new HandFile();
        var program = Program(file);
        var font = TrueType(file, program, flags: 32, "/WinAnsiEncoding");
        file.Page(annots: [file.Stamp(font, "A")]);

        Assert.DoesNotContain(Found(file.ToBytes(), level), a => a.Message.Contains(InAppearance, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Fonts))]
    public void AFontOnAPageAndInAnAppearanceGivesOneFindingWithNoPageNamed(string font)
    {
        var rule = Rule(font);
        var bytes = Built(font, (file, number) => file.Page(number, "AA", [file.Stamp(number, "AA")]));

        var finding = Assert.Single(Found(bytes, rule.Level), a => a.RuleId == rule.Id);

        Assert.DoesNotContain(InAppearance, finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFindingNamesTheFirstPageThatShowsTheFont()
    {
        var bytes = Built("symbolic with Encoding", (file, number) =>
        {
            file.Page();
            file.Page(annots: [file.Stamp(number, "A")]);
            file.Page(annots: [file.Stamp(number, "A")]);
        });

        var finding = Assert.Single(Found(bytes, PdfConformance.PdfUA1), a => a.RuleId == "ISO14289-1:7.21.6-3");

        Assert.Equal(
            "The symbolic TrueType font /DejaVuSans carries an /Encoding entry. PDF/UA-1 §7.21.6 requires symbolic "
            + "TrueType fonts to have no /Encoding entry in their font dictionary. The font is used in the "
            + "appearance of an annotation on page 2 (ISO 14289-1:2014, 7.21.6). Change that font, or remove the "
            + "conformance claim.",
            finding.Message);
    }

    // The font program of the first stamp does not decode. The rule goes on to the next font.
    [Fact]
    public void ADamagedAppearanceFontDoesNotEndTheRule()
    {
        var file = new HandFile();
        var program = file.AddStream("/Filter /FlateDecode /Length1 4", "not compressed"u8.ToArray());
        var damaged = Type1(file, program, "/a");
        var good = Built(file, "CharSet");
        file.Page(annots: [file.Stamp(damaged, "A"), file.Stamp(good, "A")]);

        var finding = Assert.Single(
            Found(file.ToBytes(), PdfConformance.PdfUA1), a => a.RuleId == "ISO14289-1:7.21.4.2-1");

        Assert.EndsWith(Suffix(1, finding.Clause), finding.Message, StringComparison.Ordinal);
    }

    // The rollover and down appearances are not read (#450). The expectation for veraPDF is what
    // veraPDF 1.30.4 answers on this file.
    [Theory]
    [InlineData("R")]
    [InlineData("D")]
    public void ARolloverOrDownAppearanceIsNotRead(string key)
    {
        var rule = Rule("symbolic with Encoding");
        var bytes = Built("symbolic with Encoding", (file, number) =>
        {
            var normal = file.Form("<< >>", "", 0);
            var other = file.Form($"<< /Font << /F {number} 0 R >> >>", "A", 0);
            file.Page(annots:
            [
                file.Add(
                    "<< /Type /Annot /Subtype /Stamp /Rect [10 10 100 40] /F 4 "
                    + $"/AP << /N {normal} 0 R /{key} {other} 0 R >> >>"),
            ]);
        });

        Assert.DoesNotContain(Found(bytes, rule.Level), a => a.RuleId == rule.Id);
        Assert.True(VeraPdfFails(bytes, rule));
    }

    // The library writes its field appearances in Standard 14 fonts and, with no claim, ZapfDingbats.
    public static TheoryData<string, PdfConformance, PdfConformance> SavedFields
    {
        get
        {
            var data = new TheoryData<string, PdfConformance, PdfConformance>();
            string[] fields =
            [
                "text", "multiline text", "empty text", "check box on", "check box off", "radio group",
                "combo box", "list box", "push button",
            ];
            PdfConformance[] levels =
                [PdfConformance.PdfA2b, PdfConformance.PdfA2u, PdfConformance.PdfA2a, PdfConformance.PdfUA1];
            foreach (var field in fields)
            {
                foreach (var level in levels)
                {
                    data.Add(field, level, level);
                    data.Add(field, PdfConformance.None, level);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(SavedFields))]
    public void AFieldThisLibraryWritesGetsNoFindingForItsFontDictionaries(
        string field, PdfConformance claim, PdfConformance validated)
    {
        var found = Found(Saved(field, claim), validated);

        Assert.DoesNotContain(found, a => a.Message.Contains(InAppearance, StringComparison.Ordinal));
        Assert.DoesNotContain(found, a => a.Message.StartsWith("Rule evaluation failed", StringComparison.Ordinal));
    }

    private const string InAppearance = "The font is used in the appearance of an annotation";

    private static string Suffix(int page, string clause) => string.Create(
        CultureInfo.InvariantCulture,
        $" {InAppearance} on page {page} ({clause}). Change that font, or remove the conformance claim.");

    private static (PdfConformance Level, string Id, string Clause, int Test) Rule(string font) => font switch
    {
        "no Type" => (PdfConformance.PdfA2b, "ISO19005-2:6.2.11.2-type", "6.2.11.2", 1),
        "Identity with no ToUnicode" => (PdfConformance.PdfA2u, "ISO19005-2:6.2.11.7.2-tounicode", "6.2.11.7.2", 1),
        "CIDSystemInfo" => (PdfConformance.PdfUA1, "ISO14289-1:7.21.3.1-1", "7.21.3.1", 1),
        "CMap name" => (PdfConformance.PdfUA1, "ISO14289-1:7.21.3.3-1", "7.21.3.3", 1),
        "no CIDToGIDMap" => (PdfConformance.PdfUA1, "ISO14289-1:7.21.3.2-1", "7.21.3.2", 1),
        "CIDSet" => (PdfConformance.PdfUA1, "ISO14289-1:7.21.4.2-2", "7.21.4.2", 2),
        "CharSet" => (PdfConformance.PdfUA1, "ISO14289-1:7.21.4.2-1", "7.21.4.2", 1),
        "MacExpertEncoding" => (PdfConformance.PdfUA1, "ISO14289-1:7.21.6-2", "7.21.6", 2),
        _ => (PdfConformance.PdfUA1, "ISO14289-1:7.21.6-3", "7.21.6", 3),
    };

    private static byte[] Built(string font, Action<HandFile, int> place)
    {
        var file = new HandFile();
        place(file, Built(file, font));
        return file.ToBytes();
    }

    // Adds the font that breaks one rule and gives its object number.
    private static int Built(HandFile file, string font)
    {
        switch (font)
        {
            case "no Type":
                return file.Add("<< /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
            case "Identity with no ToUnicode":
                return Type0(file, "/Identity-H", CidFont(file, "DejaVuSans", Program(file), "/CIDToGIDMap /Identity"));
            case "CIDSystemInfo":
                var map = file.AddStream(
                    "/Type /CMap /CMapName /Foo-H "
                    + "/CIDSystemInfo << /Registry (Adobe) /Ordering (Japan1) /Supplement 0 >>",
                    Encoding.ASCII.GetBytes(
                        "/CIDInit /ProcSet findresource begin 12 dict begin begincmap "
                        + "/CIDSystemInfo 3 dict dup begin /Registry (Adobe) def /Ordering (Japan1) def "
                        + "/Supplement 0 def end def /CMapName /Foo-H def /WMode 0 def "
                        + "1 begincodespacerange <0000> <FFFF> endcodespacerange "
                        + "1 begincidrange <0000> <FFFF> 0 endcidrange endcmap "
                        + "CMapName currentdict /CMap defineresource pop end end"));
                return Type0(file, $"{map} 0 R", CidFont(file, "DejaVuSans", Program(file), "/CIDToGIDMap /Identity"));
            case "CMap name":
                return Type0(file, "/Foo-H", CidFont(file, "DejaVuSans", Program(file), "/CIDToGIDMap /Identity"));
            case "no CIDToGIDMap":
                return Type0(file, "/Identity-H", CidFont(file, "DejaVuSans", Program(file), ""));
            case "CIDSet":
                var set = file.AddStream("", [0x80]);
                return Type0(
                    file,
                    "/Identity-H",
                    CidFont(file, "AAAAAA+DejaVuSans", Program(file), "/CIDToGIDMap /Identity", $"/CIDSet {set} 0 R"));
            case "CharSet":
                var (bytes, length1, length2, length3) = Type1FontAsset.ToFontFile();
                var program = file.AddStream(
                    string.Create(
                        CultureInfo.InvariantCulture, $"/Length1 {length1} /Length2 {length2} /Length3 {length3}"),
                    bytes);
                var names = Type1Glyphs.TryEnumerate(bytes, length1)!.Where(n => n != "u1047F");
                return Type1(file, program, string.Concat(names.Select(n => "/" + n)));
            case "MacExpertEncoding":
                return TrueType(file, Program(file), flags: 32, "/MacExpertEncoding");
            default:
                return TrueType(file, Program(file), flags: 4, "/WinAnsiEncoding");
        }
    }

    private static int Program(HandFile file)
    {
        using var asset = typeof(OracleCorpus).Assembly.GetManifestResourceStream("DejaVuSans.ttf")!;
        using var program = new MemoryStream();
        asset.CopyTo(program);
        return file.AddStream(
            string.Create(CultureInfo.InvariantCulture, $"/Length1 {program.Length}"), program.ToArray());
    }

    private static int Descriptor(HandFile file, string name, int flags, string entries) => file.Add(
        string.Create(
            CultureInfo.InvariantCulture,
            $"<< /Type /FontDescriptor /FontName /{name} /Flags {flags} /FontBBox [-1021 -463 1793 1232] ")
        + $"/ItalicAngle 0 /Ascent 928 /Descent -236 /CapHeight 928 /StemV 80 {entries} >>");

    private static int TrueType(HandFile file, int program, int flags, string encoding)
    {
        var descriptor = Descriptor(file, "DejaVuSans", flags, $"/FontFile2 {program} 0 R");
        return file.Add(
            $"<< /Type /Font /Subtype /TrueType /BaseFont /DejaVuSans /Encoding {encoding} "
            + $"/FirstChar 65 /LastChar 65 /Widths [684] /FontDescriptor {descriptor} 0 R >>");
    }

    private static int Type1(HandFile file, int program, string charSet)
    {
        var descriptor = Descriptor(
            file, "AAAAAA+NotoSansShavian", 4, $"/CharSet ({charSet}) /FontFile {program} 0 R");
        return file.Add(
            "<< /Type /Font /Subtype /Type1 /BaseFont /AAAAAA+NotoSansShavian "
            + $"/FirstChar 65 /LastChar 65 /Widths [0] /FontDescriptor {descriptor} 0 R >>");
    }

    private static int CidFont(
        HandFile file, string name, int program, string entries, string descriptorEntries = "")
    {
        var descriptor = Descriptor(file, name, 4, $"/FontFile2 {program} 0 R {descriptorEntries}");
        return file.Add(
            $"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /{name} "
            + "/CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> "
            + $"/FontDescriptor {descriptor} 0 R {entries} >>");
    }

    private static int Type0(HandFile file, string encoding, int cidFont) => file.Add(
        $"<< /Type /Font /Subtype /Type0 /BaseFont /DejaVuSans /Encoding {encoding} "
        + $"/DescendantFonts [{cidFont} 0 R] >>");

    private static byte[] Saved(string field, PdfConformance claim)
    {
        using var d = new PdfDocument { Tagged = true, Language = "en-US", Conformance = claim };
        d.Info.Title = "Field fonts";
        var page = d.AddPage();
        var box = new PdfRectangle(100, 600, 300, 620);
        var options = new FormFieldOptions { Description = "Name" };
        string[] exports = [];
        switch (field)
        {
            case "text":
                d.AddTextField(page, "f", box, "v", options);
                break;
            case "multiline text":
                d.AddTextField(
                    page, "f", box, "v\nw", new FormFieldOptions { Description = "Name", Multiline = true });
                break;
            case "empty text":
                d.AddTextField(page, "f", box, "", options);
                break;
            case "check box on":
                d.AddCheckBox(page, "f", box, checkedState: true, options: options);
                break;
            case "check box off":
                d.AddCheckBox(page, "f", box, options: options);
                break;
            case "radio group":
                exports = ["a", "b"];
                d.AddRadioButtonGroup(
                    "f",
                    [new RadioOption(page, box, "a"), new RadioOption(page, new(100, 540, 300, 560), "b")],
                    "a",
                    options);
                break;
            case "combo box":
                d.AddChoiceField(page, "f", box, ["a", "b"], "a", fieldOptions: options);
                break;
            case "list box":
                d.AddChoiceField(page, "f", box, ["a", "b"], "a", combo: false, fieldOptions: options);
                break;
            default:
                d.AddPushButton(page, "f", box, "Go", options);
                break;
        }

        if (exports.Length == 0)
        {
            var form = new PdfStructElem("Form");
            form.AddFormFieldReference("f");
            d.RegisterStructElem(form);
        }

        foreach (var export in exports)
        {
            var form = new PdfStructElem("Form");
            form.AddFormFieldReference("f", export);
            d.RegisterStructElem(form);
        }

        using var ms = new MemoryStream();
        d.Save(ms);
        return ms.ToArray();
    }

    private static List<PreflightAssertion> Found(byte[] bytes, PdfConformance level)
        => [.. PdfPreflight.Validate(bytes, level).Assertions];

    private static bool VeraPdfFails(byte[] bytes, (PdfConformance Level, string Id, string Clause, int Test) rule)
    {
        var (profile, name) = rule.Level switch
        {
            PdfConformance.PdfA2b => ("2b", "PDF/A-2b validation profile"),
            PdfConformance.PdfA2u => ("2u", "PDF/A-2u validation profile"),
            _ => ("ua1", "PDF/UA-1 validation profile"),
        };

        VeraPdf.EnsureAvailable();
        // veraPDF's CLI shim on CI mounts /tmp into its container, so the file must be there.
        var dir = !OperatingSystem.IsWindows() && Directory.Exists("/tmp") ? "/tmp" : Path.GetTempPath();
        var path = Path.Combine(dir, $"vellum-oracle-952-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, bytes);
        try
        {
            var report = VeraPdf.Report(path, profile);
            Assert.Contains($"profileName=\"{name}\"", report, StringComparison.Ordinal);
            return report.Contains(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"clause=\"{rule.Clause}\" testNumber=\"{rule.Test}\" status=\"failed\""),
                StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
