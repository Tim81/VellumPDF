// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Conformance.Rules;
using VellumPdf.Conformance.Rules.Ua;
using VellumPdf.Reader;

namespace VellumPdf.Conformance.Tests;

/// <summary>ISO 14289-1, 7.5: the header cells of a table are read once for the table (#879).</summary>
public sealed partial class PdfPreflightTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UaTableHeaderRule_StepsGrowWithTheRowsNotWithTheirSquare(bool scoped)
    {
        var (small, smallSteps) = EvaluateTableHeaders(OneTable(100, scoped));
        var (large, largeSteps) = EvaluateTableHeaders(OneTable(200, scoped));

        // A row is a TR, a TH and a TD; the scope search looks at one TH, or at all of them.
        Assert.Equal(scoped ? 301 : 400, smallSteps);
        Assert.Equal(scoped ? 601 : 800, largeSteps);
        Assert.Equal(scoped ? 0 : 100, small.Count);
        Assert.Equal(scoped ? 0 : 200, large.Count);
    }

    // With no TH the table has nothing to say about its cells, and that answer is kept too.
    [Fact]
    public void UaTableHeaderRule_ATableWithNoThIsReadOnceToo()
    {
        var (small, smallSteps) = EvaluateTableHeaders(OneTable(100, scoped: false, header: "TD"));
        var (large, largeSteps) = EvaluateTableHeaders(OneTable(200, scoped: false, header: "TD"));

        Assert.Equal(300, smallSteps);
        Assert.Equal(600, largeSteps);
        Assert.Empty(small);
        Assert.Empty(large);
    }

    // Outer table: TR [TH, TD, TD [inner table: TR [TH, TD]]].
    [Theory]
    // Only the inner TH has a Scope: the two outer TDs have no connected header, the inner TD has one.
    [InlineData("", "/A << /O /Table /Scope /Column >>", 2)]
    // Only the outer TH has a Scope: the inner TD has none.
    [InlineData("/A << /O /Table /Scope /Column >>", "", 1)]
    [InlineData("", "", 3)]
    public void UaTableHeaderRule_ANestedTableAnswersForItsOwnCells(string outerScope, string innerScope, int findings)
    {
        var (assertions, _) = EvaluateTableHeaders(
            "<< /Type /StructElem /S /Table /P 5 0 R /K [7 0 R] >>",
            "<< /Type /StructElem /S /TR /P 6 0 R /K [8 0 R 9 0 R 10 0 R] >>",
            $"<< /Type /StructElem /S /TH /P 7 0 R {outerScope} >>",
            "<< /Type /StructElem /S /TD /P 7 0 R >>",
            "<< /Type /StructElem /S /TD /P 7 0 R /K [11 0 R] >>",
            "<< /Type /StructElem /S /Table /P 10 0 R /K [12 0 R] >>",
            "<< /Type /StructElem /S /TR /P 11 0 R /K [13 0 R 14 0 R] >>",
            $"<< /Type /StructElem /S /TH /P 12 0 R {innerScope} >>",
            "<< /Type /StructElem /S /TD /P 12 0 R >>");

        Assert.Equal(findings, assertions.Count);
        Assert.All(assertions, a => Assert.Equal("ISO14289-1:7.5-1", a.RuleId));
    }

    // Two TDs in each table, so the second reads the cached answer.
    [Fact]
    public void UaTableHeaderRule_ATableWithNoThStaysSilentAndKnownAndUnknownHeadersAreTold()
    {
        var (assertions, _) = EvaluateTableHeaders(
            "<< /Type /StructElem /S /Table /P 5 0 R /K [8 0 R 9 0 R] >>",
            "<< /Type /StructElem /S /Table /P 5 0 R /K [10 0 R 11 0 R 12 0 R 13 0 R] >>",
            "<< /Type /StructElem /S /TD /P 6 0 R >>",
            "<< /Type /StructElem /S /TD /P 6 0 R >>",
            "<< /Type /StructElem /S /TH /P 7 0 R /ID (th1) >>",
            "<< /Type /StructElem /S /TD /P 7 0 R /A << /O /Table /Headers [(th1)] >> >>",
            "<< /Type /StructElem /S /TD /P 7 0 R /A << /O /Table /Headers [(th1) (none)] >> >>",
            "<< /Type /StructElem /S /TD /P 7 0 R >>");

        Assert.Equal(["ISO14289-1:7.5-2", "ISO14289-1:7.5-1"], assertions.Select(a => a.RuleId));
    }

    // Objects 6 onward are given; object 5 is a Document element over the elements that name it as /P.
    private static (List<PreflightAssertion> Assertions, long Steps) EvaluateTableHeaders(params string[] elements)
    {
        var tops = elements.Select((e, i) => (e, number: i + 6)).Where(x => x.e.Contains("/P 5 0 R", StringComparison.Ordinal));
        var document = $"<< /Type /StructElem /S /Document /P 4 0 R /K [{string.Join(' ', tops.Select(x => $"{x.number} 0 R"))}] >>";
        var bytes = BuildUaPdfWithStructTree("<< /Type /StructTreeRoot /K [5 0 R] >>", [document, .. elements]);
        using var reader = PdfReader.Open(bytes);
        var assertions = new List<PreflightAssertion>();
        var context = new PreflightContext(reader, PdfConformance.PdfUA1, assertions);

        new UaTableHeaderRule().Evaluate(context);

        return (assertions, context.TableHeaderSteps);
    }

    // One table of `rows` rows, each TR [header, TD]; object 6 is the Table.
    private static string[] OneTable(int rows, bool scoped, string header = "TH")
    {
        var scope = scoped ? "/A << /O /Table /Scope /Row >>" : "";
        var elements = new List<string>
        {
            $"<< /Type /StructElem /S /Table /P 5 0 R /K [{string.Join(' ', Enumerable.Range(0, rows).Select(r => $"{7 + (3 * r)} 0 R"))}] >>",
        };
        for (var r = 0; r < rows; r++)
        {
            var row = 7 + (3 * r);
            elements.Add($"<< /Type /StructElem /S /TR /P 6 0 R /K [{row + 1} 0 R {row + 2} 0 R] >>");
            elements.Add($"<< /Type /StructElem /S /{header} /P {row} 0 R {scope} >>");
            elements.Add($"<< /Type /StructElem /S /TD /P {row} 0 R >>");
        }

        return [.. elements];
    }
}
