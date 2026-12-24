// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.FontReportSupport;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A Layout document under a PDF/UA-1 claim, with a link, a heading, a list and a second page,
/// writes the same bytes after the Kernel gained the content-kid members of
/// <see cref="PdfStructElem"/> (#604, #569). The hash is of the file with the link tagged through
/// those members (#550).
/// </summary>
public sealed class StructureKidByteIdentityTests
{
    private static byte[] Build()
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.PageSize = new PdfRectangle(0, 0, 300, 300);
        var body = new TextStyle { Font = Standard14.Helvetica, FontSize = 12 };
        var link = new TextStyle { Font = Standard14.Helvetica, FontSize = 12, LinkUri = "https://example.com/" };
        doc.Add(new Heading("Title", body) { Level = 0 });
        doc.Add(new Paragraph("A link to the site", link));
        for (var i = 0; i < 12; i++)
            doc.Add(new Paragraph(ParagraphText(i), body));
        var list = new ListElement();
        list.Add("first", body);
        list.Add("second", body);
        doc.Add(list);
        return Save(doc);
    }

    [Fact]
    public void ALayoutUaDocumentWithALink_keepsItsBytes()
    {
        var actual = NormalisedSha256(Build());
        Assert.True(Expected == actual, $"computed {actual}");
    }

    // #588: tagged saves re-recorded in this file; a line now ends its last word with a space.
    // #285: re-recorded; a paragraph or heading that a page end splits is one element.
    private const string Expected = "9DD9D076BDEDE34D83CA57EC7A434CE7B86F1FB853C4AA164C4CB20C0EE82154";
}
