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

        var what = defect == "CMap WMode" ? "The font is used" : "The text is";
        var change = defect == "CMap WMode" ? "that font" : "that appearance or its font";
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
    }

    // A glyph that is not rendered is not judged for presence or width. A .notdef reference and the
    // checks of a font's CMaps have no rendering condition.
    [Theory]
    [InlineData("notdef", true)]
    [InlineData("glyph missing", false)]
    [InlineData("glyph width", false)]
    [InlineData("CID above 65535", true)]
    [InlineData("CMap WMode", true)]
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

        var mapped = defect == "UA ToUnicode" ? "0000" : "0041";
        var toUnicode = file.AddStream("", Encoding.ASCII.GetBytes(
            "/CIDInit /ProcSet findresource begin 12 dict begin begincmap "
            + "1 begincodespacerange <0000> <FFFF> endcodespacerange "
            + $"1 beginbfchar <0024> <{mapped}> endbfchar endcmap "
            + "CMapName currentdict /CMap defineresource pop end end"));
        return DictionaryTests.Type0(file, $"/Identity-H /ToUnicode {toUnicode} 0 R", cidFont);
    }

    private static int CMap(HandFile file, string mapping, string entries) => file.AddStream(
        $"/Type /CMap /CMapName /Foo-H /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> {entries}",
        Encoding.ASCII.GetBytes(
            "/CIDInit /ProcSet findresource begin 12 dict begin begincmap "
            + "/CIDSystemInfo 3 dict dup begin /Registry (Adobe) def /Ordering (Identity) def "
            + "/Supplement 0 def end def /CMapName /Foo-H def /WMode 0 def "
            + $"1 begincodespacerange <0000> <FFFF> endcodespacerange {mapping} endcmap "
            + "CMapName currentdict /CMap defineresource pop end end"));
}
