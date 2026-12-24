// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The bytes that tagging the links of table cells under PDF/UA-1 (#550) leaves alone: a table with
/// linked cells under no claim, a tagged document and each PDF/A claim, and a PDF/UA-1 table without
/// a link. The hashes are those of the output before cell links were tagged.
/// </summary>
public sealed class TaggedCellLinkBytePins
{
    private static readonly (string Name, PdfConformance Claim, bool Tagged, bool Linked)[] Modes =
    [
        ("none", PdfConformance.None, false, true),
        ("tagged", PdfConformance.None, true, true),
        ("2a", PdfConformance.PdfA2a, false, true),
        ("2b", PdfConformance.PdfA2b, false, true),
        ("2u", PdfConformance.PdfA2u, false, true),
        ("ua1-nolink", PdfConformance.PdfUA1, false, false),
    ];

    private const string Long = "a link that is long enough to wrap over more than one line of a narrow cell, twice over if it must";

    private static TableElement Table()
    {
        var table = new TableElement();
        table.SetColumnWidths(90, 90);
        return table;
    }

    private static void Build(Document doc, string shape, bool linked)
    {
        var plain = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 11 };
        var uri = linked ? new TextStyle { FontRef = plain.FontRef, FontSize = 11, LinkUri = "https://example.com/a" } : plain;
        var go = linked ? new TextStyle { FontRef = plain.FontRef, FontSize = 11, LinkAnchor = "t" } : plain;
        doc.Add(new Paragraph("target", plain) { Anchor = "t" });

        var table = Table();
        switch (shape)
        {
            case "string":
                table.AddRow().AddCell(new Cell(Long) { Style = uri }).AddCell(new Cell("plain") { Style = plain });
                break;
            case "string-default":
                table = new TableElement { DefaultCellStyle = go };
                table.SetColumnWidths(90);
                table.AddRow().AddCell(new Cell("one\n\ntwo"));
                break;
            case "runs":
                table.AddRow()
                    .AddCell(new Cell([new TextRun("See ", plain), new TextRun(Long, uri)]))
                    .AddCell(new Cell([new TextRun("to ", plain), new TextRun("there", go)]));
                break;
            case "runs-breaks":
                table.AddRow().AddCell(new Cell([new TextRun("one\ntwo\tthree ", plain), new TextRun("four", uri)]));
                break;
            case "cut":
                table.AddRow()
                    .AddCell(new Cell([new TextRun(string.Join(' ', Enumerable.Repeat(Long, 12)), uri)]))
                    .AddCell(new Cell("x") { Style = plain });
                break;
            case "header":
                table.AddHeaderRow()
                    .AddCell(new Cell([new TextRun("head", uri)]))
                    .AddCell(new Cell("h") { Style = go });
                for (var i = 0; i < 40; i++)
                    table.AddRow().AddCell(new Cell("row") { Style = plain }).AddCell(new Cell("row") { Style = plain });
                break;
            case "span":
                table.AddRow()
                    .AddCell(new Cell([new TextRun("spans two rows", uri)]) { RowSpan = 2 })
                    .AddCell(new Cell("a") { Style = plain });
                table.AddRow().AddCell(new Cell("b") { Style = uri });
                table.AddRow().AddCell(new Cell([new TextRun("spans two columns", go)]) { ColSpan = 2 });
                break;
        }

        doc.Add(table);
    }

    [Theory]
    [InlineData("string")]
    [InlineData("string-default")]
    [InlineData("runs")]
    [InlineData("runs-breaks")]
    [InlineData("cut")]
    [InlineData("header")]
    [InlineData("span")]
    public void WhatTaggedCellLinksLeavesAlone_keepsItsBytes(string shape)
    {
        var actual = new StringBuilder();
        foreach (var (name, claim, tagged, linked) in Modes)
        {
            using var doc = NewDocument(claim);
            if (tagged) doc.Tagged = true;
            doc.PageSize = new PdfRectangle(0, 0, 220, 300);
            doc.Margins = new EdgeInsets(20);
            Build(doc, shape, linked);
            using var ms = new MemoryStream();
            doc.Save(ms);
            actual.Append(name).Append(' ').Append(PlacementLoopSupport.NormalisedSha256(ms.ToArray(), foldToUnicodeLineEnds: true)[..16]).Append(';');
        }

        Assert.True(Pins[shape] == actual.ToString(), $"computed {actual}");
    }

    private static readonly Dictionary<string, string> Pins = new(StringComparer.Ordinal)
    {
        // Re-recorded for tagged, 2a and ua1-nolink: #928 ends a tagged line with a space and #939 gives a
        // tagged table a BBox. main gives these bytes too.
        ["string"] = "none 921C1730CB6E723E;tagged C1EA2AA75F4AE8F6;2a 54D7B5F161CCDF10;2b 11C477363F61F0AE;2u 903C56D1CBF790EC;ua1-nolink E919A9160A73794F;",
        // Re-recorded for tagged, 2a and ua1-nolink: #928 ends a tagged line with a space and #939 gives a
        // tagged table a BBox. main gives these bytes too.
        ["string-default"] = "none 3CF114638FE4653E;tagged 38E22DB569A2CB91;2a 152119CC4A24F050;2b 34683D701D5DE80A;2u 7EF736B9B945656C;ua1-nolink FF905EBA9A3352B7;",
        // Re-recorded for tagged, 2a and ua1-nolink: #928 ends a tagged line with a space and #939 gives a
        // tagged table a BBox. main gives these bytes too.
        ["runs"] = "none 4C13B7A738B17C38;tagged 8B924D7312090FC6;2a AE7EE238D75D94B8;2b AE3C987B0918F6A0;2u 8535131CCD1F7E02;ua1-nolink 1A9D15539A1D00A8;",
        // Re-recorded for tagged, 2a and ua1-nolink: #928 ends a tagged line with a space and #939 gives a
        // tagged table a BBox. main gives these bytes too.
        ["runs-breaks"] = "none 41BB23C376C2D21B;tagged D335FA8A2A94A7BA;2a 59D9A1362A99B7C4;2b 1CE19356CEF695DC;2u E5C58005969098E3;ua1-nolink BF30CC612EBA3E12;",
        // Re-recorded for tagged, 2a and ua1-nolink: #928 ends a tagged line with a space and #939 gives a
        // tagged table a BBox. main gives these bytes too.
        ["cut"] = "none 444B94CC030B80C7;tagged 9C34047A616F18C5;2a DE7C751DFE6EFA39;2b 35C63A7D56A83774;2u 8EF711E9ABBD4B64;ua1-nolink B435CF8EE010D3B2;",
        // Re-recorded for tagged, 2a and ua1-nolink: #928 ends a tagged line with a space and #939 gives a
        // tagged table a BBox. main gives these bytes too.
        ["header"] = "none AB4285897A8A57C4;tagged 2C9911113EC0D30E;2a 5EEA4F5A55211E2B;2b 3CE09525BADC432D;2u 0925647E27FE219B;ua1-nolink 5606FBA4C8A73470;",
        // Re-recorded for tagged, 2a and ua1-nolink: #928 ends a tagged line with a space and #939 gives a
        // tagged table a BBox. main gives these bytes too.
        ["span"] = "none EE464FB0A38D19E7;tagged C7C49F18F984557A;2a 9EFF46405A6190AD;2b 84DAC51A25D07367;2u 9AA58BC7E2D86092;ua1-nolink 9825CE052B06EBEB;",
    };
}
