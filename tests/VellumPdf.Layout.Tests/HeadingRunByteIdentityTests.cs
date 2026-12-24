// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A numbered document that sets neither <c>Heading.Numbering</c> nor <c>HeadingNumbering.Prefix</c>
/// writes the bytes it wrote before those existed (#1055). Each shape has headings on three levels, a
/// table of contents, heading and caption references, and captions counted per chapter. The hashes
/// were recorded on origin/main at 3a557f19, before the change.
/// </summary>
public sealed class HeadingRunByteIdentityTests
{
    private static Document Shape(string numbering, bool tagged, PdfConformance claim)
    {
        var doc = Page();
        doc.Tagged = tagged;
        doc.Language = "en-US";
        doc.Info.Title = "Runs";
        doc.Conformance = claim;
        var body = new TextStyle { FontRef = doc.LoadTrueTypeFont(PreformattedSupport.DejaVuPath), FontSize = 10 };
        doc.HeadingNumbering = numbering == "default"
            ? new HeadingNumbering()
            : new HeadingNumbering
            {
                Formats = [NumberingFormat.UpperRoman, NumberingFormat.LowerAlpha, NumberingFormat.Decimal],
                Start = 2,
                Separator = "-",
                TitleSeparator = " : ",
                Suffix = ".",
            };
        doc.CaptionNumbering = new CaptionNumbering
        {
            Tables = new CaptionCounter { Label = "Table", Suffix = ":", ChapterLevel = 0 },
        };

        Heading H(string text, int level, string anchor) => new(text, body) { Level = level, Anchor = anchor };
        TableElement Table(string anchor)
        {
            var table = new TableElement { DefaultCellStyle = body, Caption = new Caption("Data", body), Anchor = anchor };
            table.SetColumnWidths(200);
            table.AddRow().AddCell("cell");
            return table;
        }

        doc.Add(new TableOfContents { EntryStyle = body });
        doc.Add(new PageBreak());
        doc.Add(H("Alpha", 0, "a"));
        doc.Add(H("Alpha one", 1, "a1"));
        doc.Add(H("Alpha one one", 2, "a11"));
        doc.Add(Table("t1"));
        doc.Add(new PageBreak());
        doc.Add(H("Beta", 0, "b"));
        doc.Add(H("Beta one", 1, "b1"));
        doc.Add(Table("t2"));
        doc.Add(new Paragraph(
        [
            new TextRun("See ", body), TextRun.HeadingReference("a11", body),
            new TextRun(", ", body), TextRun.HeadingReference("b1", body, includeTitle: true),
            new TextRun(" and ", body), TextRun.CaptionReference("t2", body),
        ]));
        return doc;
    }

    private static readonly Dictionary<string, string> Recorded = new(StringComparer.Ordinal)
    {
        ["default|untagged|None"] = "48B7A05243D5D919D50A2FD5F69157876D05C91DD04AE2222FC86947B6F67C24",
        ["default|tagged|None"] = "C6ECA94DBEB3EB074AA860E8D5CE1A1BB057D7136423A22B49CA3B12EAD0F3BE",
        ["default|untagged|PdfA2u"] = "9032117B3CCB474A55B6CB3FDEDC6C53D7FC58C59B1D0BCCABEEBC7BC672B590",
        ["default|tagged|PdfA2u"] = "8374A2F531D4B6C789C2FAF7CA13EB64FC6206C211CB4D5FEA0CC6B2A7DF948C",
        ["set|untagged|None"] = "10AD46012411F2DA512D01E768389A82D6931E3A930873A105C92AF9F886C905",
        ["set|tagged|None"] = "F7CA113451026FE10B4B7D0692284EF40B963E65DBAE8A661C86A341E7E071D4",
        ["set|untagged|PdfA2u"] = "DF1AC9177015B601EA4866350D44238AD1252B8A9142966EAE66EC9EAD48912C",
        ["set|tagged|PdfA2u"] = "B0AF4305CC0AF88154A0D22029C34DEF2793F5EE17D50EDE0B28B89659999E90",
    };

    public static TheoryData<string> Cells() => [.. Recorded.Keys];

    [Theory]
    [MemberData(nameof(Cells))]
    public void ANumberedDocumentWithoutRunsOrPrefix_writesTheBytesItWroteBefore(string key)
    {
        var parts = key.Split('|');
        using var doc = Shape(parts[0], parts[1] == "tagged", Enum.Parse<PdfConformance>(parts[2]));
        var pdf = Save(doc);

        // The shape holds a contents table, and the numbers its references print are in the file.
        Assert.Contains("/Dests", System.Text.Encoding.Latin1.GetString(pdf), StringComparison.Ordinal);
        var content = string.Concat(PreformattedSupport.PageContents(pdf));
        foreach (var number in parts[0] == "default" ? new[] { "1.1.1", "2.1 Beta one" } : ["II-b-2", "III-b : Beta one"])
            Assert.Contains(PreformattedSupport.HexOf(PreformattedSupport.DejaVuPath, number).Trim('<', '>'), content, StringComparison.Ordinal);

        var actual = Convert.ToHexString(SHA256.HashData(pdf));
        Assert.True(Recorded[key] == actual, $"{key}: the file hashes to {actual}, recorded {Recorded[key]}");
    }
}
