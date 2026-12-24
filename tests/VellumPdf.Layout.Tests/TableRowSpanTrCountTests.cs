// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements.Table;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// <c>/RowSpan</c> counts rows of the enclosing table (ISO 32000-1:2008, 14.8.5.7, Table 349),
/// and a row that draws no cell gets no <c>TR</c> (#489). Each case reads the saved file.
/// </summary>
public sealed class TableRowSpanTrCountTests
{
    private static readonly DateTimeOffset s_pinned = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static readonly byte[] s_pinnedId = [.. Enumerable.Range(1, 16).Select(i => (byte)i)];

    internal static byte[] Build(string shape, string claim)
    {
        using var doc = new Document
        {
            Timestamp = s_pinned,
            DocumentId = s_pinnedId,
            PageSize = new PdfRectangle(0, 0, 300, 100),
            Margins = new EdgeInsets(10),
            Language = "en-US",
        };
        doc.Info.Title = "t";
        if (claim == "tagged") doc.Tagged = true;
        else
        {
            doc.Tagged = true;
            doc.Conformance = Enum.Parse<PdfConformance>(claim);
        }

        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(File.ReadAllBytes(TableRandomDocuments.DejaVu)), FontSize = 9 };
        var t = new TableElement { DefaultCellStyle = style };
        t.SetColumnWidths(140, 140);
        Fill(t, shape);
        doc.Add(t);

        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static Cell Span(string text, int rows, int columns = 1) => new(text) { RowSpan = rows, ColSpan = columns };

    private static void Two(TableElement t, string a = "x", string b = "y") => t.AddRow().AddCell(a).AddCell(b);

    private static void Fill(TableElement t, string shape)
    {
        switch (shape)
        {
            case "one cell over a row":
                t.AddRow().AddCell(Span("A", 2, 2));
                t.AddRow();
                Two(t);
                break;
            case "two cells over a row":
                t.AddRow().AddCell(Span("A", 2)).AddCell(Span("B", 2));
                t.AddRow();
                Two(t);
                break;
            case "two rows covered":
                t.AddRow().AddCell(Span("A", 3, 2));
                t.AddRow();
                t.AddRow();
                Two(t);
                break;
            case "rows left out inside a span":
                t.AddRow().AddCell(Span("A", 4)).AddCell(Span("B", 2));
                t.AddRow();
                t.AddRow().AddCell("c");
                t.AddRow();
                Two(t);
                break;
            case "span past the last row":
                t.AddRow().AddCell(Span("A", 3, 2));
                t.AddRow();
                break;
            case "header rows only covered":
                t.AddHeaderRow().AddCell(Span("H", 2, 2));
                t.AddHeaderRow();
                for (var i = 0; i < 9; i++) Two(t);
                break;
            case "header over a data row":
                t.AddHeaderRow().AddCell(Span("H", 2, 2));
                t.AddRow();
                for (var i = 0; i < 9; i++) Two(t);
                break;
            case "groups over page breaks":
                for (var i = 0; i < 8; i++)
                {
                    t.AddRow().AddCell(Span("A", 2, 2));
                    t.AddRow();
                    Two(t);
                }
                break;
            case "after a cut row":
                Two(t, string.Join("\n", Enumerable.Repeat("l", 12)));
                t.AddRow().AddCell(Span("A", 2, 2));
                t.AddRow();
                Two(t);
                break;
            case "one column covered":
                for (var i = 0; i < 8; i++)
                {
                    t.AddRow().AddCell(Span("A", 2)).AddCell("x");
                    t.AddRow().AddCell("y");
                }
                break;
            case "header over one column":
                t.AddHeaderRow().AddCell(Span("H", 2)).AddCell("I");
                t.AddHeaderRow().AddCell("J");
                for (var i = 0; i < 9; i++) Two(t);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(shape));
        }
    }

    private static int Occurrences(string haystack, string needle) => haystack.Split(needle).Length - 1;

    private static string Flatten(byte[] pdf) => System.Text.RegularExpressions.Regex.Replace(
        System.Text.Encoding.Latin1.GetString(pdf), @"\s+", " ");

    public static TheoryData<string, string> ShapesAndClaims()
    {
        var data = new TheoryData<string, string>();
        foreach (var shape in Shapes)
            foreach (var claim in new[] { "tagged", "PdfA2a", "PdfUA1" })
                data.Add(shape, claim);
        return data;
    }

    internal static readonly string[] Shapes =
    [
        "one cell over a row", "two cells over a row", "two rows covered", "rows left out inside a span",
        "span past the last row", "header rows only covered", "header over a data row",
        "groups over page breaks", "after a cut row", "one column covered", "header over one column",
    ];

    /// <summary>
    /// The number of TR elements, and of <c>/RowSpan</c> entries by value. A cell that covers one TR
    /// carries none.
    /// </summary>
    [Theory]
    [MemberData(nameof(ShapesAndClaims))]
    public void RowSpan_countsTheTrElementsTheCellCovers(string shape, string claim)
    {
        var pdf = Flatten(Build(shape, claim));

        var trs = Occurrences(pdf, "/S /TR");
        var spans = string.Join(",", System.Text.RegularExpressions.Regex.Matches(pdf, @"/RowSpan (\d+)")
            .Select(m => m.Groups[1].Value));
        var (expectedTrs, expectedSpans) = shape switch
        {
            "one cell over a row" or "two cells over a row" or "two rows covered" => (2, ""),
            "rows left out inside a span" => (3, "2"),
            "span past the last row" => (1, ""),
            "header rows only covered" => (HeaderPages + 9, ""),
            "header over a data row" => (HeaderPages + 9, ""),
            "groups over page breaks" => (16, ""),
            "after a cut row" => (3, ""),
            "one column covered" => (16, "2,2,2,2,2,2,2,2"),
            // Two header rows on each of five pages, and a TR under the span on each of them.
            _ => (19, "2,2,2,2,2"),
        };

        Assert.Equal((expectedTrs, expectedSpans), (trs, spans));
    }

    // The pages the header shapes take, each of which draws the header rows again.
    private const int HeaderPages = 3;

    /// <summary>Output pinned before the change, for tables where each row under a span draws a cell.</summary>
    [Theory]
    [InlineData("one column covered", "tagged", "EBBA72CCF945D97177EFC1CE3650174DFBBB24F0377EB8324159EFB05FD2A6AC")]
    [InlineData("one column covered", "PdfA2a", "C6B2D8F10F98FA1D8955568507BE84FDF295A304AC49B2331E78F0E5D6151393")]
    [InlineData("one column covered", "PdfUA1", "C9A4A6FB75C52CC1B146CF33AB30B63C94A5FB95813F09E41A01E0CD0CCA64A9")]
    [InlineData("header over one column", "tagged", "70BAD2E7B33C24139BA1F4890E922D37F40F9C844E43A1753177D563E940EAF5")]
    [InlineData("header over one column", "PdfA2a", "49FB4C2789CDE9807739B64F6D752EE9AB79CD3D6C02C7525400DB4A65487D96")]
    [InlineData("header over one column", "PdfUA1", "EF0EC6B8F11BCCD2A2FAA0CB76E73E1041A041C23FB1880F844E7F827F449E2C")]
    public void ATableWithNoRowLeftOutUnderASpanIsWrittenAsBefore(string shape, string claim, string expected)
    {
        var actual = PlacementLoopSupport.NormalisedSha256(Build(shape, claim), foldToUnicodeLineEnds: true);

        Assert.True(expected == actual, $"{shape}/{claim}: computed {actual}");
    }
}
