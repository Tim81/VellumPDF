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
    [InlineData("none", "431DE8E3F8DB742F61E2E7B63183C928B64EA4E896546D1EE320E462DA709797")]
    [InlineData("tagged", "590890561CF9EAACF2EE2A47DE17DB7BFAD9FEAF116F5433656FE3BA26B657DE")]
    [InlineData("PdfA2b", "F205E99E4E9E228D318E4BFFBB57EEED794759C59330F3A1D38D9C5312AA052D")]
    [InlineData("PdfA2u", "117012692BE02415A8DB67222A6683B85696FAB082B788F95000A4E9EA6FC37C")]
    [InlineData("PdfA2a", "CF551EDA19F53F56B2A1F52F0E56BFFCFB3F4CCF3424ACCB2CA8E5BF415BF802")]
    [InlineData("PdfUA1", "533C7F11F5801F4B8456A1AA632F563DCF7B23518FED1810227B851B78ABD072")]
    public void ATableOfManyPagesIsWrittenAsBefore(string claim, string expected)
    {
        var actual = PlacementLoopSupport.NormalisedSha256(Build(claim), foldToUnicodeLineEnds: true);

        Assert.True(expected == actual, $"{claim}: computed {actual}");
    }
}
