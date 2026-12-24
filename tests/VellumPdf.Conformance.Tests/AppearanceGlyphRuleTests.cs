// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using DictionaryTests = VellumPdf.Conformance.Tests.AppearanceFontDictionaryTests;
using HandFile = VellumPdf.Conformance.Tests.AppearanceFontInputTests.HandFile;

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// The glyph and CMap rules also read the text of normal annotation appearances, and 6.2.11.8 judges a
/// .notdef reference in text rendering mode 3 (#952). One violating input per finding.
/// </summary>
[Collection("veraPDF")]
public sealed class AppearanceGlyphRuleTests
{
    // Two-byte codes as the body of a literal string: glyph 36 is "A" in DejaVu Sans, 684 wide.
    private const string LetterA = @"\000\044";
    private const string NotDefined = @"\000\000";
    private const string BeyondTheFont = @"\377\377";

    public static TheoryData<string> Defects =>
    [
        "notdef",
        "glyph missing",
        "glyph width",
        "CID above 65535",
        "CMap WMode",
        "CMap usecmap",
        "UA glyph missing",
        "UA glyph width",
        "UA notdef",
        "UA ToUnicode",
    ];

    [Theory]
    [MemberData(nameof(Defects))]
    public void TextOfAnAppearanceIsJudgedAsPageTextIs(string defect)
    {
        var (rule, text) = Rule(defect);
        var onPage = Built(defect, (file, font) => file.Page(font, text));
        var inStamp = Built(defect, (file, font) => file.Page(annots: [file.Stamp(font, text)]));

        var page = Assert.Single(DictionaryTests.Found(onPage, rule.Level), a => a.RuleId == rule.Id);
        var appearance = Assert.Single(DictionaryTests.Found(inStamp, rule.Level), a => a.RuleId == rule.Id);

        var cmapRule = defect.StartsWith("CMap", StringComparison.Ordinal);
        var what = cmapRule ? "The font is used" : "The text is";
        var change = cmapRule ? "that font" : "that appearance or its font";
        Assert.Equal(
            page.Message + string.Create(
                CultureInfo.InvariantCulture,
                $" {what} in the appearance of an annotation on page 1 ({appearance.Clause}). "
                + $"Change {change}, or remove the conformance claim."),
            appearance.Message);
        Assert.True(DictionaryTests.VeraPdfFails(inStamp, rule));
    }

    [Theory]
    [MemberData(nameof(Defects))]
    public void AHiddenAnnotationIsRead(string defect)
    {
        var (rule, text) = Rule(defect);
        var bytes = Built(defect, (file, font) => file.Page(annots:
        [
            file.Annotation(file.Form($"<< /Font << /F {font} 0 R >> >>", text, 0), flags: 2),
        ]));

        Assert.Single(DictionaryTests.Found(bytes, rule.Level), a => a.RuleId == rule.Id);
        Assert.True(DictionaryTests.VeraPdfFails(bytes, rule));
    }

    [Theory]
    [MemberData(nameof(Defects))]
    public void AnEmptyStringInAnAppearanceGetsNoFinding(string defect)
    {
        var (rule, _) = Rule(defect);
        var bytes = Built(defect, (file, font) => file.Page(annots: [file.Stamp(font, "")]));

        Assert.DoesNotContain(DictionaryTests.Found(bytes, rule.Level), a => a.RuleId == rule.Id);

        // An empty string has no glyph for veraPDF to judge. What veraPDF does for the CMap objects,
        // which belong to the font, is not known, so it is not asked there.
        if (rule.Clause is not ("6.1.13" or "6.2.11.3.3"))
            Assert.False(DictionaryTests.VeraPdfFails(bytes, rule));
    }

