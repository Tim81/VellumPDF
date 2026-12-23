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
/// <see cref="PdfStructElem"/> (#604, #569). The hash was recorded again for #550, which tags the
/// link with those members.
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

    private const string Expected = "26DEF3E93BEFF976855B6696A75058A4E0045006CEEB3245ECE9F3C11D6B1FDE";
}
