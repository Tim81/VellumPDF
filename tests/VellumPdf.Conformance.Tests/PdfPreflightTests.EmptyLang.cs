// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace VellumPdf.Conformance.Tests;

public sealed partial class PdfPreflightTests
{
    // The four values a /Lang entry takes in the table: no entry, the null object, the empty
    // string and a language.
    private static readonly string[] _langEntries = ["", " /Lang null", " /Lang ()", " /Lang (en)"];

    // Where the property list stands: the tag of its sequence, whether that sequence has the MCID,
    // and whether it is at or inside the sequence with the MCID, or round it. {L} is the list's
    // entry. "named" is a list in the page's resources.
    private static readonly (string Name, string Tag, bool HasMcid, bool Inside, string Content)[] _langListPlaces =
    [
        ("Span with the MCID", "Span", true, true, "/Span << /MCID 0 {T}{L} >> BDC {S} EMC"),
        ("P with the MCID", "P", true, true, "/P << /MCID 0{L} >> BDC /Span << {T} >> BDC {S} EMC EMC"),
        ("Span inside", "Span", false, true, "/P << /MCID 0 >> BDC /Span << {T}{L} >> BDC {S} EMC EMC"),
        ("Div inside", "Div", false, true, "/P << /MCID 0 >> BDC /Div <<{L} >> BDC /Span << {T} >> BDC {S} EMC EMC EMC"),
        ("Span round", "Span", false, false, "/Span <<{L} >> BDC /Span << /MCID 0 {T} >> BDC {S} EMC EMC"),
        ("Div round", "Div", false, false, "/Div <<{L} >> BDC /Span << /MCID 0 {T} >> BDC {S} EMC EMC"),
        ("Div round, nested", "Div", false, false, "/Div <<{L} >> BDC /P << /MCID 0 >> BDC /Span << {T} >> BDC {S} EMC EMC EMC"),
        ("named", "Span", true, true, "/Span /L1 BDC {S} EMC"),
    ];

    /// <summary>
    /// A /Lang that is absent or null is no entry (ISO 32000-1, 7.3.9), and only a language
    /// declares one (14.9.2.2). On the catalog or a structure element an empty one hides what
    /// stands further out (14.9.2.3). In a property list a language counts wherever it stands, and
    /// an empty string only on a /Span without an MCID, at or inside the content item (14.9.2.1
    /// and 14.9.2.3). Every combination of catalog, structure element, its parent element and
    /// list is checked for 7.2-21 to 25, 30 to 32 and 34.
    /// </summary>
    [Fact]
    public void Iso14289_1_7_2_TheInnermostLanguageEntryDecides()
    {
        var wrong = new List<string>();
        foreach (var place in _langListPlaces)
        {
            for (var n = 0; n < 256; n++)
            {
                var catalog = _langEntries[n >> 6];
                var parent = _langEntries[(n >> 4) & 3];
                var element = _langEntries[(n >> 2) & 3];
                var list = _langEntries[n & 3];

                var listCounts = list == " /Lang (en)"
                    || (list == " /Lang ()" && place is { Tag: "Span", HasMcid: false, Inside: true });
                var entry = listCounts ? list : "";

                // Innermost first. A list round the content item comes after the structure
                // elements (14.9.2.3).
                string[] content = place.Inside
                    ? [entry, element, parent, catalog]
                    : [element, parent, entry, catalog];
                var contentDeclared = Declares(content);
                var elementDeclared = Declares([element, parent, catalog]);

                // 7.2-24 and 25 take a language from the direct parent element or the catalog, not
                // from an ancestor element. That is narrower than 14.9.2.3 (#955).
                var directDeclared = elementDeclared
                    && (Declares([element]) || Declares([catalog]));

                List<string> expected = [];
                if (!elementDeclared)
                    expected.AddRange(["7.2-21", "7.2-22", "7.2-23"]);
                if (!directDeclared)
                    expected.AddRange(["7.2-24", "7.2-25"]);
                if (!contentDeclared)
                {
                    // A named list is read for its language and MCID only.
                    if (place.Name != "named")
                        expected.AddRange(["7.2-30", "7.2-31", "7.2-32"]);
                    expected.Add("7.2-34");
                }

                var actual = LanguageFindings(BuildUaLangGrid(place.Content, catalog, parent, element, list));
                if (!expected.Order(StringComparer.Ordinal).SequenceEqual(actual))
                {
                    wrong.Add($"{place.Name}: catalog[{catalog}] parent[{parent}] element[{element}] "
                        + $"list[{list}]: expected {string.Join(',', expected)}, got {string.Join(',', actual)}");
                }
            }
        }

        Assert.Empty(wrong);
    }

