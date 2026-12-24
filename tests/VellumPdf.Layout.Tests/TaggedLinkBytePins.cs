// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The bytes that tagging links under PDF/UA-1 (#550) leaves alone: a document with links under no
/// claim, a tagged document and each PDF/A claim, and a PDF/UA-1 document without a link. The hashes
/// are those of the output before links were tagged, except where #588 recorded them again (a tagged
/// file now ends the last word of a line with a space) and #285 (a paragraph that splits is one
/// element).
/// </summary>
public sealed class TaggedLinkBytePins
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

    private const string Long = "a link that is long enough to wrap over more than one line of a narrow page, twice over if it must";

    private static void Build(Document doc, string shape, bool linked)
    {
        var plain = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 11 };
        var uri = linked ? plain.With("https://example.com/a", null) : plain;
        var go = linked ? plain.With(null, "t") : plain;
        if (linked || shape is "heading") doc.Add(new Paragraph("target", plain) { Anchor = "t" });

        switch (shape)
        {
            case "paragraph":
                doc.Add(new Paragraph([new TextRun("See ", plain), new TextRun(Long, uri), new TextRun(" and ", plain), new TextRun("here", go)]));
                break;
            case "justified":
                doc.Add(new Paragraph([new TextRun("See ", plain), new TextRun(Long, uri), new TextRun(" and then some more text to fill", plain)]) { Alignment = HorizontalAlignment.Justify });
                break;
            case "heading":
                doc.Add(new Heading([new TextRun(Long, uri)]) { Level = 0 });
                break;
            case "list":
                var list = new ListElement { Caption = new Caption([new TextRun("list ", plain), new TextRun("caption", go)]) };
                list.Add(new ListItem([new TextRun("item ", plain), new TextRun("link", uri)]));
                list.Add(new ListItem("styled", uri));
                doc.Add(list);
                break;
            case "note":
                doc.Add(new NoteBlock().Add(new Paragraph([new TextRun(Long, go)])));
                break;
            case "anchored":
                doc.Add(new AnchoredBlock(150).Add(new Paragraph([new TextRun("boxed ", plain), new TextRun("link", uri)])));
                break;
            case "pageref":
                doc.Add(new Paragraph(linked
                    ? [new TextRun("page ", plain), TextRun.PageReference("t", plain)]
                    : [new TextRun("page 1", plain)]));
                break;
            case "tabs":
                doc.Add(new Paragraph([new TextRun("title", uri), new TextRun("\t", uri), new TextRun("12", uri)])
                {
                    TabStops = [new TabStop(150, TabAlignment.Right, TabLeader.Dots)],
                });
                break;
            case "pages":
                for (var i = 0; i < 4; i++)
                    doc.Add(new Paragraph([new TextRun(string.Join(' ', Enumerable.Repeat(Long, 5)), uri)]));
                break;
            case "footer":
                doc.Footer = new RunningBand("footer {page}", uri);
                doc.Add(new Paragraph("body", plain));
                break;
        }
    }

    [Theory]
    [InlineData("paragraph")]
    [InlineData("justified")]
    [InlineData("heading")]
    [InlineData("list")]
    [InlineData("note")]
    [InlineData("anchored")]
    [InlineData("pageref")]
    [InlineData("tabs")]
    [InlineData("pages")]
    [InlineData("footer")]
    public void WhatTaggedLinksLeavesAlone_keepsItsBytes(string shape)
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
        ["paragraph"] = "none B323F2654B3802E2;tagged E57D15DF86FE2783;2a 14B37C7734512A26;2b E16A37E63CC55414;2u C13F9407F9E4FC09;ua1-nolink D69D6F787D2ABD73;",
        ["justified"] = "none E45F634FA03B7802;tagged E8196F10C1D505D8;2a C16ADCD691270B74;2b 2A382FC08C0CA27F;2u 74A5B0ED222FB050;ua1-nolink EC05A2425C9B6E48;",
        ["heading"] = "none A02CE1D5D657E690;tagged 5F509238BC5162AE;2a 39F09A16AF61CF1A;2b 141F2DB20BC67C93;2u E29FBEE6932EE842;ua1-nolink 59B6B5403E479F1E;",
        ["list"] = "none 0E92C7DBEBB0571C;tagged 5B46AC385A8AD2D9;2a A5E5154640CB4745;2b 7EA77DB7B57E3973;2u B80471659DF2C164;ua1-nolink F3240E6120FCADB0;",
        ["note"] = "none 0010272C0B9A12B5;tagged D3ADAE551D514631;2a 7A1C89FD53EB610C;2b 9BC96AFEC316EA5C;2u DCD7EC0C563BBEB2;ua1-nolink 93A7D9FD74960838;",
        ["anchored"] = "none 75EF81BB12813569;tagged 625663184B00C736;2a 3E5B66FB630C9A16;2b 6D0BC898F66DC22B;2u EE49B4C2053B99F5;ua1-nolink BA4FBE5A0E914E89;",
        ["pageref"] = "none E7AC16ABEFA06CB5;tagged C3C85414159DD53F;2a 6D037FEF2420E04F;2b CF7447855FE875F1;2u 17DCCA5C44E988E9;ua1-nolink CF80FD6FA9C7B074;",
        ["tabs"] = "none 4F99D06D2FEB070F;tagged FDD8D4C793F8B7A5;2a B461F21E18506720;2b 627C5F7E6DBFDB15;2u 1328441A11FE0055;ua1-nolink 4ADEA05FE21C24D3;",
        ["pages"] = "none 34E5A9E625CEA200;tagged D3712858142EA34C;2a 69BF369DC23F6D8B;2b 9C739281DA9B6D97;2u F4A1386946AE656C;ua1-nolink 47890CD2F9411CB0;",
        ["footer"] = "none 3AEA02B8848420D0;tagged D12B0852BF190BDE;2a 639FE7825F6B9DAC;2b 84AA4EC2E1A03B84;2u 9BC9E3FC082C14E3;ua1-nolink 2DACEDF72F04D6FD;",
    };
}

file static class PinStyle
{
    internal static TextStyle With(this TextStyle style, string? uri, string? anchor) =>
        new() { FontRef = style.FontRef, FontSize = style.FontSize, LinkUri = uri, LinkAnchor = anchor };
}
