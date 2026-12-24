// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Files the BBox of a table (#587) must not change. Only public Layout members that the base has, so the class
/// also compiles there, where its values were recorded.
/// </summary>
public sealed class TableBoundingBoxPinTests
{
    private static string Hash(bool tagged, bool table)
    {
        using var doc = new Document
        {
            PageSize = new PdfRectangle(0, 0, 300, 400),
            Margins = new EdgeInsets(40),
            Timestamp = new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero),
            DocumentId = new byte[16],
        };
        doc.Tagged = tagged;
        doc.Language = "en-US";
        doc.Add(new Paragraph("Before the table."));
        if (table)
        {
            var element = new TableElement { Caption = new Caption("A caption") };
            element.AddHeaderRow().AddCell("h").AddCell("i");
            for (var i = 0; i < 30; i++)
                element.AddRow().AddCell("a").AddCell("b");
            doc.Add(element);
        }

        using var ms = new MemoryStream();
        doc.Save(ms);
        return Convert.ToHexString(SHA256.HashData(ms.ToArray()));
    }

    [Theory]
    [InlineData(false, true, "82CD951B7924982E98E4C625397FE7C21CA7FD1014D44FA6CF4057AE5350960A")]
    [InlineData(true, false, "CA1F59E9C4AB5287A4757F50CE1BBC0F371D660E7A14AC7E9CE287D75D638A72")]
    public void TheBytesAreThoseOfTheBase(bool tagged, bool table, string expected) =>
        Assert.Equal(expected, Hash(tagged, table));
}