    // A catalog language, nothing on the elements, and an empty entry where the clause gives a list
    // no say, or can be read both ways.
    [Theory]
    [InlineData("/Span << /Lang () >> BDC /P << /MCID 0 >> BDC BT (a) Tj ET EMC EMC")]
    [InlineData("/P << /MCID 0 /Lang () >> BDC BT (a) Tj ET EMC")]
    [InlineData("/Artifact << /Lang () >> BDC BT (a) Tj ET EMC")]
    [InlineData("/Span << /MCID 0 /Lang () >> BDC BT (a) Tj ET EMC")]
    public void Iso14289_1_7_2_AnEmptyListThatIsNoLanguagePlaceLeavesTheCatalogLanguage(string content) =>
        Assert.Empty(LanguageFindings(BuildUaLangGrid(content, " /Lang (en)", "", "", "")));

    // A byte order mark and nothing after it, and a value that is no string, name no language.
    [Theory]
    [InlineData("<FEFF>")]
    [InlineData("<EFBBBF>")]
    [InlineData("5")]
    [InlineData("1.5")]
    [InlineData("true")]
    [InlineData("/en")]
    [InlineData("[ (en) ]")]
    [InlineData("<< /A (en) >>")]
    public void Iso14289_1_7_2_AValueWithoutALanguageDeclaresNone(string value)
    {
        const string span = "/Span << /ActualText (a){L} >> BDC BT (a) Tj ET EMC";
        var entry = " /Lang " + value;

        string[] expected = ["7.2-30", "7.2-34"];
        Assert.Equal(expected, LanguageFindings(BuildUaLangGrid(span, " /Lang (en)", "", "", entry)).Where(IsContentRule));
        Assert.Equal(expected, LanguageFindings(BuildUaLangGrid(span, entry, "", "", "")).Where(IsContentRule));
        Assert.Contains("7.2-22", LanguageFindings(BuildUaLangGrid(span, " /Lang (en)", "", entry, "")));

        static bool IsContentRule(string id) => id is "7.2-30" or "7.2-34";
    }

    // A name in the place of a value is no key, and an array is one value.
    [Theory]
    [InlineData("/X /Lang /ActualText (a)")]
    [InlineData("/BBox [ /Lang 1 ] /ActualText (a)")]
    [InlineData("/X << /Lang () >> /ActualText (a)")]
    public void Iso32000_1_7_3_7_OnlyAKeyOfTheListIsItsLanguage(string entries)
    {
        var content = $"/Span << {entries} >> BDC BT (a) Tj ET EMC";

        Assert.Empty(LanguageFindings(BuildUaLangGrid(content, " /Lang (en)", "", "", "")));
        // The /ActualText is read after that value, and has no language without the catalog's.
        Assert.Contains("7.2-30", LanguageFindings(BuildUaLangGrid(content, "", "", "", "")));
    }

