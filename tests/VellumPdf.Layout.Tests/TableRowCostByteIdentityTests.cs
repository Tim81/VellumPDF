// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Output pinned from the build that read the whole table again on every page (#517): tables of the
/// shapes whose per-page scans changed, under each claim.
/// </summary>
public sealed class TableRowCostByteIdentityTests
{
    private static readonly DateTimeOffset s_pinned = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static readonly byte[] s_pinnedId = [.. Enumerable.Range(1, 16).Select(i => (byte)i)];

    private static byte[] Build(string claim)
    {
        using var doc = new Document
        {
            Timestamp = s_pinned,
            DocumentId = s_pinnedId,
            PageSize = new PdfRectangle(0, 0, 300, 140),
            Margins = new EdgeInsets(10),
            Language = "en",
        };
        doc.Info.Title = "t";
        switch (claim)
        {
            case "none": break;
            case "tagged": doc.Tagged = true; break;
            default: doc.Conformance = Enum.Parse<PdfConformance>(claim); break;
        }

        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(File.ReadAllBytes(TableRandomDocuments.DejaVu)), FontSize = 9 };
        TableElement Table(Caption? caption = null) => new() { DefaultCellStyle = style, Caption = caption };

        // Run anchors are looked for because the document holds an anchor.
        doc.Add(new Paragraph("p", style) { Anchor = "p" });

        var spans = Table(new Caption("c"));
        spans.AddHeaderRow().AddCell("H").AddCell("I");
        for (var i = 0; i < 12; i++)
        {
            spans.AddRow().AddCell(new Cell("s" + i) { RowSpan = 2 }).AddCell("x");
            spans.AddRow().AddCell("y");
        }
        doc.Add(spans);

        var headers = Table();
        for (var i = 0; i < 12; i++) headers.AddHeaderRow().AddCell("h" + i).AddCell("b");
        doc.Add(headers);

        var cut = Table();
        for (var i = 0; i < 3; i++)
            cut.AddRow().AddCell(string.Join("\n", Enumerable.Repeat("l", 14))).AddCell("b");
        cut.AddRow().AddCell(new Cell([new TextRun("run", style) { Anchor = "r" }])).AddCell("e");
        doc.Add(cut);

        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    [Theory]
    [InlineData("none", "3FFA75D5BDBFC94A87D7B6D9D6FA42CB0D0C34F8DB8DCC5227EF12986063D502")]
    // #588: tagged saves re-recorded in this file; a line now ends its last word with a space.
    // #285: re-recorded; a table that a page end splits is one Table.
    [InlineData("tagged", "578D291AAF5400D9E5C8990C4BFE10CEAF3AFD7D59093ACA6794E7B484295DAC")]
    [InlineData("PdfA2b", "2416EB3D11945A05B3993756852F1E154275323EC6890C5452AA17E85C853499")]
    [InlineData("PdfA2u", "FAAB0275A81D0D10B7B20769228D30E6576CBAB58C5988C46E03749FEE10F11E")]
    [InlineData("PdfA2a", "6219662E5FD2804F0849553C0F2C14EB981B13350462B1ACB7C2B2B8C1EE76B8")]
    [InlineData("PdfUA1", "07A2F518B53974AA0C9EDB5B29FB4C02CE9B07D86C79C967009B5D00A92FCBA6")]
    public void ATableOfManyPagesIsWrittenAsBefore(string claim, string expected)
    {
        var actual = PlacementLoopSupport.NormalisedSha256(Build(claim), foldToUnicodeLineEnds: true);

        Assert.True(expected == actual, $"{claim}: computed {actual}");
    }
}
