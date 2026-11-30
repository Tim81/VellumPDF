// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using static VellumPdf.Layout.Tests.LinkSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.RunAnchorSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// An anchor on a run (#719): where its destination is written, for every kind of element that
/// holds runs, and what it takes to resolve a link or a page reference to it.
/// </summary>
public sealed class RunAnchorTests
{
    // ── The four acceptance sentences of the issue ────────────────────────────────────────────

    [Fact]
    public void APageReference_toARunInAParagraphThatSplits_printsThePageOfTheRun_notTheParagraphs()
    {
        string Label(bool onRun)
        {
            using var doc = NewPage();
            doc.Add(new Paragraph([new TextRun("See ", C), TextRun.PageReference("r", C)]));
            doc.Add(onRun ? Anchored(40, 20, "r") : new Paragraph(Words(0, 40), C) { Anchor = "r" });
            var shown = Shown(Save(doc));
            return shown.Single(t => t.Length == 1 && char.IsDigit(t[0]));
        }

        // Line 20 is the eighth line of the second page (13 lines a page, after the "See" line).
        Assert.Equal("1", Label(onRun: false));
        Assert.Equal("2", Label(onRun: true));
    }

    [Fact]
    public void TheDestinationOfARun_isTheTopOfItsLine()
    {
        using var doc = NewPage();
        doc.Add(Anchored(8, 5, "r"));

        Assert.Equal(new Dest(0, Top(5)), Where(doc, "r"));
    }

    [Fact]
    public void TheDestinationOfARunOnASplitParagraphsSecondPage_isTheTopOfItsLineOnThatPage()
    {
        using var doc = NewPage();
        doc.Add(Anchored(40, 30, "r"));

        // 13 lines a page: line 30 is the fifth line of the third page.
        Assert.Equal(new Dest(2, Top(30 - (2 * LinesPerPage))), Where(doc, "r"));
    }

