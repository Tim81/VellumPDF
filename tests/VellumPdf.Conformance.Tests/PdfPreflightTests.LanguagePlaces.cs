// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Conformance.Tests;

public sealed partial class PdfPreflightTests
{
    // U+001B, "en", U+001B and "a"; the second has the country "US" (ISO 32000-1, 7.9.2.2).
    private const string _escaped = "<FEFF001B656E001B0061>";
    private const string _escapedWithCountry = "<FEFF001B656E5553001B0061>";
    private const string _escapedLiteral = "(\\376\\377\\000\\033en\\000\\033\\000a)";

    private const string _inlineTexts = "/Span << /MCID 0 {T} >> BDC {S} EMC";
    private const string _namedTexts = "/Span /L1 BDC {S} EMC";

    [Theory]
    [InlineData(_inlineTexts, _escaped)]
    [InlineData(_inlineTexts, _escapedWithCountry)]
    [InlineData(_namedTexts, _escaped)]
    // Nothing after the escape: there is no text to declare a language for.
    [InlineData(_inlineTexts, "<FEFF001B656E001B>")]
    [InlineData(_namedTexts, "<FEFF001B656E5553001B>")]
    [InlineData(_inlineTexts, _escapedLiteral)]
    [InlineData(_namedTexts, _escapedLiteral)]
    // The escape overrides an empty /Lang on the element.
    [InlineData(_inlineTexts, _escaped, " /Lang ()")]
    public void Iso32000_1_14_9_2_1_ALeadingEscapeDeclaresTheLanguageOfItsString(
        string content, string value, string element = "")
    {
        var findings = LanguageFindings(BuildUaLangGrid(content, "", "", element, "", value));

        // The text shown on the page has no escape of its own.
        string[] expected = ["7.2-34"];
        Assert.Equal(expected, findings);
    }

    [Theory]
    // Text before the escape.
    [InlineData("<FEFF0061001B656E001B0061>")]
    // No closing U+001B, and codes of one and three letters.
    [InlineData("<FEFF001B656E0061>")]
    [InlineData("<FEFF001B65001B0061>")]
    [InlineData("<FEFF001B656E55001B0061>")]
    // A digit in the code.
    [InlineData("<FEFF001B6531001B0061>")]
    // Not UTF-16BE: no byte order mark, the UTF-8 one and the little-endian one.
    [InlineData("<1B656E1B61>")]
    [InlineData("<EFBBBF1B656E1B61>")]
    [InlineData("<FFFE1B00656E1B006100>")]
    public void Iso32000_1_7_9_2_2_WhatIsNoEscapeDeclaresNothing(string value)
    {
        string[] expected =
            ["7.2-21", "7.2-22", "7.2-23", "7.2-24", "7.2-25", "7.2-30", "7.2-31", "7.2-32", "7.2-34"];

        Assert.Equal(expected, LanguageFindings(BuildUaLangGrid(_inlineTexts, "", "", "", "", value)));
        Assert.Equal(expected, LanguageFindings(BuildUaLangGrid(_namedTexts, "", "", "", "", value)));
    }

    [Theory]
    [InlineData("/ActualText (a)", "7.2-30")]
    [InlineData("/Alt (a)", "7.2-31")]
    [InlineData("/E (a)", "7.2-32")]
    public void Iso14289_1_7_2_ANamedListIsReadForItsTexts(string entry, string rule)
    {
        var bytes = BuildUaLangGrid(_namedTexts.Replace("L1", "L2", StringComparison.Ordinal), "", "", "", " " + entry);

        string[] expected = [rule, "7.2-34"];
        Assert.Equal(expected, LanguageFindings(bytes).Where(id => id is "7.2-30" or "7.2-31" or "7.2-32" or "7.2-34"));
    }

    [Theory]
    // Every title, the second item and the child included.
    [InlineData(_escaped, _escaped, _escaped, false)]
    [InlineData(_escaped, "<FEFF001B656E001B>", _escaped, false)]
    [InlineData("(a)", _escaped, _escaped, true)]
    [InlineData(_escaped, "(a)", _escaped, true)]
    [InlineData(_escaped, _escaped, "(a)", true)]
    [InlineData(_escaped, _escapedLiteral, _escaped, false, " /Lang ()")]
    public void Iso14289_1_7_2_AnOutlineNeedsNoCatalogLanguageWhenEveryTitleHasAnEscape(
        string first, string second, string child, bool reported, string catalog = "")
    {
        var bytes = AssemblePdf(
        [
            new($"<< /Type /Catalog /Pages 2 0 R /MarkInfo << /Marked true >>{catalog} /Outlines 4 0 R >>"),
            _pagesObj,
            new("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>"),
            new("<< /Type /Outlines /First 5 0 R /Last 6 0 R /Count 2 >>"),
            new($"<< /Title {first} /Parent 4 0 R /Next 6 0 R /First 7 0 R /Last 7 0 R /Count 1 >>"),
            // /Next leads back to the first item.
            new($"<< /Title {second} /Parent 4 0 R /Prev 5 0 R /Next 5 0 R >>"),
            new($"<< /Title {child} /Parent 5 0 R >>"),
        ],
        metadataOverride: UaXmpBytes());

        var result = PdfPreflight.Validate(bytes, PdfConformance.PdfUA1);

        Assert.Equal(reported, result.Assertions.Any(a => a.RuleId == "ISO14289-1:7.2-2"));
    }

    // D12 of docs/conformance-divergences.md: preflight first, veraPDF 1.30.4 second.
    [Theory]
    [InlineData(21)]
    [InlineData(24)]
    [InlineData(25)]
    public void Divergence_D12_AnEscapeDeclaresALanguageForPreflightOnly(int test) =>
        UaEmptyTextTests.AssertBothAnswer(
            BuildUaLangGrid("", "", "", "", "", _escaped),
            ($"ISO14289-1:7.2-{test}", "7.2", test), described: true, veraReports: true);

    [Theory]
    [InlineData(24)]
    [InlineData(25)]
    public void Divergence_D12_AnAncestorsLanguageCountsForContentsAndTu(int test) =>
        UaEmptyTextTests.AssertBothAnswer(
            BuildUaLangGrid("", "", " /Lang (en)", "", ""),
            ($"ISO14289-1:7.2-{test}", "7.2", test), described: true, veraReports: true);

    [Fact]
    public void Iso14289_1_7_2_ANamedListWithActualTextAndNoLanguageIsAskedOfVeraPdf() =>
        UaEmptyTextTests.AssertBothAnswer(
            BuildUaLangGrid("/Span /L1 BDC {S} EMC", "", "", "", ""),
            ("ISO14289-1:7.2-30", "7.2", 30), described: false);
}
