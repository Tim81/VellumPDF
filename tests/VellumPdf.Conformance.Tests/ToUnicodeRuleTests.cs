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

    private const string ValueRule = "ISO19005-2:6.2.11.7.2-2";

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
    [InlineData(") 1 beginbfchar <41> <0041> endbfchar")]
    public void AMapThatIsNotReadInFullSaysSo(string cmap)
        => Assert.False(ToUnicodeMap.Parse(Encoding.ASCII.GetBytes(cmap)).ReadInFull);

    // Code 0x0001 is shown; the map also gives code 0x0005 a value.
    [Theory]
    [InlineData("<0001> <0000>", "U+0000")]
    [InlineData("<0001> <FEFF>", "U+FEFF")]
    [InlineData("<0001> <FFFE>", "U+FFFE")]
    [InlineData("<0001> <00660000>", "U+0000")]
    [InlineData("<0001> <FEFF00660066>", "U+FEFF")]
    [InlineData("<0001> <0041> <0005> <0000>", null)]
    [InlineData("<0001> <FFFD>", null)]
    [InlineData("<0001> <D835DC00>", null)]
    public void AValueOfAShownCodeIsAboveZeroAndNeitherFeffNorFffe(string entries, string? value)
    {
        var file = new HandFile();
        var font = Mapped(file, $"beginbfchar {entries} endbfchar");
        file.PageShowingWith($"<< /Font << /F {font} 0 R >> >>", "BT /F 12 Tf <0001> Tj ET");

        foreach (var level in new[] { PdfConformance.PdfA2U, PdfConformance.PdfA2A })
        {
            var found = Found.Found(file.ToBytes(), level).Where(a => a.RuleId == ValueRule).Select(a => a.Message);

            string[] wanted = value is null
                ? []
                :
                [
                    "The Type0 font /X has a /ToUnicode CMap that gives the shown code 0x0001 the value "
                    + $"{value}. ISO 19005-2:2011, 6.2.11.7.2 requires every value to be above zero and neither "
                    + "U+FEFF nor U+FFFE. Change the value in the /ToUnicode CMap.",
                ];
            Assert.Equal(wanted, found);
        }

        Assert.DoesNotContain(Found.Found(file.ToBytes(), PdfConformance.PdfA2B), a => a.RuleId == ValueRule);
    }

    // A range counts up from its first value; 0xFFFD and the two after it end in U+FFFE and U+FFFF.
    [Theory]
    [InlineData("<0001> <0003> <FFFD>", 0x0001, null)]
    [InlineData("<0001> <0003> <FFFD>", 0x0002, 0xFFFE)]
    [InlineData("<0001> <0003> <0000>", 0x0001, 0x0000)]
    [InlineData("<0001> <0003> <0000>", 0x0002, null)]
    [InlineData("<0001> <0003> [<0041> <FEFF> <0043>]", 0x0002, 0xFEFF)]
    [InlineData("<0001> <0003> [<0041> <FEFF> <0043>]", 0x0003, null)]
    public void TheValueOfACodeInARangeIsReadForThatCode(string range, int code, int? value)
        => Assert.Equal(value, Value($"beginbfrange {range} endbfrange", code));

    // Of two entries for one code the later one holds.
    [Theory]
    [InlineData("beginbfrange <0001> <0003> <0041> endbfrange beginbfchar <0002> <0000> endbfchar", 0x0000)]
    [InlineData("beginbfchar <0002> <0000> endbfchar beginbfrange <0001> <0003> <0041> endbfrange", null)]
    [InlineData("beginbfchar <0002> <0041> <0002> <FEFF> endbfchar", 0xFEFF)]
    public void TheLaterEntryOfACodeHolds(string cmap, int? value)
        => Assert.Equal(value, Value(cmap, 0x0002));

    [Fact]
    public void ALaterSingleCodeHoldsOverTheStartOfARange()
        => Assert.Null(Value(
            "beginbfrange <0001> <0003> <0000> endbfrange beginbfchar <0001> <0041> endbfchar", 0x0001));

    // A section with no end operator leaves the keyword after it to be read.
    [Fact]
    public void ASectionWithoutItsEndLeavesTheNextOne()
    {
        var map = ToUnicodeMap.Parse(
            "beginbfchar <42> <0042> beginbfrange <41> <41> <0041> endbfrange"u8.ToArray());

        Assert.True(map.Maps(ToUnicodeMap.Key(1, 0x41)));
        Assert.False(map.ReadInFull);
    }

    [Fact]
    public void NoEntryAfterAMalformedOneInItsSectionIsRead()
        => Assert.False(ToUnicodeMap.Parse("beginbfchar <42> 65 <41> <0041> endbfchar"u8.ToArray())
            .Maps(ToUnicodeMap.Key(1, 0x41)));

    [Theory]
    [InlineData("((((((((\nbeginbfchar <0001> <FEFF> endbfchar")]
    [InlineData("((((((((\nbeginbfrange <0001> <0001> <FEFF> endbfrange")]
    public void ASectionAfterUnreadableTextIsStillRead(string cmap)
        => Assert.Equal(0xFEFF, Value(cmap, 0x0001));

    // A comment before an entry, and a destination of three units, under PDF/UA-1.
    [Theory]
    [InlineData("beginbfchar % 1\n <0001> <FEFF> endbfchar")]
    [InlineData("beginbfchar <0001> <00660066FEFF> endbfchar")]
    public void PdfUaReadsTheValueAsPdfADoes(string cmap)
    {
        var file = new HandFile();
        var font = Mapped(file, cmap);
        file.PageShowingWith($"<< /Font << /F {font} 0 R >> >>", "BT /F 12 Tf <0001> Tj ET");

        Assert.Single(
            Found.Found(file.ToBytes(), PdfConformance.PdfUA1), a => a.RuleId == "ISO14289-1:7.21.7-2");
    }

    // The codes 41 and 0x8141 are split by their ranges.
    [Fact]
    public void AnEmbeddedCMapWithCodesOfTwoLengthsIsSplit()
    {
        var file = new HandFile();
        var encoding = ToUnicode(file, "2 begincodespacerange <00> <80> <8140> <9FFC> endcodespacerange");
        var cidFont = file.Add("<< /Type /Font /Subtype /CIDFontType2 /BaseFont /X >>");
        var map = ToUnicode(file, "beginbfchar <41> <0041> <8141> <0042> endbfchar");
        var font = file.Add(
            $"<< /Type /Font /Subtype /Type0 /BaseFont /X /Encoding {encoding} 0 R "
            + $"/DescendantFonts [{cidFont} 0 R] /ToUnicode {map} 0 R >>");
        file.PageShowingWith($"<< /Font << /F {font} 0 R >> >>", "BT /F 12 Tf <418141> Tj ET");

        Assert.Empty(Of(file, PdfConformance.PdfA2U));
    }

    [Fact]
    public void ACodeIsToldByItsLengthAndItsValue()
    {
        var map = ToUnicodeMap.Parse("beginbfchar <0041> <0041> <41> <0000> endbfchar"u8.ToArray());

        Assert.Null(map.ForbiddenValue(ToUnicodeMap.Key(2, 0x41)));
        Assert.Equal(0, map.ForbiddenValue(ToUnicodeMap.Key(1, 0x41)));
    }

    // 0xDC00 and 0x22FF give 0xFEFF, which is past the low surrogates.
    [Fact]
    public void ARangeThatCountsOutOfTheLowSurrogatesGivesNoValue()
        => Assert.Null(Value("beginbfrange <0000> <FFFF> <D800DC00> endbfrange", 0x22FF));

    // 0x81 0x20 matches the two-byte range in its first byte, so both bytes are passed over.
    [Fact]
    public void AnInvalidCodeIsPassedOverByTheLengthOfTheBestPartialMatch()
    {
        var cmap = EmbeddedCMapParser.Parse(
            "2 begincodespacerange <00> <80> <8140> <9FFC> endcodespacerange"u8.ToArray());

        Assert.Equal([0x41], cmap!.DecodeCodes([0x81, 0x20, 0x41]));
    }

    // A code that the CMap has no entry for may be in the CMap it is based on.
    [Theory]
    [InlineData("", "", 1)]
    [InlineData("/UseCMap /Adobe-Identity-UCS", "", 0)]
    [InlineData("", "/Adobe-Identity-UCS usecmap ", 0)]
    public void AMapBasedOnAnotherMayHoldAnyCode(string dictionary, string operators, int findings)
    {
        var file = new HandFile();
        var map = file.AddStream(
            dictionary, Encoding.ASCII.GetBytes(operators + "1 beginbfchar <42> <0042> endbfchar"));
        var type3 = SimpleFontWithMap(file, "Type3", map);
        var type1 = SimpleFontWithMap(file, "Type1", map);
        file.PageShowingWith(
            $"<< /Font << /F {type3} 0 R /G {type1} 0 R >> >>", "BT /F 12 Tf (A) Tj /G 12 Tf (A) Tj ET");

        foreach (var level in new[] { PdfConformance.PdfA2U, PdfConformance.PdfA2A })
            Assert.Equal(findings * 2, Of(file, level).Count);
        Assert.Equal(
            findings,
            Found.Found(file.ToBytes(), PdfConformance.PdfUA1).Count(a => a.RuleId == "ISO14289-1:7.21.7-1"));
    }

    [Theory]
    [InlineData("/x { pop } def 1 beginbfchar <41> <0041> endbfchar")]
    [InlineData(") 1 beginbfchar <41> <0041> endbfchar")]
    [InlineData("> } 1 beginbfchar <41> <0041> endbfchar")]
    public void AMappedCodeIsFoundAfterATokenTheReaderSkips(string cmap)
    {
        var file = new HandFile();
        var font = SimpleFontWithMap(file, "Type1", ToUnicode(file, cmap));
        file.PageShowingWith($"<< /Font << /F {font} 0 R >> >>", "BT /F 12 Tf (A) Tj ET");

        Assert.Empty(Of(file, PdfConformance.PdfA2U));
        Assert.DoesNotContain(
            Found.Found(file.ToBytes(), PdfConformance.PdfUA1), a => a.RuleId == "ISO14289-1:7.21.7-1");
    }

    [Fact]
    public void AForbiddenValueAfterAStrayParenthesisIsReportedUnderPdfUa()
    {
        var file = new HandFile();
        var font = Mapped(file, ") beginbfchar <0001> <FEFF> endbfchar");
        file.PageShowingWith($"<< /Font << /F {font} 0 R >> >>", "BT /F 12 Tf <0001> Tj ET");

        Assert.Single(
            Found.Found(file.ToBytes(), PdfConformance.PdfUA1), a => a.RuleId == "ISO14289-1:7.21.7-2");
    }

    [Theory]
    [InlineData("/Filter /FlateDecode")]
    [InlineData("/Filter /DCTDecode")]
    public void AMapThatDoesNotDecodeGivesNoFinding(string filter)
    {
        var file = new HandFile();
        var map = file.AddStream(filter, [0xFF, 0x00, 0x13, 0x37]);
        var font = SimpleFontWithMap(file, "Type3", map);
        file.PageShowingWith($"<< /Font << /F {font} 0 R >> >>", "BT /F 12 Tf (A) Tj ET");

        Assert.DoesNotContain(
            Found.Found(file.ToBytes(), PdfConformance.PdfA2U), a => a.RuleId == Rule || a.RuleId == ValueRule);
    }

    // The codes of an embedded CMap that is based on another are not split.
    [Theory]
    [InlineData("", "", 1)]
    [InlineData("/UseCMap /Identity-H", "", 0)]
    [InlineData("", "/Identity-H usecmap ", 0)]
    public void AnEncodingCMapBasedOnAnotherIsNotSplit(string dictionary, string operators, int findings)
    {
        var file = new HandFile();
        var encoding = file.AddStream(
            dictionary,
            Encoding.ASCII.GetBytes(operators + "1 begincodespacerange <0000> <FFFF> endcodespacerange"));
        var cidFont = file.Add("<< /Type /Font /Subtype /CIDFontType2 /BaseFont /X >>");
        var font = file.Add(
            $"<< /Type /Font /Subtype /Type0 /BaseFont /X /Encoding {encoding} 0 R "
            + $"/DescendantFonts [{cidFont} 0 R] /ToUnicode {ToUnicode(file, "beginbfchar <0003> <0003> endbfchar")} 0 R >>");
        file.PageShowingWith($"<< /Font << /F {font} 0 R >> >>", "BT /F 12 Tf <00010002> Tj ET");

        Assert.Equal(findings, Of(file, PdfConformance.PdfA2U).Count);
    }

    // A simple font that the clause asks no CMap of still has its values judged.
    [Fact]
    public void AValueIsJudgedInAFontThatNeedsNoToUnicode()
    {
        var file = new HandFile();
        var font = file.Add(
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding "
            + $"/ToUnicode {ToUnicode(file, "1 beginbfchar <41> <0000> endbfchar")} 0 R >>");
        file.PageShowingWith($"<< /Font << /F {font} 0 R >> >>", "BT /F 12 Tf (A) Tj ET");

        Assert.Equal(
            "The Type1 font /Helvetica has a /ToUnicode CMap that gives the shown code 0x41 the value U+0000. "
            + "ISO 19005-2:2011, 6.2.11.7.2 requires every value to be above zero and neither U+FEFF nor "
            + "U+FFFE. Change the value in the /ToUnicode CMap.",
            Assert.Single(Found.Found(file.ToBytes(), PdfConformance.PdfA2U), a => a.RuleId == ValueRule).Message);
    }

    private static int? Value(string cmap, int code)
        => ToUnicodeMap.Parse(Encoding.ASCII.GetBytes(cmap)).ForbiddenValue(ToUnicodeMap.Key(2, code));

    // A simple font whose code 65 has the glyph name /g1.
    private static int SimpleFontWithMap(HandFile file, string subtype, int map)
    {
        var type3 = subtype == "Type3"
            ? " /FontBBox [0 0 1 1] /FontMatrix [0.001 0 0 0.001 0 0] /CharProcs << >> /FirstChar 65 "
                + "/LastChar 65 /Widths [1000]"
            : "";
        return file.Add(
            $"<< /Type /Font /Subtype /{subtype} /BaseFont /X{type3} /Encoding << /Differences [65 /g1] >> "
            + $"/ToUnicode {map} 0 R >>");
    }

    private static int Mapped(HandFile file, string cmap)
    {
        var cidFont = file.Add("<< /Type /Font /Subtype /CIDFontType2 /BaseFont /X >>");
        return file.Add(
            "<< /Type /Font /Subtype /Type0 /BaseFont /X /Encoding /Identity-H "
            + $"/DescendantFonts [{cidFont} 0 R] /ToUnicode {ToUnicode(file, cmap)} 0 R >>");
    }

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