    [Fact]
    public void ARunHeldByAnElementToo_isRefusedAsTwoElementsHoldingOneAnchorAre()
    {
        string Message(Action<Document> add)
        {
            using var doc = NewPage();
            add(doc);
            return Assert.Throws<InvalidOperationException>(() => Save(doc)).Message;
        }

        var twoElements = Message(d =>
        {
            d.Add(new Paragraph("a", C) { Anchor = "x" });
            d.Add(new Paragraph("b", C) { Anchor = "x" });
        });
        var runAndElement = Message(d =>
        {
            d.Add(new Paragraph("a", C) { Anchor = "x" });
            d.Add(new Paragraph([new TextRun("b", C) { Anchor = "x" }]));
        });

        Assert.Contains("held by two elements", twoElements, StringComparison.Ordinal);
        Assert.Contains("\"x\"", runAndElement, StringComparison.Ordinal);
        Assert.Contains("Paragraph 0", runAndElement, StringComparison.Ordinal);
        Assert.Contains("Paragraph 1 (run 0)", runAndElement, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", runAndElement, StringComparison.Ordinal);
    }

    // ── The destination is the one the element's own anchor writes, for a run on its first line ──

    [Fact]
    public void ARunOnTheFirstLine_writesTheDestinationOfTheElementsOwnAnchor()
    {
        foreach (var kind in new[] { "paragraph", "heading", "item", "child", "note" })
        {
            using var control = NewPage();
            using var run = NewPage();
            control.DrawNestedListLevels = run.DrawNestedListLevels = true;
            Build(control, kind, anchorTheElement: true);
            Build(run, kind, anchorTheElement: false);

            Assert.Equal(Dests(Save(control))["t"], Dests(Save(run))["t"]);
        }

        static void Build(Document doc, string kind, bool anchorTheElement)
        {
            var name = anchorTheElement ? "t" : null;
            var runAnchor = anchorTheElement ? null : "t";
            doc.Add(new Paragraph("filler", C));
            TextRun[] Runs() => [new TextRun("lead ", C) { Anchor = runAnchor }, new TextRun("tail", C)];
            switch (kind)
            {
                case "paragraph":
                    doc.Add(new Paragraph(Runs()) { Anchor = name });
                    break;
                case "heading":
                    doc.Add(new Heading(Runs()) { Anchor = name });
                    break;
                case "item":
                    doc.Add(new ListElement().Add(new ListItem(Runs()) { Anchor = name }));
                    break;
                case "child":
                    var parent = new ListItem("parent");
                    parent.AddChild(new ListItem(Runs()) { Anchor = name });
                    doc.Add(new ListElement().Add(parent));
                    break;
                default:
                    doc.Add(new NoteBlock().Add(new Paragraph(Runs()) { Anchor = name }));
                    break;
            }
        }
    }

    [Fact]
    public void ADocumentWithRunAnchors_drawsTheContentOfTheSameDocumentWithoutThem_andDiffersOnlyInTheDestinations()
    {
        byte[] Build(bool anchors)
        {
            using var doc = NewPage();
            doc.Add(anchors ? Anchored(30, 14, "r") : new Paragraph(Words(0, 30), C));
            return Save(doc);
        }

        var without = Content(Build(false));
        var with = Content(Build(true));

        Assert.Equal(without, with);
        Assert.NotEqual(Build(false), Build(true));
    }

    // ── Every container that holds runs ───────────────────────────────────────────────────────

    // The words are drawn one to a line in every container at this width, so the line of word k is
    // known, and the file says where it was drawn.
    private const double Wide = 220;

    private static TextRun[] RunsOf(int count, int at, string name, TextStyle? style = null)
    {
        var s = style ?? C;
        return
        [
            new TextRun(Words(0, at), s),
            new TextRun(Words(at, at + 1), s) { Anchor = name },
            new TextRun(Words(at + 1, count), s),
        ];
    }

    private static Document Container(string kind, int count, int at, int filler = 0)
    {
        var doc = NewPage(width: Wide);
        if (filler > 0) doc.Add(new Paragraph(Words(100, 100 + filler), C));
        var runs = RunsOf(count, at, "r");
        switch (kind)
        {
            case "paragraph":
                doc.Add(new Paragraph(runs));
                break;
            case "heading":
                doc.Add(new Heading(runs));
                break;
            case "item":
                doc.Add(new ListElement().Add(new ListItem(runs)));
                break;
            case "child":
                var parent = new ListItem("parent");
                parent.AddChild(new ListItem(runs));
                doc.Add(new ListElement().Add(parent));
                break;
            case "deep":
                doc.DrawNestedListLevels = true;
                var top = new ListItem("top");
                var middle = new ListItem("middle");
                middle.AddChild(new ListItem(runs));
                top.AddChild(middle);
                doc.Add(new ListElement().Add(top));
                break;
            case "cell":
                var table = new TableElement { DefaultCellStyle = C }.SetColumnWidths(180);
                table.AddRow().AddCell(new Cell(runs));
                doc.Add(table);
                break;
            case "note":
                doc.Add(new NoteBlock().Add(new Paragraph(runs)));
                break;
            default:
                throw new ArgumentException(kind);
        }

        return doc;
    }

    public static TheoryData<string, int> EveryKindAtEveryPlace()
    {
        var data = new TheoryData<string, int>();
        foreach (var kind in new[] { "paragraph", "heading", "item", "child", "deep", "cell", "note" })
            foreach (var at in new[] { 0, 1, 11, 12, 13, 14, 25, 26, 27, 39 })
                data.Add(kind, at);
        return data;
    }

    [Theory]
    [MemberData(nameof(EveryKindAtEveryPlace))]
    public void ARunInAnyContainer_isAtTheLineItsFirstWordIsDrawnOn(string kind, int at)
    {
        using var doc = Container(kind, 40, at);

        AssertAt(LinkSupport.Save(doc), "r", Word(at));
    }

    [Theory]
    [InlineData("paragraph", 3)]
    [InlineData("heading", 5)]
    [InlineData("item", 4)]
    [InlineData("cell", 6)]
    [InlineData("note", 2)]
    public void ARunInAContainerThatStartsPartWayDownThePage_isAtItsLine(string kind, int filler)
    {
        using var doc = Container(kind, 30, 17, filler);

        AssertAt(LinkSupport.Save(doc), "r", Word(17));
    }
}