    // An empty entry that counts in a named list, and two lists on one text. L1 holds the MCID and
    // L2 does not; both have the list's entry.
    [Theory]
    [InlineData("/P << /MCID 0 >> BDC /Span /L2 BDC BT (a) Tj ET EMC EMC", " /Lang (en)", true)]
    [InlineData("/Span << /Lang (en) >> BDC /Span /L2 BDC BT (a) Tj ET EMC EMC", "", true)]
    [InlineData("/Div << /Lang (en) >> BDC /Span /L2 BDC /P << /MCID 0 >> BDC BT (a) Tj ET EMC EMC EMC", "", false)]
    public void Iso14289_1_7_2_AnEmptyEntryCountsAtTheTextAndNotRoundTheMcid(
        string content, string catalog, bool reported)
    {
        var findings = LanguageFindings(BuildUaLangGrid(content, catalog, "", "", " /Lang ()"));

        Assert.Equal(reported, findings.Contains("7.2-34"));
    }

    [Theory]
    [InlineData(" /Lang ()", true)]
    [InlineData(" /Lang <FEFF>", true)]
    [InlineData(" /Lang null", true)]
    [InlineData(" /Lang (en)", false)]
    public void Iso14289_1_7_2_AnOutlineNeedsACatalogLanguage(string lang, bool reported)
    {
        var bytes = BuildUaLangGrid("", lang + " /Outlines << /First 9 0 R >>", "", "", "");

        var result = PdfPreflight.Validate(bytes, PdfConformance.PdfUA1);

        Assert.Equal(reported, result.Assertions.Any(a => a.RuleId == "ISO14289-1:7.2-2"));
    }

    private static List<string> LanguageFindings(byte[] bytes) =>
        [.. PdfPreflight.Validate(bytes, PdfConformance.PdfUA1)
            .Assertions.Select(a => a.RuleId.Replace("ISO14289-1:", "", StringComparison.Ordinal))
            .Where(id => id is "7.2-21" or "7.2-22" or "7.2-23" or "7.2-24" or "7.2-25"
                or "7.2-30" or "7.2-31" or "7.2-32" or "7.2-34")
            .Distinct()
            .Order(StringComparer.Ordinal)];

    private static bool Declares(string[] innermostFirst) =>
        innermostFirst.FirstOrDefault(e => e is not ("" or " /Lang null")) == " /Lang (en)";

    private static byte[] BuildUaLangGrid(string template, string catalog, string parent, string element, string list)
    {
        const string texts = "/ActualText (a) /Alt (b) /E (c)";
        var content = template
            .Replace("{T}", texts, StringComparison.Ordinal)
            .Replace("{L}", list, StringComparison.Ordinal)
            .Replace("{S}", "BT (hello) Tj ET", StringComparison.Ordinal);

        return AssemblePdf(
        [
            new($"<< /Type /Catalog /Pages 2 0 R /MarkInfo << /Marked true >>{catalog} "
                + "/ViewerPreferences << /DisplayDocTitle true >> /StructTreeRoot 4 0 R /AcroForm << /Fields [10 0 R] >> >>"),
            _pagesObj,
            new("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /StructParents 0 /Contents 5 0 R "
                + $"/Resources << /Properties << /L1 << /MCID 0{list} >> /L2 <<{list} >> >> >> /Annots [9 0 R] >>"),
            new("<< /Type /StructTreeRoot /K [6 0 R] /ParentTree 8 0 R >>"),
            new(string.Empty, Encoding.ASCII.GetBytes(content)),
            new($"<< /Type /StructElem /S /Document /P 4 0 R /K [7 0 R]{parent} >>"),
            new($"<< /Type /StructElem /S /P /P 6 0 R /Pg 3 0 R /K [0 << /Type /OBJR /Obj 9 0 R >>] {texts}{element} >>"),
            new("<< /Nums [0 [7 0 R] 1 7 0 R] >>"),
            new("<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Contents (c) /StructParent 1 >>"),
            new("<< /FT /Tx /T (f) /TU (t) /StructParent 1 >>"),
        ],
        metadataOverride: UaXmpBytes());
    }
}
