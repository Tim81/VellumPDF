// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering.Table;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>A link in a table cell under PDF/UA-1 (ISO 32000-1, 14.8.4.4.2; ISO 14289-1, 7.18).</summary>
public sealed class TaggedCellLinkTests
{
    private const string U = "https://example.com/a";

    private sealed record Styles(TextStyle Plain)
    {
        internal TextStyle Uri(string uri) => new() { FontRef = Plain.FontRef, FontSize = Plain.FontSize, LinkUri = uri };

        internal TextStyle Anchor(string name) => new() { FontRef = Plain.FontRef, FontSize = Plain.FontSize, LinkAnchor = name };
    }

    private static TableElement Table(params double[] widths)
    {
        var table = new TableElement();
        table.SetColumnWidths(widths);
        return table;
    }

    private static (byte[] Bytes, TaggedLinkSupport Read) Save(Action<Document, Styles> build, double height = 300)
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.PageSize = new PdfRectangle(0, 0, 360, height);
        doc.Margins = new EdgeInsets(20);
        build(doc, new Styles(new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 11 }));
        using var ms = new MemoryStream();
        doc.Save(ms);
        return (ms.ToArray(), new TaggedLinkSupport(ms.ToArray()));
    }

    private static void RefusedAtDraw(Action<Document, Styles> build) =>
        Assert.Contains(
            "This document cannot be saved again",
            Assert.Throws<InvalidOperationException>(() => Save(build)).Message);

    private static string[] Contents(TaggedLinkSupport read) =>
        [.. read.Annotations().Select(a => read.Contents(a)!)];

    // Every annotation has one Link element, which names it.
    private static void EveryAnnotationHasItsLink(TaggedLinkSupport read) =>
        Assert.Equal(
            read.Annotations().Select(a => $"obj:{a}").Order(),
            read.LinkElements().SelectMany(l => read.Kids(l).Where(k => k.StartsWith("obj:", StringComparison.Ordinal))).Order());

    [Fact]
    public void ALinkedRunStandsInTheCellsParagraphBetweenTheTextAroundIt()
    {
        var (_, read) = Save((d, s) =>
        {
            var table = Table(300);
            table.AddRow().AddCell(new Cell([new("a ", s.Plain), new("link", s.Uri(U)), new(" z", s.Plain)]));
            d.Add(table);
        });

        var link = Assert.Single(read.LinkElements());
        Assert.Equal(["mcid", "obj:" + Assert.Single(read.Annotations())], read.Kids(link));
        var paragraph = Assert.Single(read.Elements("P"), p => read.Kids(p).Contains("Link"));
        Assert.Equal(["mcid", "Link", "mcid"], read.Kids(paragraph));
        var cell = Assert.Single(read.Elements("TD"));
        Assert.Equal(["P"], read.Kids(cell));
        Assert.Equal(["link"], Contents(read));
    }

    [Theory]
    [InlineData("cell style")]
    [InlineData("default style")]
    public void ALinkedStringCellIsOneLinkOverItsLines(string where)
    {
        var (_, read) = Save((d, s) =>
        {
            var table = where == "cell style" ? Table(80) : new TableElement { DefaultCellStyle = s.Uri(U) };
            if (where == "default style") table.SetColumnWidths(80);
            table.AddRow().AddCell(new Cell("a cell of several\n\nwrapped lines") { Style = where == "cell style" ? s.Uri(U) : null });
            d.Add(table);
        });

        Assert.Equal(["a cell of several wrapped lines"], Contents(read));
        Assert.True(read.Quads(read.Annotations()[0]) > 1);
        EveryAnnotationHasItsLink(read);
        var paragraph = Assert.Single(read.Elements("P"), p => read.Kids(p).Contains("Link"));
        Assert.Equal(["Link"], read.Kids(paragraph));
    }

    [Fact]
    public void ALinkedStringCellCanGoToAnAnchor()
    {
        var (_, read) = Save((d, s) =>
        {
            d.Add(new Paragraph("target", s.Plain) { Anchor = "t" });
            var table = Table(200);
            table.AddRow().AddCell(new Cell("go there") { Style = s.Anchor("t") });
            table.AddRow().AddCell(new Cell([new("or ", s.Plain), new("here", s.Anchor("t"))]));
            d.Add(table);
        });

        Assert.Equal(["go there", "here"], Contents(read));
        EveryAnnotationHasItsLink(read);
    }

    // White space and pieces of no width inside a link stay inside it, as in a paragraph.
    [Theory]
    [InlineData(" ", null)]
    [InlineData("\u00A0", null)]
    [InlineData("\u200B", null)]
    [InlineData("\u0301", U)]
    public void APieceInTheMiddleOfACellLinkStaysInItsSequence(string middle, string? uri)
    {
        var (_, read) = Save((d, s) =>
        {
            var table = Table(300);
            table.AddRow().AddCell(new Cell(
                [new("cafe", s.Uri(U)), new(middle, uri is null ? s.Plain : s.Uri(uri)), new("s", s.Uri(U))]));
            d.Add(table);
        });

        var link = Assert.Single(read.LinkElements());
        Assert.Equal(["mcid", "obj:" + Assert.Single(read.Annotations())], read.Kids(link));
        Assert.Equal(["Link"], read.Kids(Assert.Single(read.Elements("P"))));
    }

    [Fact]
    public void TwoCellsOfOneTargetAreTwoLinks()
    {
        var (_, read) = Save((d, s) =>
        {
            var table = Table(100, 100);
            table.AddRow().AddCell(new Cell("one") { Style = s.Uri(U) }).AddCell(new Cell([new("two", s.Uri(U))]));
            d.Add(table);
        });

        Assert.Equal(["one", "two"], Contents(read));
        EveryAnnotationHasItsLink(read);
    }

    [Theory]
    [InlineData("row span")]
    [InlineData("column span")]
    public void ASpanningCellHasOneLink(string span)
    {
        var (_, read) = Save((d, s) =>
        {
            var table = Table(100, 100);
            var linked = new Cell([new("spanning", s.Uri(U))])
            {
                RowSpan = span == "row span" ? 2 : 1,
                ColSpan = span == "column span" ? 2 : 1,
            };
            var first = table.AddRow().AddCell(linked);
            if (span == "row span")
            {
                first.AddCell("a");
                table.AddRow().AddCell("b");
            }

            d.Add(table);
        });

        Assert.Equal(["spanning"], Contents(read));
        EveryAnnotationHasItsLink(read);
    }

    // #876: a cell with ColSpan = 2 beside a spanning cell is drawn over it. Each keeps its own link.
    [Fact]
    public void TwoCellsDrawnOverOneAnotherKeepOneLinkEach()
    {
        var (_, read) = Save((d, s) =>
        {
            var table = new TableElement { DefaultCellStyle = s.Plain };
            table.SetColumnWidths(80, 80, 80);
            table.AddRow().AddCell("a").AddCell(new Cell([new("span", s.Uri(U + "1"))]) { RowSpan = 2 }).AddCell("c");
            table.AddRow()
                .AddCell(new Cell([new("a wide cell that runs over", s.Uri(U + "2"))]) { ColSpan = 2 })
                .AddCell("z");
            d.Add(table);
        });

        Assert.Equal(["a wide cell that runs over", "span"], Contents(read).Order(StringComparer.Ordinal));
        Assert.Equal(2, read.LinkElements().Count);
        EveryAnnotationHasItsLink(read);
    }

    [Theory]
    [InlineData("heading")]
    [InlineData("page")]
    [InlineData("caption")]
    public void AReferenceInACellIsATaggedLink(string kind)
    {
        var (_, read) = Save((d, s) =>
        {
            d.HeadingNumbering = new HeadingNumbering();
            d.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Table" } };
            d.Add(new Heading("Target", s.Plain) { Anchor = "h" });
            var target = new TableElement { DefaultCellStyle = s.Plain, Anchor = "t", Caption = new Caption("Cap", s.Plain) };
            target.SetColumnWidths(100);
            target.AddRow().AddCell("x");
            d.Add(target);
            var table = Table(100);
            table.AddRow().AddCell(new Cell(
            [
                kind switch
                {
                    "heading" => TextRun.HeadingReference("h", s.Plain),
                    "page" => TextRun.PageReference("h", s.Plain),
                    _ => TextRun.CaptionReference("t", s.Plain),
                },
            ]));
            d.Add(table);
        });

        Assert.Single(read.Annotations());
        EveryAnnotationHasItsLink(read);
    }

    [Theory]
    [InlineData("runs")]
    [InlineData("string")]
    public void ALinkInARowCutBetweenPagesHasALinkOnEachPage(string kind)
    {
        var text = string.Join(' ', Enumerable.Repeat("word", 120));
        var (_, read) = Save((d, s) =>
        {
            var table = Table(120);
            table.AddRow().AddCell(kind == "runs" ? new Cell([new(text, s.Uri(U))]) : new Cell(text) { Style = s.Uri(U) });
            d.Add(table);
        }, height: 200);

        Assert.True(read.Annotations().Count >= 2);
        Assert.All(Contents(read), c => Assert.Equal(text, c));
        EveryAnnotationHasItsLink(read);
    }

    [Fact]
    public void ALinkInARepeatedHeaderRowHasALinkOnEachPage()
    {
        var (_, read) = Save((d, s) =>
        {
            var table = Table(120);
            table.AddHeaderRow().AddCell(new Cell([new("head", s.Uri(U))]));
            for (var i = 0; i < 30; i++) table.AddRow().AddCell("row");
            d.Add(table);
        }, height: 200);

        Assert.True(read.Annotations().Count >= 2);
        Assert.All(Contents(read), c => Assert.Equal("head", c));
        EveryAnnotationHasItsLink(read);
    }

    // Text that lies wholly outside its cell has no area to click: it stays in the paragraph and no
    // link is written. Text cut by the cell's edge is clickable inside the cell.
    [Theory]
    [InlineData("outside", -500, 4, 0)]
    [InlineData("cut at the left", -10, 4, 1)]
    [InlineData("cut at the top", 4, -8, 1)]
    public void ALinkIsClippedToItsCell(string where, double left, double top, int links)
    {
        _ = where;
        var (_, read) = Save((d, s) =>
        {
            var table = Table(100);
            table.AddRow().AddCell(new Cell([new("linked words", s.Uri(U))]) { Padding = new EdgeInsets(top, 4, 4, left) });
            d.Add(table);
        });

        Assert.Equal(links, read.Annotations().Count);
        Assert.Equal(links, read.LinkElements().Count);
        EveryAnnotationHasItsLink(read);
    }

    // A cell that a span pushes past the last column is not drawn, so its link is nobody's.
    [Theory]
    [InlineData("runs")]
    [InlineData("string")]
    public void ABlankLinkInASurplusCellIsNotRefused(string kind)
    {
        Document? saved = null;
        var (_, read) = Save((d, s) =>
        {
            saved = d;
            var table = Table(100, 100);
            table.AddRow().AddCell(new Cell("tall") { RowSpan = 2 }).AddCell("a");
            var blank = kind == "runs" ? new Cell([new("\u00A0", s.Uri(" "))]) : new Cell("\u00A0") { Style = s.Uri(" ") };
            table.AddRow().AddCell("b").AddCell(blank);
            d.Add(table);
        });

        Assert.Empty(read.Annotations());
        Assert.DoesNotContain(saved!.Diagnostics, x => x.Code == LayoutDiagnosticCode.LinkNotWritten);
    }

    [Theory]
    [InlineData("runs")]
    [InlineData("string")]
    public void ABlankLinkInARowBeforeTheStartOfARenderer_isNotRefused(string kind)
    {
        Document? saved = null;
        var (_, read) = Save((d, s) =>
        {
            saved = d;
            var table = Table(100);
            table.AddRow().AddCell(kind == "runs" ? new Cell([new("\u00A0", s.Uri(" "))]) : new Cell("\u00A0") { Style = s.Uri(" ") });
            table.AddRow().AddCell("drawn");
            d.Add(new TableRenderer(table, 1));
        });

        Assert.Empty(read.Annotations());
        Assert.DoesNotContain(saved!.Diagnostics, x => x.Code == LayoutDiagnosticCode.LinkNotWritten);
    }

    [Fact]
    public void ABlankLinkWithABlankUriInACellOfRunsIsRefusedByRowAndCell()
    {
        var refused = Assert.Throws<InvalidOperationException>(() => Save((d, s) =>
        {
            var table = Table(100, 100);
            table.AddRow().AddCell("a").AddCell("b");
            table.AddRow().AddCell("c").AddCell("d");
            table.AddRow().AddCell("e").AddCell(new Cell([new("\u00A0", s.Uri(" "))]));
            d.Add(table);
        }));

        Assert.Equal(
            "Table row 2, cell 1: the link to the URI \" \" has no text to describe it and its LinkUri is blank, and " +
            "under a PDF/UA-1 claim every link carries a description (ISO 14289-1, 7.18.5). This document cannot be " +
            "saved again; build a new one that gives the link text or a LinkUri that is not blank, or that has no claim.",
            refused.Message);
    }

    // The released versions wrote no link for a string cell, so such a file still saves.
    [Theory]
    [InlineData("cell style", " ", "\u00A0", 1)]
    [InlineData("default style", "", "\u00A0", 1)]
    [InlineData("cell style", "", "\u2003", 1)]
    [InlineData("cell style", "", "   ", 0)]
    [InlineData("cell style", " ", "", 0)]
    [InlineData("cell style", " ", "\t", 0)]
    [InlineData("cell style", " ", "\n", 0)]
    public void ABlankLinkWithABlankUriInAStringCellIsLeftOutAndReported(string where, string uri, string content, int reports)
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        var blank = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 11, LinkUri = uri };
        var table = where == "default style" ? new TableElement { DefaultCellStyle = blank } : Table(100);
        table.AddRow().AddCell(where == "default style" ? new Cell(content) : new Cell(content) { Style = blank });
        doc.Add(table);
        using var ms = new MemoryStream();
        doc.Save(ms);

        Assert.Empty(new TaggedLinkSupport(ms.ToArray()).Annotations());
        var items = doc.Diagnostics.Where(d => d.Code == LayoutDiagnosticCode.LinkNotWritten).ToList();
        Assert.Equal(reports, items.Count);
        Assert.All(items, i => Assert.Equal(
            "A link in the style of a table cell was not written, because the cell's text and its LinkUri are both " +
            "blank, so nothing describes the link, which a PDF/UA-1 claim requires (ISO 14289-1, 7.18.5). Give the " +
            "cell text, or the style a LinkUri that is not blank.", i.Message));
    }

    // The wrap measures a break or a tab as a space, so nothing may register them as written.
    [Fact]
    public void ABreakOrATabInARunBetweenTwoLinksAddsNoGlyphToTheSubset()
    {
        string CharacterMaps(bool linked)
        {
            var (bytes, _) = Save((d, s) =>
            {
                var end = linked ? s.Uri(U) : s.Plain;
                var table = Table(200);
                table.AddRow().AddCell(new Cell([new("x", end), new(" one\ntwo\tthree ", s.Plain), new("y", end)]));
                d.Add(table);
            });
            return string.Concat(
                Regex.Matches(string.Join('\n', TaggedLinkSupport.Streams(bytes)), "begincmap.*?endcmap", RegexOptions.Singleline)
                    .Select(m => m.Value));
        }

        var without = CharacterMaps(linked: false);

        Assert.NotEmpty(without);
        Assert.DoesNotContain("<FFFD>", without, StringComparison.Ordinal);
        Assert.Equal(without, CharacterMaps(linked: true));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\u2003")]
    public void ACellThatDrawsNoLinkedWordHasNoLink(string content)
    {
        var (_, read) = Save((d, s) =>
        {
            var table = Table(100);
            table.AddRow().AddCell(new Cell(content) { Style = s.Uri(U) });
            d.Add(table);
        });

        Assert.Empty(read.Annotations());
    }

    // The walk before layout does not see a table a custom renderer holds; the draw refuses the name.
    [Fact]
    public void AnUnknownNameInACellIsRefusedWhenItIsDrawn()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Save((d, s) =>
        {
            var table = Table(100);
            table.AddRow().AddCell(new Cell([new("go", s.Anchor("nowhere"))]));
            d.Add(new Hider(new TableRenderer(table)));
        }));

        Assert.Contains("A link in a table cell", error.Message);
    }

    private sealed class Hider(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext ctx) => inner.Draw(ctx);
    }

    // The table starts at (20, 280) in PDF space: a page of 360 by 300 with margins of 20.
    private static (byte[] Bytes, Document Doc) SaveOne(PdfConformance claim, Func<TextStyle, Cell> cell, double width, string uri = U)
    {
        var doc = NewDocument(claim);
        doc.PageSize = new PdfRectangle(0, 0, 360, 300);
        doc.Margins = new EdgeInsets(20);
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 11, LinkUri = uri };
        var table = new TableElement();
        table.SetColumnWidths(width);
        table.AddRow().AddCell(cell(style));
        doc.Add(table);
        using var ms = new MemoryStream();
        doc.Save(ms);
        return (ms.ToArray(), doc);
    }

    private static Cell Linked(string kind, TextStyle style, string text, EdgeInsets padding) =>
        kind == "runs" ? new Cell([new(text, style)]) { Padding = padding } : new Cell(text) { Style = style, Padding = padding };

    // Without the claim another path writes one rectangle for each line, cut to the cell.
    // The tagged link covers the same areas.
    [Theory]
    [InlineData("runs", "inside", 4, 4, 4, 4)]
    [InlineData("string", "inside", 4, 4, 4, 4)]
    [InlineData("runs", "left", 4, 4, 4, -10)]
    [InlineData("string", "left", 4, 4, 4, -10)]
    [InlineData("runs", "right", 4, 4, 4, 92)]
    [InlineData("string", "right", 4, 4, 4, 92)]
    [InlineData("runs", "top", -8, 4, 4, 4)]
    [InlineData("string", "top", -8, 4, 4, 4)]
    [InlineData("runs", "bottom", 4, 4, -8, 4)]
    [InlineData("string", "bottom", 4, 4, -8, 4)]
    public void TheAreasOfACellLinkAreThoseWrittenWithoutTheClaim(
        string kind, string cut, double top, double right, double bottom, double left)
    {
        Cell Build(TextStyle s) => Linked(kind, s, cut == "right" ? "WWW" : "linked words that wrap over lines", new EdgeInsets(top, right, bottom, left));
        var plain = LinkSupport.Links(SaveOne(PdfConformance.PdfA2u, Build, 100).Bytes);
        var read = new TaggedLinkSupport(SaveOne(PdfConformance.PdfUA1, Build, 100).Bytes);

        Assert.True(plain.Count > 1, "the link does not wrap");
        double[] expected = [.. plain.SelectMany(l => new[] { l.X0, l.Y0, l.X1, l.Y0, l.X1, l.Y1, l.X0, l.Y1 })];
        var annotation = Assert.Single(read.Annotations());
        var quads = read.QuadPoints(annotation);
        Assert.Equal(expected.Length, quads.Length);
        Assert.All(expected.Zip(quads), p => Assert.Equal(p.First, p.Second, 4));

        double[] box = [plain.Min(l => l.X0), plain.Min(l => l.Y0), plain.Max(l => l.X1), plain.Max(l => l.Y1)];
        Assert.All(box.Zip(read.Rect(annotation)), p => Assert.Equal(p.First, p.Second, 4));

        // The edge the case is named for is the edge of the cell.
        if (cut == "left") Assert.Equal(20, box[0], 4);
        if (cut == "right") Assert.Equal(120, box[2], 4);
        if (cut == "top") Assert.Equal(280, box[3], 4);
    }

    // A run of only word separators has no link, so its blank URI is not refused either.
    [Theory]
    [InlineData("   ")]
    [InlineData("\u2003")]
    public void ACellRunOfOnlySpacesWithABlankUriIsNeitherRefusedNorReported(string text)
    {
        var (bytes, doc) = SaveOne(PdfConformance.PdfUA1, s => new Cell([new(text, s)]), 100, " ");

        Assert.Empty(new TaggedLinkSupport(bytes).Annotations());
        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.LinkNotWritten);
    }

    [Theory]
    [InlineData("runs")]
    [InlineData("string")]
    public void ALinkOfARowCutOverSeveralPagesIsReadOnce(string kind)
    {
        CellLinks.Descriptions = 0;
        var (_, read) = Save(
            (d, s) =>
            {
                var table = Table(100);
                var text = string.Join(' ', Enumerable.Repeat("word", 120));
                table.AddRow().AddCell(kind == "runs" ? new Cell([new(text, s.Uri(U))]) : new Cell(text) { Style = s.Uri(U) });
                d.Add(table);
            },
            height: 120);

        Assert.True(read.Annotations().Count >= 3, "the row is not cut over three pages");
        Assert.Equal(1, CellLinks.Descriptions);
    }

    // Strict mode saves a cell whose link is tagged, and refuses one whose link is left out.
    [Theory]
    [InlineData("words", "https://example.com/a", false)]
    [InlineData("\u00A0", " ", true)]
    public void StrictModeRefusesAStringCellOnlyWhenItsLinkIsLeftOut(string content, string uri, bool refused)
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.StrictDiagnostics = true;
        doc.Language = "en-US";
        doc.Info.Title = "t";
        var table = Table(100);
        table.AddRow().AddCell(new Cell(content)
        {
            Style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 11, LinkUri = uri },
        });
        doc.Add(table);
        using var ms = new MemoryStream();

        var thrown = Record.Exception(() => doc.Save(ms));

        if (refused)
            Assert.Contains("LinkNotWritten", Assert.IsType<InvalidOperationException>(thrown).Message, StringComparison.Ordinal);
        else
            Assert.Null(thrown);
    }

    // Each replaced run's Span closes inside its own Link sequence, before the link changes: BDC, BT and EMC stay
    // nested (ISO 32000-1, 14.6).
    [Fact]
    public void TwoLinkedRunsWithActualTextSideBySide_nestEachSpanInItsOwnLinkSequence()
    {
        var (bytes, read) = Save((d, s) =>
        {
            var table = Table(300);
            table.AddRow().AddCell(new Cell(
            [
                new TextRun("Q", s.Uri(U)) { ActualText = "one" },
                new TextRun("R", s.Uri("https://example.com/b")) { ActualText = "two" },
            ]));
            d.Add(table);
        });

        var operators = TaggedLinkSupport.Streams(bytes)
            .Select(stream => stream.Split('\n').Select(l => l.TrimEnd('\r'))
                .SkipWhile(l => !l.StartsWith("/Link ", StringComparison.Ordinal))
                .Where(l => l is "BT" or "ET" or "EMC" || l.EndsWith(" BDC", StringComparison.Ordinal)
                    || l.EndsWith(" Tm", StringComparison.Ordinal) || l.EndsWith(" Tj", StringComparison.Ordinal))
                .Select(l => l.EndsWith(" Tm", StringComparison.Ordinal) ? "Tm"
                    : l.EndsWith(" Tj", StringComparison.Ordinal) ? "Tj"
                    : Regex.Replace(l, @"/MCID \d+", "/MCID n"))
                .ToArray())
            .Single(lines => lines.Length > 0);

        string[] Link(string text) =>
            ["/Link <</MCID n>> BDC", "BT", "Tm", $"/Span <</ActualText ({text})>> BDC", "Tj", "EMC", "ET", "EMC"];
        // The second run ends the cell's line. A tagged file ends that line in a space inside the run's sequence,
        // so its value ends in the space too (#588).
        Assert.Equal([.. Link("one"), .. Link("two ")], operators);
        Assert.Equal(["one", "two"], Contents(read));
        EveryAnnotationHasItsLink(read);
    }
}
