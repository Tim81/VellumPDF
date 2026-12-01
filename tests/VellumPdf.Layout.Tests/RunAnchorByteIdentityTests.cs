// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #719 pins for documents that hold no run anchor: the bytes after normalisation. Each value was
/// recorded on the commit before run anchors existed, with the same test bodies, so a difference
/// means a document that names no run came out differently. The bodies use no member of
/// <see cref="TextRun.Anchor"/>, which is why they also compile there.
/// </summary>
public sealed class RunAnchorByteIdentityTests
{
    private static void Pin(string expected, string actual) =>
        Assert.True(expected == actual, $"computed {actual}");

    private static Document NewDoc()
    {
        var doc = new Document
        {
            PageSize = new PdfRectangle(0, 0, 220, 200),
            Margins = new EdgeInsets(20),
            Timestamp = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero),
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
        };
        doc.Footer = new RunningBand("{page} of {pages}");
        return doc;
    }

    private static string Hash(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return NormalisedSha256(ms.ToArray());
    }

    private static string Text(int count, string tag) =>
        string.Join(' ', Enumerable.Range(1, count).Select(i => tag + i.ToString(CultureInfo.InvariantCulture) + "word"));

    private static TextStyle Link(string name) => new() { Font = Body.Font, FontSize = 12, LinkAnchor = name };

    [Fact]
    public void ParagraphsHeadingsAndListsWithElementAnchors_pinBytes()
    {
        using var doc = NewDoc();
        doc.Add(new Paragraph(
        [
            new TextRun("See page ", Body),
            TextRun.PageReference("deep", Body),
            new TextRun(" and ", Body),
            new TextRun("the list", Link("lst")),
            new TextRun(". " + Text(30, "a"), Body),
        ]));
        doc.Add(new Heading("A heading", Body) { Anchor = "h" });
        doc.Add(new Paragraph(Text(60, "b"), Body) { Anchor = "p" });
        var top = new ListItem("top " + Text(8, "c"));
        var child = new ListItem("child " + Text(8, "d")) { Anchor = "deep" };
        child.AddChild(new ListItem("grandchild " + Text(6, "e")));
        top.AddChild(child);
        doc.Add(new ListElement { Anchor = "lst" }.Add(top).Add(new ListItem(Text(40, "f"))));

        Pin("7DE2713D32800B68EF3FAB649A40710E58868F20A990F9791F6360F11E5D238F", Hash(doc));
    }

    [Fact]
    public void TablesWithRunCellsTabsRowSpansAndAHeader_pinBytes()
    {
        using var doc = NewDoc();
        var table = new TableElement { DefaultCellStyle = Body, Anchor = "t" }.SetColumnWidths(90, 90);
        table.AddHeaderRow().AddCell("Head one").AddCell("Head two");
        for (var r = 0; r < 12; r++)
        {
            var row = table.AddRow();
            row.AddCell(new Cell([new TextRun("row " + r + " ", Body), new TextRun(Text(7, "g"), Body)]));
            row.AddCell(r % 4 == 0 ? new Cell("tab\there\nnext line " + r) : new Cell(Text(5, "h")));
        }

        var span = table.AddRow();
        span.AddCell(new Cell(Text(9, "i")) { RowSpan = 2 });
        span.AddCell("beside");
        table.AddRow().AddCell("under");
        doc.Add(table);

        Pin("C6056B23FF5C36EDEB7AADB052462954F8F880D9685889472993308C4D19BDC9", Hash(doc));
    }

    [Fact]
    public void ANoteBlockNextToALinkAndAPageBreak_pinBytes()
    {
        using var doc = NewDoc();
        doc.Add(new NoteBlock().Add(new Paragraph(Text(25, "j"), Body) { Anchor = "n" }));
        doc.Add(new Paragraph([new TextRun("Go to ", Body), new TextRun("the note", Link("n")), new TextRun(" now.", Body)]));
        doc.Add(new PageBreak());
        doc.Add(new Paragraph(Text(50, "k"), Body));

        Pin("AF5929286FB355B6EAE4FA3EFF26974B0D3D05E3B924B5C3AA3F6B9FCD6F69A1", Hash(doc));
    }
}
