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
    [InlineData(false, true, "17904E5C99718573029120913EDB2526DD310CF81BD423201F4F00010D92BAC8")]
    [InlineData(true, false, "36720B9A9ED496A6880FAF20944C0A774BE6001F893592184F9E0C4C28E1F4D6")]
    public void TheBytesAreThoseOfTheBase(bool tagged, bool table, string expected) =>
        Assert.Equal(expected, Hash(tagged, table));
}
