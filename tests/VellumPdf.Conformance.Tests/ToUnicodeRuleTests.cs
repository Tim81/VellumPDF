// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Conformance.Rules.Fonts;
using Found = VellumPdf.Conformance.Tests.AppearanceFontDictionaryTests;
using HandFile = VellumPdf.Conformance.Tests.AppearanceFontInputTests.HandFile;

namespace VellumPdf.Conformance.Tests;

/// <summary>Which fonts and codes need a ToUnicode entry (ISO 19005-2, 6.2.11.7.2).</summary>
public sealed class ToUnicodeRuleTests
{
    private const string Rule = "ISO19005-2:6.2.11.7.2-tounicode";

    private const string Required =
        "ISO 19005-2:2011, 6.2.11.7.2 requires a Unicode value for every code used under levels U and A.";

    private const string Type3Message =
        "A Type3 font shows code 0x41, which no /ToUnicode entry maps, and its glyph name /g1 is not in "
        + "the Adobe Glyph List. " + Required + " Map the code in a /ToUnicode CMap of the font.";

    [Theory]
    [InlineData("Type 3 with /g1", "", 1)]
    [InlineData("Type 3 with /g1", "41", 0)]
    [InlineData("Type 3 with /g1", "42", 1)]
    [InlineData("Type 3 with /A", "", 0)]
    [InlineData("symbolic TrueType", "", 1)]
    [InlineData("symbolic TrueType", "41", 0)]
    [InlineData("symbolic TrueType", "42", 1)]
    [InlineData("symbolic TrueType with WinAnsiEncoding", "", 0)]
    [InlineData("non-symbolic TrueType", "", 0)]
    [InlineData("TrueType without a descriptor", "", 0)]
    [InlineData("Type 1 with WinAnsiEncoding", "", 0)]
    [InlineData("Type 1 with StandardEncoding", "", 0)]
    [InlineData("Type 1 without /Encoding", "", 0)]
    [InlineData("ZapfDingbats", "", 1)]
    [InlineData("ZapfDingbats", "41", 0)]
    public void ASimpleFontNeedsAnEntryWhereNoExceptionApplies(string kind, string mapped, int findings)
    {
        var file = new HandFile();
        var font = SimpleFont(file, kind, mapped);
        file.PageShowingWith($"<< /Font << /F {font} 0 R >> >>", "BT /F 12 Tf (A) Tj ET");

        Assert.Equal(findings, Of(file, PdfConformance.PdfA2U).Count);
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2B, 0)]
    [InlineData(PdfConformance.PdfA2U, 1)]
    [InlineData(PdfConformance.PdfA2A, 1)]
    public void LevelsUAndAAskForTheEntry(PdfConformance level, int findings)
    {
        var file = new HandFile();
        var font = SimpleFont(file, "Type 3 with /g1", "");
        file.PageShowingWith($"<< /Font << /F {font} 0 R >> >>", "BT /F 12 Tf 3 Tr (A) Tj ET");

        var found = Of(file, level);

        Assert.Equal(findings, found.Count);
        Assert.All(found, finding => Assert.Equal(Type3Message, finding.Message));
    }

    [Fact]
    public void ACodeShownByAnAppearanceNeedsAnEntry()
    {
        var file = new HandFile();
        var font = SimpleFont(file, "Type 3 with /g1", "");
        var appearance = file.AddStream(
            $"/Type /XObject /Subtype /Form /BBox [0 0 90 30] /Resources << /Font << /F {font} 0 R >> >>",
            "BT /F 12 Tf (A) Tj ET"u8.ToArray());
        file.Page(annots: [file.Annotation(appearance)]);

        Assert.Equal(
            Type3Message + " The text is in the appearance of an annotation on page 1 "
            + "(ISO 19005-2:2011, 6.2.11.7.2). Change that appearance or its font, or remove the conformance claim.",
            Assert.Single(Of(file, PdfConformance.PdfA2U)).Message);
    }

    // The fonts show the codes 0x0001 and 0x0002.
    [Theory]
    [InlineData("Identity-H", "Identity", "0001> <0002", 0)]
    [InlineData("Identity-H", "Identity", "0001> <0001", 1)]
    [InlineData("Identity-H", "Japan1", "0001> <0001", 0)]
    [InlineData("embedded", "Identity", "0001> <0002", 0)]
    [InlineData("embedded", "Identity", "0001> <0001", 1)]
    [InlineData("embedded", "Identity", "", 1)]
    [InlineData("embedded", "GB1", "", 0)]
    [InlineData("UniJIS-UTF16-H", "Identity", "", 1)]
    [InlineData("UniJIS-UTF16-H", "Identity", "0003> <0003", 0)]
    public void ACompositeFontNeedsAnEntryOutsideTheFourCollections(
        string encoding, string ordering, string range, int findings)
    {
        var file = new HandFile();
        var font = Composite(file, encoding, ordering, range);
        file.PageShowingWith($"<< /Font << /F {font} 0 R >> >>", "BT /F 12 Tf <00010002> Tj ET");

        Assert.Equal(findings, Of(file, PdfConformance.PdfA2U).Count);
    }

    [Theory]
    [InlineData("0001> <0001", "The Type0 font /X shows code 0x0002, which no /ToUnicode entry maps. " + Required
        + " Map the code in a /ToUnicode CMap of the font.")]
    [InlineData("", "The Type0 font /X shows text and has no /ToUnicode CMap. " + Required
        + " Add a /ToUnicode CMap to the font.")]
    public void TheFindingForACompositeFontSaysWhatIsMissing(string range, string message)
    {
        var file = new HandFile();
        var font = Composite(file, "embedded", "Identity", range);
        file.PageShowingWith($"<< /Font << /F {font} 0 R >> >>", "BT /F 12 Tf <00010002> Tj ET");

        Assert.Equal(message, Assert.Single(Of(file, PdfConformance.PdfA2U)).Message);
    }

    [Theory]
    [InlineData("1 beginbfchar <41> <0041> endbfchar", 0x41, true)]
    [InlineData("1 beginbfchar % 42\n <41> <0041> endbfchar", 0x41, true)]
    [InlineData("1 beginbfchar <41> <00660066> endbfchar 1 beginbfchar <42> <0042> endbfchar", 0x42, true)]
    [InlineData("1 beginbfrange <41> <43> [<0041> <0042> <0043>] endbfrange", 0x43, true)]
    [InlineData("1 beginbfrange <41> <43> <0041> endbfrange", 0x44, false)]
    [InlineData("2 beginbfrange <00> <FF> <0041> <10> <20> <0061> endbfrange", 0x30, true)]
    [InlineData("2 beginbfrange <10> <20> <0041> <00> <FF> <0061> endbfrange", 0xFF, true)]
    [InlineData("1 beginbfchar <41> <0041> endbfchar", 0x42, false)]
    public void AToUnicodeMapHoldsTheCodesOfItsEntries(string cmap, int code, bool mapped)
    {
        var map = ToUnicodeMap.Parse(Encoding.ASCII.GetBytes(cmap));

        Assert.Equal(mapped, map.Maps(code));
        Assert.True(map.ReadInFull);
    }

    [Theory]
    [InlineData("/Adobe-Identity-UCS usecmap 1 beginbfchar <41> <0041> endbfchar")]
    [InlineData("1 beginbfchar <41> 65 endbfchar")]
    [InlineData("1 beginbfchar <41> <0041>")]
    public void AMapThatIsNotReadInFullSaysSo(string cmap)
        => Assert.False(ToUnicodeMap.Parse(Encoding.ASCII.GetBytes(cmap)).ReadInFull);

    private static List<PreflightAssertion> Of(HandFile file, PdfConformance level)
        => [.. Found.Found(file.ToBytes(), level).Where(a => a.RuleId == Rule)];

    private static int ToUnicode(HandFile file, string cmap) => file.AddStream("", Encoding.ASCII.GetBytes(cmap));

    private static int SimpleFont(HandFile file, string kind, string mapped)
    {
        var map = mapped.Length == 0
            ? ""
            : $" /ToUnicode {ToUnicode(file, $"1 beginbfchar <{mapped}> <0041> endbfchar")} 0 R";
        var type3 = "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /FontMatrix [0.001 0 0 0.001 0 0] "
            + "/CharProcs << >> /FirstChar 65 /LastChar 65 /Widths [1000] ";
        var descriptor = kind.Contains("TrueType", StringComparison.Ordinal)
            ? file.Add(
                "<< /Type /FontDescriptor /FontName /X /Flags "
                + (kind.StartsWith("non-symbolic", StringComparison.Ordinal) ? "32" : "4") + " >>")
            : 0;
        return file.Add(kind switch
        {
            "Type 3 with /g1" => $"{type3}/Encoding << /Differences [65 /g1] >>{map} >>",
            "Type 3 with /A" => $"{type3}/Encoding << /Differences [65 /A] >>{map} >>",
            "symbolic TrueType" or "non-symbolic TrueType"
                => $"<< /Type /Font /Subtype /TrueType /BaseFont /X /FontDescriptor {descriptor} 0 R{map} >>",
            "symbolic TrueType with WinAnsiEncoding"
                => "<< /Type /Font /Subtype /TrueType /BaseFont /X /Encoding /WinAnsiEncoding "
                    + $"/FontDescriptor {descriptor} 0 R{map} >>",
            "TrueType without a descriptor" => $"<< /Type /Font /Subtype /TrueType /BaseFont /X{map} >>",
            "Type 1 with WinAnsiEncoding"
                => $"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding{map} >>",
            "Type 1 with StandardEncoding"
                => $"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /StandardEncoding{map} >>",
            "Type 1 without /Encoding" => $"<< /Type /Font /Subtype /Type1 /BaseFont /Symbol{map} >>",
            "ZapfDingbats" => $"<< /Type /Font /Subtype /Type1 /BaseFont /ZapfDingbats{map} >>",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        });
    }

    private static int Composite(HandFile file, string encoding, string ordering, string range)
    {
        var cidFont = file.Add(
            "<< /Type /Font /Subtype /CIDFontType2 /BaseFont /X /CIDSystemInfo "
            + $"<< /Registry (Adobe) /Ordering ({ordering}) /Supplement 0 >> >>");
        var encodingValue = encoding == "embedded"
            ? ToUnicode(file, "1 begincodespacerange <0000> <FFFF> endcodespacerange") + " 0 R"
            : "/" + encoding;
        var map = range.Length == 0
            ? ""
            : $" /ToUnicode {ToUnicode(file, $"1 beginbfrange <{range}> <0041> endbfrange")} 0 R";
        return file.Add(
            $"<< /Type /Font /Subtype /Type0 /BaseFont /X /Encoding {encodingValue} "
            + $"/DescendantFonts [{cidFont} 0 R]{map} >>");
    }
}
