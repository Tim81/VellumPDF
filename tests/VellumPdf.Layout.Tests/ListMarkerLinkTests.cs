// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Layout.Tests;

// The link annotations of a linked list item (#302): the text and a character marker are linked,
// and a marker drawn as a path, or not drawn, is not.
public sealed class ListMarkerLinkTests
{
    [Theory]
    [InlineData(ListStyle.UnorderedDisc, "item", 2)]
    [InlineData(ListStyle.UnorderedDisc, "", 1)]
    [InlineData(ListStyle.UnorderedSquare, "item", 1)]
    [InlineData(ListStyle.UnorderedSquare, "", 0)]
    [InlineData(ListStyle.UnorderedCircle, "item", 1)]
    [InlineData(ListStyle.UnorderedCircle, "", 0)]
    [InlineData(ListStyle.UnorderedNone, "item", 1)]
    [InlineData(ListStyle.UnorderedNone, "", 0)]
    public void AListItemLinksItsTextAndACharacterMarker(ListStyle style, string item, int links)
    {
        Assert.Equal(links, Links(style, item, new TextStyle { LinkUri = "https://example.com" }));
        Assert.Equal(links, Links(style, item, new TextStyle { LinkAnchor = "target" }));
    }

    private static int Links(ListStyle style, string item, TextStyle link)
    {
        using var doc = new LayoutDocument { PageSize = new PdfRectangle(0, 0, 300, 200), Margins = new EdgeInsets(20) };
        var plain = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 10 };
        var text = new TextStyle
        {
            FontRef = Standard14.Helvetica,
            FontSize = 10,
            LinkUri = link.LinkUri,
            LinkAnchor = link.LinkAnchor,
        };
        doc.Add(new Paragraph("target", plain) { Anchor = "target" });
        doc.Add(new ListElement(style) { DefaultStyle = text }.Add(item, text));
        using var ms = new MemoryStream();
        doc.Save(ms);

        return Regex.Matches(Encoding.Latin1.GetString(ms.ToArray()), @"/Subtype\s*/Link\b").Count;
    }
}
