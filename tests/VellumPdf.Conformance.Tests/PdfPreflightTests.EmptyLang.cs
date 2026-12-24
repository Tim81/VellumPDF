// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace VellumPdf.Conformance.Tests;

public sealed partial class PdfPreflightTests
{
    // The four values a /Lang entry takes in the table: no entry, the null object, the empty
    // string and a language.
    private static readonly string[] _langEntries = ["", " /Lang null", " /Lang ()", " /Lang (en)"];

    // Where the property list stands: on the sequence with the MCID, inside it, round it, or named
    // in the page's resources.
    private static readonly string[] _langListPlaces = ["on", "inside", "round", "named"];

    /// <summary>
    /// The innermost /Lang entry that is not null decides, and only a language declares one
    /// (ISO 32000-1, 7.3.9, 14.9.2.2 and 14.9.2.3). Every combination of catalog, structure
    /// element, its parent element and property list is checked for 7.2-21 to 25, 30 to 32 and 34.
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

                // Innermost first. A list round the content item comes after the structure
                // elements (14.9.2.3).
                string[] content = place == "round"
                    ? [element, parent, list, catalog]
                    : [list, element, parent, catalog];
                var contentDeclared = Declares(content);
                var elementDeclared = Declares([element, parent, catalog]);

                // 7.2-24 and 25 accept a language of the direct parent element or the catalog only.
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
                    if (place != "named")
                        expected.AddRange(["7.2-30", "7.2-31", "7.2-32"]);
                    expected.Add("7.2-34");
                }

                var actual = PdfPreflight
                    .Validate(BuildUaLangGrid(place, catalog, parent, element, list), PdfConformance.PdfUA1)
                    .Assertions.Select(a => a.RuleId.Replace("ISO14289-1:", "", StringComparison.Ordinal))
                    .Where(id => id is "7.2-21" or "7.2-22" or "7.2-23" or "7.2-24" or "7.2-25"
                        or "7.2-30" or "7.2-31" or "7.2-32" or "7.2-34")
                    .Distinct()
                    .Order(StringComparer.Ordinal)
                    .ToList();

                if (!expected.SequenceEqual(actual))
                {
                    wrong.Add($"{place}: catalog[{catalog}] parent[{parent}] element[{element}] "
                        + $"list[{list}]: expected {string.Join(',', expected)}, got {string.Join(',', actual)}");
                }
            }
        }

        Assert.Empty(wrong);
    }

    private static bool Declares(string[] innermostFirst) =>
        innermostFirst.FirstOrDefault(e => e is not ("" or " /Lang null")) == " /Lang (en)";

    private static byte[] BuildUaLangGrid(string place, string catalog, string parent, string element, string list)
    {
        const string texts = "/ActualText (a) /Alt (b) /E (c)";
        const string show = "BT (hello) Tj ET";
        var content = place switch
        {
            "on" => $"/Span << /MCID 0 {texts}{list} >> BDC {show} EMC",
            "inside" => $"/P << /MCID 0 >> BDC /Span << {texts}{list} >> BDC {show} EMC EMC",
            "round" => $"/Div <<{list} >> BDC /Span << /MCID 0 {texts} >> BDC {show} EMC EMC",
            _ => $"/Span /L1 BDC {show} EMC",
        };

        return AssemblePdf(
        [
            new($"<< /Type /Catalog /Pages 2 0 R /MarkInfo << /Marked true >>{catalog} "
                + "/ViewerPreferences << /DisplayDocTitle true >> /StructTreeRoot 4 0 R /AcroForm << /Fields [10 0 R] >> >>"),
            _pagesObj,
            new("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /StructParents 0 /Contents 5 0 R "
                + $"/Resources << /Properties << /L1 << /MCID 0{list} >> >> >> /Annots [9 0 R] >>"),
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
