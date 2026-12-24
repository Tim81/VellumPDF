// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Images;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #306 pins for documents that use none of the keep members: the bytes after normalisation. Each
/// value was recorded on the commit before the keep rules existed, with the same test bodies, so a
/// difference means a document that asks for no keep came out differently. These bodies use no
/// keep member, which is why they also compile there.
/// </summary>
public sealed class KeepRulesByteIdentityTests
{
    private static void Pin(string expected, string actual) =>
        Assert.True(expected == actual, $"computed {actual}");

    private static Document NewDoc(bool footer = false)
    {
        var doc = new Document
        {
            PageSize = new PdfRectangle(0, 0, 300, 200),
            Margins = new EdgeInsets(20),
            Timestamp = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero),
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
        };
        if (footer) doc.Footer = new RunningBand("{page} of {pages}");
        return doc;
    }

    private static Paragraph Lines(string tag, int count) =>
        new(string.Join('\n', Enumerable.Range(1, count).Select(i => tag + i.ToString(CultureInfo.InvariantCulture))), Body);

    private static string Hash(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        var bytes = ms.ToArray();
        return $"{NormalisedSha256(bytes)} pages={PageCount(bytes)}";
    }

    [Fact]
    public void StrandedHeading_isStillTheLastLineOfPage1()
    {
        using var doc = NewDoc();
        doc.Add(Lines("f", 10));
        doc.Add(new Heading("HeadA", Body));
        doc.Add(new Paragraph("BodyA", Body));

        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("DA64E466890138A34169CBFBEFF9D4C069B162CCEEC678934EE21185BE3571CB pages=2", Hash(doc));
    }

    [Fact]
    public void Orphan_isStillOneLineOnPage1()
    {
        using var doc = NewDoc();
        doc.Add(Lines("f", 10));
        doc.Add(Lines("o", 3));

        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("D74DCFA867F7A257764F6CA0CED5C68C6D781FEEE63185AF844E448F320DB84E pages=2", Hash(doc));
    }

    [Fact]
    public void ADocumentOfEveryElementKind_withBandsAndMirroredMargins_pinsBytes()
    {
        using var doc = NewDoc(footer: true);
        doc.MirrorMargins = true;
        doc.Tagged = true;
        doc.Add(Lines("f", 9));
        doc.Add(new Heading("A heading", Body) { Anchor = "h" });
        doc.Add(new Paragraph(ParagraphText(1), Body));
        doc.Add(new PageBreak { Recto = true });
        var table = new TableElement();
        for (var r = 0; r < 12; r++)
            table.AddRow().AddCell($"Row {r}").AddCell("cell");
        doc.Add(table);
        var list = new ListElement(ListStyle.OrderedDecimal);
        for (var i = 0; i < 8; i++)
            list.Add($"Item {i} of the list", Body);
        doc.Add(list);
        doc.Add(new LayoutImage(PngImageLoader.Load(PdfTestUtil.CreateMinimalRgbPng())) { Width = 40, Height = 40 });
        doc.Add(new Paragraph(ParagraphText(2), Body) { BreakBefore = PageBreakMode.Page });
        doc.Add(new LineSeparator());

        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        // #587: re-recorded for the Figure BBox. With that switched off, this build gave the old digest.
        // #588: tagged saves re-recorded in this file; a line now ends its last word with a space.
        // #285: re-recorded; a table that a page end splits is one Table.
        Pin("FB0F1FA91392346B69A87A59057FA134DE283F579D49F0777325FA65FABDFE38 pages=7", Hash(doc));
    }
}
