// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.FontReportSupport;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The reports for glyph 0 and for an unembedded font add diagnostics and one ToUnicode entry; they
/// do not change what the save writes otherwise (#592, #593). These pin the bytes of documents that
/// reach the changed drawing sites, hashed after the same normalisation the placement-loop pins
/// use. The hashes are those of a build without the reports, so they move when a change to the
/// library alters what it writes for these documents.
/// </summary>
public sealed class FontReportByteIdentityTests
{
    private static void Pin(string expected, byte[] pdf) =>
        Assert.True(expected == NormalisedSha256(pdf), $"computed {NormalisedSha256(pdf)}");

    private static Document Embedded(PdfConformance c, out TextStyle style, double size = 11)
    {
        var doc = NewDocument(c);
        style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = size };
        return doc;
    }

    // A claim, a default style, and a list and a table that do not use it.
    private static byte[] DefaultFontWithUnstyledListAndTable()
    {
        using var doc = Embedded(PdfConformance.PdfA2u, out var style);
        doc.SetDefaultFont(style);
        doc.Add("Hello");
        var list = new ListElement();
        list.Add("item");
        doc.Add(list);
        var table = new TableElement();
        table.AddRow().AddCell("cell");
        doc.Add(table);
        return Save(doc);
    }

    // The same, with an unstyled paragraph, heading and footer too.
    private static byte[] UnstyledElementsAndFooterUnderAClaim()
    {
        using var doc = Embedded(PdfConformance.PdfA2u, out var style);
        doc.SetDefaultFont(style);
        doc.Add("Hello");
        doc.Add(new Paragraph("para"));
        doc.Add(new Heading("head"));
        var list = new ListElement();
        list.Add("item");
        doc.Add(list);
        var table = new TableElement();
        table.AddRow().AddCell("cell");
        doc.Add(table);
        doc.SetFooter("foot");
        return Save(doc);
    }

    // An empty cell in the default font.
    private static byte[] EmptyUnstyledCell()
    {
        using var doc = Embedded(PdfConformance.PdfA2u, out var style, 12);
        doc.Add(new Paragraph("x", style));
        var table = new TableElement();
        table.AddRow().AddCell("");
        doc.Add(table);
        return Save(doc);
    }

    // Two runs of one font at two sizes: each is selected at its own size.
    private static byte[] TwoSizesOfOneFont()
    {
        using var doc = NewDocument(PdfConformance.None);
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        var p = new Paragraph("ten ", new TextStyle { FontRef = font, FontSize = 10 });
        p.Add("twenty", new TextStyle { FontRef = font, FontSize = 20 });
        doc.Add(p);
        return Save(doc);
    }

    // No claim; Standard 14 and embedded text in every kind of element and in both bands.
    private static byte[] Mixed()
    {
        using var doc = NewDocument(PdfConformance.None);
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        var embedded = new TextStyle { FontRef = font, FontSize = 11 };
        var times = new TextStyle { Font = Standard14.TimesRoman, FontSize = 10 };
        var p = new Paragraph("Standard ", times);
        p.Add("embedded ", embedded);
        p.Add("standard again", times);
        doc.Add(p);
        doc.Add(new Heading("Heading", embedded));
        doc.Add(new Heading("Plain heading"));
        var list = new ListElement { DefaultStyle = embedded };
        list.Add("embedded item");
        doc.Add(list);
        var plainList = new ListElement();
        plainList.Add("plain item");
        doc.Add(plainList);
        var table = new TableElement { DefaultCellStyle = embedded };
        var row = table.AddRow();
        row.AddCell("embedded cell");
        row.AddCell(new Cell("styled cell") { Style = times });
        doc.Add(table);
        doc.SetHeader("header", embedded);
        doc.SetFooter("footer {page}", times);
        return Save(doc);
    }

    [Fact]
    // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
    public void DefaultFontWithUnstyledListAndTable_pinsBytes() => Pin("1E2BAF0BFE0322E4DB66681A0B81FEBB458F3935C1E1CC8A242C3C27F16DF1B9", DefaultFontWithUnstyledListAndTable());

    [Fact]
    // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
    public void UnstyledElementsAndFooterUnderAClaim_pinsBytes() => Pin("36C8ACFC77D466F9E5599EBC08602340609C4CF510EC7B40E9B64A8DC7535C10", UnstyledElementsAndFooterUnderAClaim());

    [Fact]
    // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
    public void EmptyUnstyledCell_pinsBytes() => Pin("8583DAC7FCD1A7F93FCE2F00169C357ABEEB4D4361B31D91C83E07ECE49D34FF", EmptyUnstyledCell());

    [Fact]
    public void TwoSizesOfOneFont_pinsBytes_andWritesAFontOperatorPerSize()
    {
        var pdf = TwoSizesOfOneFont();

        Assert.Equal(["/TT1 10 Tf", "/TT1 20 Tf"], TfLines(pdf));
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("F62D9B42A6EECAA82ED535F4DC6B183E526392BF1CDF2CC77D979E077A95D79E", pdf);
    }

    [Fact]
    // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
    public void MixedNoClaimDocument_pinsBytes() => Pin("419F8FEB97396BD86E363A7CF79187071FA7DBD3AC7CF95AAF772C60AE63F28F", Mixed());

    // The ToUnicode stream is the one place the change moves a byte for a document that draws a
    // missing character, so a projection without it is what must equal the file from before.
    private static readonly Regex ToUnicodeStream = new(
        @"(?<head>\d+ 0 obj\n<<(?:(?!>>).)*?/Length )\d+(?<mid>(?:(?!>>).)*>>\nstream\n)/CIDInit.*?(?<tail>\nendstream)",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static string ProjectionWithoutToUnicode(byte[] pdf)
    {
        var text = ToUnicodeStream.Replace(
            Normalise(pdf), m => m.Groups["head"].Value + "0" + m.Groups["mid"].Value + m.Groups["tail"].Value);
        Assert.DoesNotContain("begincmap", text, StringComparison.Ordinal);
        return Convert.ToHexString(SHA256.HashData(Encoding.Latin1.GetBytes(text)));
    }

    [Fact]
    public void AMissingCharacterDocument_differsOnlyInItsToUnicodeStream()
    {
        using var doc = NewDocument(PdfConformance.PdfA2u);
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        doc.Add(new Paragraph("A ⚹ B \U0001F31F C", new TextStyle { FontRef = font }));

        var pdf = Save(doc);

        Assert.Contains("<0000> <FFFD>", BfcharLines(pdf));
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Assert.True("93571D385F4139474322E05AAA96C3E19DAFAE7D0021B46D4AAFC744748277E5" == ProjectionWithoutToUnicode(pdf), $"computed {ProjectionWithoutToUnicode(pdf)}");
    }
}