    // A glyph that is not rendered is not judged for presence or width. A .notdef reference and the
    // checks of a font's CMaps have no rendering condition.
    // Not asked here: whether veraPDF reports 6.2.11.8 in mode 3 for a CID outside a CIDToGIDMap or a
    // charset, and for a glyph index past the last glyph of an Identity-mapped TrueType program.
    [Theory]
    [InlineData("notdef", true)]
    [InlineData("glyph missing", false)]
    [InlineData("glyph width", false)]
    [InlineData("CID above 65535", true)]
    [InlineData("CMap WMode", true)]
    [InlineData("CMap usecmap", true)]
    [InlineData("UA glyph missing", false)]
    [InlineData("UA glyph width", false)]
    [InlineData("UA notdef", true)]
    [InlineData("UA ToUnicode", true)]
    public void TextInModeThreeIsJudgedOnlyWhereTheClauseAsks(string defect, bool reported)
    {
        var (rule, text) = Rule(defect);
        var inStamp = Built(defect, (file, font) => file.Page(annots: [file.Stamp(font, text, mode: 3)]));
        var onPage = Built(defect, (file, font) => file.PageShowing(font, $"3 Tr ({text}) Tj"));

        foreach (var bytes in new[] { inStamp, onPage })
        {
            Assert.Equal(reported, DictionaryTests.Found(bytes, rule.Level).Any(a => a.RuleId == rule.Id));
            Assert.Equal(reported, DictionaryTests.VeraPdfFails(bytes, rule));
        }
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2B)]
    [InlineData(PdfConformance.PdfUA1)]
    public void AConformingAppearanceGetsNoGlyphFinding(PdfConformance level)
    {
        var bytes = Built("conforming", (file, font) => file.Page(annots: [file.Stamp(font, LetterA)]));

        Assert.DoesNotContain(
            DictionaryTests.Found(bytes, level), a => a.Message.Contains("in the appearance", StringComparison.Ordinal));
    }

    // The operators of an appearance or a page, with a width that differs from the program's.
    [Theory]
    [InlineData("3 Tr BT /F 12 Tf <0024> Tj ET", false)]
    [InlineData("BT /F 12 Tf 3 Tr <0024> Tj ET BT <0024> Tj ET", false)]
    [InlineData("q 3 Tr BT /F 12 Tf <0024> Tj ET Q BT /F 12 Tf <0024> Tj ET", true)]
    [InlineData("3 Tr q 0 Tr Q BT /F 12 Tf <0024> Tj ET", false)]
    [InlineData("BI /W 1 /H 1 /CS /G /BPC 8 ID x EI BT /F 12 Tf <0024> Tj ET", true)]
    public void TheRenderingModeInForceAtAShowIsTheOneJudged(string operators, bool reported)
    {
        var inStamp = Built("glyph width", (file, font) => file.Page(annots: [file.Annotation(Appearance(
            file, $"<< /Font << /F {font} 0 R >> >>", operators))]));
        var onPage = Built("glyph width", (file, font) => file.PageWithContents(
            font, [file.AddStream("", Encoding.ASCII.GetBytes(operators))]));

        var rule = Rule("glyph width").Rule;
        foreach (var bytes in new[] { inStamp, onPage })
        {
            Assert.Equal(reported, DictionaryTests.Found(bytes, rule.Level).Any(a => a.RuleId == rule.Id));
            Assert.Equal(reported, DictionaryTests.VeraPdfFails(bytes, rule));
        }
    }

    // One of /F and /G is sound and the other has a width that differs; /G is current only between
    // q and Q, so the text after Q is shown with /F.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFontRestoredByQIsTheFontJudged(bool restoredIsWrong)
    {
        const string operators = "BT /F 12 Tf ET q BT /G 12 Tf ET Q BT <0024> Tj ET";
        string Fonts(HandFile file, int sound)
        {
            var wrong = Font(file, "glyph width");
            var (f, g) = restoredIsWrong ? (wrong, sound) : (sound, wrong);
            return $"<< /Font << /F {f} 0 R /G {g} 0 R >> >>";
        }

        var inStamp = Built("conforming", (file, sound) => file.Page(
            annots: [file.Annotation(Appearance(file, Fonts(file, sound), operators))]));
        var onPage = Built("conforming", (file, sound) => file.PageShowingWith(
            Fonts(file, sound), operators));

        var rule = Rule("glyph width").Rule;
        foreach (var bytes in new[] { inStamp, onPage })
        {
            Assert.Equal(restoredIsWrong, DictionaryTests.Found(bytes, rule.Level).Any(a => a.RuleId == rule.Id));
            Assert.Equal(restoredIsWrong, DictionaryTests.VeraPdfFails(bytes, rule));
        }
    }

    [Fact]
    public void ASecondNotdefReferenceOfAFontGetsNoOtherFinding()
    {
        var bytes = Built("glyph width", (file, font) => file.Page(annots:
            [file.Stamp(font, NotDefined + NotDefined)]));

        var glyphFindings = DictionaryTests.Found(bytes, PdfConformance.PdfA2B)
            .Where(a => a.RuleId.StartsWith("ISO19005-2:6.2.11.", StringComparison.Ordinal))
            .Select(a => a.RuleId);

        Assert.Equal(["ISO19005-2:6.2.11.8-notdef"], glyphFindings);
    }

    [Theory]
    [InlineData("CFF", 0, true)]
    [InlineData("CFF", 3, false)]
    [InlineData("simple TrueType", 0, true)]
    [InlineData("simple TrueType", 3, false)]
    public void AWidthIsNotJudgedInModeThree(string kind, int mode, bool reported)
    {
        var file = new HandFile();
        int font;
        string text;
        if (kind == "CFF")
        {
            font = CffType0(file, CffWidthsTests.BuildSynthCff(withFontMatrix: false), "/W [1 [500]]");
            text = @"\000\001";
        }
        else
        {
            var descriptor = file.Add(
                "<< /Type /FontDescriptor /FontName /DejaVuSans /Flags 32 /FontBBox [-1021 -463 1793 1232] "
                + "/ItalicAngle 0 /Ascent 928 /Descent -236 /CapHeight 928 /StemV 80 "
                + $"/FontFile2 {DictionaryTests.Program(file)} 0 R >>");
            font = file.Add(
                "<< /Type /Font /Subtype /TrueType /BaseFont /DejaVuSans /Encoding /WinAnsiEncoding "
                + $"/FirstChar 65 /LastChar 65 /Widths [100] /FontDescriptor {descriptor} 0 R >>");
            text = "A";
        }

        file.Page(annots: [file.Stamp(font, text, mode)]);

        Assert.Equal(
            reported,
            DictionaryTests.Found(file.ToBytes(), PdfConformance.PdfA2B)
                .Any(a => a.RuleId == "ISO19005-2:6.2.11.5-glyph-width"));
    }

    // The charset of the program maps CID 1200 to its glyph 1, which is 1000 wide.
    [Theory]
    [InlineData(@"\004\260", "/W [1200 [1000]]", null)]
    [InlineData(@"\004\260", "/W [1200 [500]]", "ISO19005-2:6.2.11.5-glyph-width")]
    [InlineData(@"\000\005", "/W [5 [1000]]", "ISO19005-2:6.2.11.8-notdef")]
    public void ACidOfACidKeyedProgramGoesThroughItsCharset(string text, string widths, string? expected)
    {
        foreach (var onPage in new[] { true, false })
        {
            var file = new HandFile();
            var font = CffType0(file, CidKeyedCff(), widths);
            if (onPage)
                file.Page(font, text);
            else
                file.Page(annots: [file.Stamp(font, text)]);

            var glyphFindings = DictionaryTests.Found(file.ToBytes(), PdfConformance.PdfA2B)
                .Where(a => a.RuleId.StartsWith("ISO19005-2:6.2.11.4.1", StringComparison.Ordinal)
                    || a.RuleId.StartsWith("ISO19005-2:6.2.11.5", StringComparison.Ordinal)
                    || a.RuleId.StartsWith("ISO19005-2:6.2.11.8", StringComparison.Ordinal))
                .Select(a => a.RuleId);

            string[] wanted = expected is null ? [] : [expected];
            Assert.Equal(wanted, glyphFindings);
            // veraPDF is not asked about .notdef for CID 5: it does not see glyph 0 in an OpenType
            // CFF font (docs/conformance-v2.4.md).
            foreach (var defect in new[] { "glyph width", "notdef" })
            {
                var rule = Rule(defect).Rule;
                if (expected is null || expected == rule.Id && defect == "glyph width")
                    Assert.Equal(expected is not null, DictionaryTests.VeraPdfFails(file.ToBytes(), rule));
            }
        }
    }

    // /F holds a font program that does not decode, /G a sound program and a .notdef reference.
    [Fact]
    public void AFontThatCannotBeReadDoesNotEndTheCheckOfItsStream()
    {
        var file = new HandFile();
        var damaged = DictionaryTests.CidFont(
            file, "DejaVuSans", file.AddStream("/Filter /NoSuchFilter", [1, 2, 3, 4]), "/CIDToGIDMap /Identity");
        var unreadable = DictionaryTests.Type0(file, "/Identity-H", damaged);
        var sound = Font(file, "notdef");
        var resources = file.Add($"<< /Font << /F {unreadable} 0 R /G {sound} 0 R >> >>");
        file.Page(annots: [file.StampWith(resources, LetterA + ") Tj /G 12 Tf (" + NotDefined)]);

        Assert.Single(
            DictionaryTests.Found(file.ToBytes(), PdfConformance.PdfA2B),
            a => a.RuleId == "ISO19005-2:6.2.11.8-notdef");
    }

    [Fact]
    public void AFaultOnAPageAndInAnAppearanceGivesOneFinding()
    {
        var bytes = Built("glyph width", (file, font) => file.Page(font, LetterA, [file.Stamp(font, LetterA)]));

        var finding = Assert.Single(
            DictionaryTests.Found(bytes, PdfConformance.PdfA2B), a => a.RuleId == "ISO19005-2:6.2.11.5-glyph-width");

        Assert.DoesNotContain("in the appearance", finding.Message, StringComparison.Ordinal);
    }

    private static int Appearance(HandFile file, string resources, string operators) => file.AddStream(
        $"/Type /XObject /Subtype /Form /BBox [0 0 90 30] /Resources {resources}",
        Encoding.ASCII.GetBytes(operators));

    // A Type 0 font with Identity-H over a CFF program.
    private static int CffType0(HandFile file, byte[] program, string widths)
    {
        var stream = file.AddStream("/Subtype /CIDFontType0C", program);
        var descriptor = file.Add(
            "<< /Type /FontDescriptor /FontName /Test /Flags 4 /FontBBox [0 0 1000 1000] /ItalicAngle 0 "
            + $"/Ascent 800 /Descent -200 /CapHeight 700 /StemV 80 /FontFile3 {stream} 0 R >>");
        var cidFont = file.Add(
            "<< /Type /Font /Subtype /CIDFontType0 /BaseFont /Test "
            + "/CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> "
            + $"/FontDescriptor {descriptor} 0 R {widths} >>");
        return DictionaryTests.Type0(file, "/Identity-H", cidFont);
    }

    // A CID-keyed CFF program of two glyphs: the charset gives glyph 1 the CID 1200, and glyph 1 is
    // 1000 units wide.
    private static byte[] CidKeyedCff() =>
    [
        0x01, 0x00, 0x04, 0x01, // header
        0x00, 0x01, 0x01, 0x01, 0x05, 0x54, 0x65, 0x73, 0x74, // Name INDEX: "Test"
        0x00, 0x01, 0x01, 0x01, 0x20, // Top DICT INDEX: one entry of 31 bytes
        0x8B, 0x8B, 0x8B, 0x0C, 0x1E, // ROS
        0x1D, 0x00, 0x00, 0x00, 0x3F, 0x0F, // charset at 63
        0x1D, 0x00, 0x00, 0x00, 0x35, 0x11, // CharStrings at 53
        0x1D, 0x00, 0x00, 0x00, 0x45, 0x0C, 0x24, // FDArray at 69
        0x1D, 0x00, 0x00, 0x00, 0x42, 0x0C, 0x25, // FDSelect at 66
        0x00, 0x00, // String INDEX
        0x00, 0x00, // Global Subr INDEX
        0x00, 0x02, 0x01, 0x01, 0x02, 0x05, 0x0E, 0xFA, 0x7C, 0x0E, // CharStrings INDEX
        0x00, 0x04, 0xB0, // charset, format 0
        0x00, 0x00, 0x00, // FDSelect, format 0
        0x00, 0x01, 0x01, 0x01, 0x04, 0x8B, 0x8B, 0x12, // FDArray: one Font DICT, empty Private DICT
    ];

    private static ((PdfConformance Level, string Id, string Clause, int Test) Rule, string Text) Rule(string defect)
        => defect switch
        {
            "notdef" => (
                (PdfConformance.PdfA2B, "ISO19005-2:6.2.11.8-notdef", "6.2.11.8", 1), NotDefined),
            "glyph missing" => (
                (PdfConformance.PdfA2B, "ISO19005-2:6.2.11.4.1-glyph-present", "6.2.11.4.1", 2), BeyondTheFont),
            "glyph width" => (
                (PdfConformance.PdfA2B, "ISO19005-2:6.2.11.5-glyph-width", "6.2.11.5", 1), LetterA),
            "CID above 65535" => ((PdfConformance.PdfA2B, "ISO19005-2:6.1.13-10", "6.1.13", 10), LetterA),
            "CMap WMode" => ((PdfConformance.PdfA2B, "ISO19005-2:6.2.11.3.3-2", "6.2.11.3.3", 2), LetterA),
            "CMap usecmap" => ((PdfConformance.PdfA2B, "ISO19005-2:6.2.11.3.3-3", "6.2.11.3.3", 3), LetterA),
            "UA glyph missing" => ((PdfConformance.PdfUA1, "ISO14289-1:7.21.4.1-2", "7.21.4.1", 2), BeyondTheFont),
            "UA glyph width" => ((PdfConformance.PdfUA1, "ISO14289-1:7.21.5-1", "7.21.5", 1), LetterA),
            "UA notdef" => ((PdfConformance.PdfUA1, "ISO14289-1:7.21.8-1", "7.21.8", 1), NotDefined),
            _ => ((PdfConformance.PdfUA1, "ISO14289-1:7.21.7-2", "7.21.7", 2), LetterA),
        };

    private static byte[] Built(string defect, Action<HandFile, int> place)
    {
        var file = new HandFile();
        place(file, Font(file, defect));
        return file.ToBytes();
    }

    // Adds the font that shows one defect with that defect's text, and gives its object number.
    private static int Font(HandFile file, string defect)
    {
        var widths = defect.EndsWith("glyph width", StringComparison.Ordinal) ? "" : " /W [36 [684]]";
        var cidFont = DictionaryTests.CidFont(file, "DejaVuSans", DictionaryTests.Program(file), "/CIDToGIDMap /Identity" + widths);

        if (defect == "CID above 65535")
            return DictionaryTests.Type0(file, $"{CMap(file, "1 begincidchar <0024> 70000 endcidchar", "")} 0 R", cidFont);
        if (defect == "CMap WMode")
            return DictionaryTests.Type0(file, $"{CMap(file, "1 begincidrange <0000> <FFFF> 0 endcidrange", "/WMode 1")} 0 R", cidFont);

        if (defect == "CMap usecmap")
        {
            var used = CMap(file, "1 begincidrange <0000> <FFFF> 0 endcidrange", "", "Foo-V");
            var map = CMap(file, "/Foo-V usecmap 1 begincidrange <0000> <FFFF> 0 endcidrange", $"/UseCMap {used} 0 R");
            return DictionaryTests.Type0(file, $"{map} 0 R", cidFont);
        }

        var mapped = defect == "UA ToUnicode" ? "0000" : "0041";
        var toUnicode = file.AddStream("", Encoding.ASCII.GetBytes(
            "/CIDInit /ProcSet findresource begin 12 dict begin begincmap "
            + "1 begincodespacerange <0000> <FFFF> endcodespacerange "
            + $"1 beginbfchar <0024> <{mapped}> endbfchar endcmap "
            + "CMapName currentdict /CMap defineresource pop end end"));
        return DictionaryTests.Type0(file, $"/Identity-H /ToUnicode {toUnicode} 0 R", cidFont);
    }

    private static int CMap(HandFile file, string mapping, string entries, string name = "Foo-H") => file.AddStream(
        $"/Type /CMap /CMapName /{name} /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> {entries}",
        Encoding.ASCII.GetBytes(
            "/CIDInit /ProcSet findresource begin 12 dict begin begincmap "
            + "/CIDSystemInfo 3 dict dup begin /Registry (Adobe) def /Ordering (Identity) def "
            + $"/Supplement 0 def end def /CMapName /{name} def /WMode 0 def "
            + $"1 begincodespacerange <0000> <FFFF> endcodespacerange {mapping} endcmap "
            + "CMapName currentdict /CMap defineresource pop end end"));
}
