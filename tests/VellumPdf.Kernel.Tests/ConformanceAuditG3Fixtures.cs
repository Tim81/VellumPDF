// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using VellumPdf.Canvas;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Layout;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG2Support;
using LayoutDocument = VellumPdf.Layout.Document;
using TextRun = VellumPdf.Layout.Elements.TextRun;

namespace VellumPdf.Kernel.Tests;

/// <summary>The documents the structure audit (G3) runs its clause tests against. Fonts are the ones in the tree.</summary>
internal static class G3Fixtures
{
    private static readonly ConcurrentDictionary<(string, PdfConformance), byte[]> Cache = new();

    internal const string Link = "https://example.com/g3";

    internal static byte[] Bold => EmbeddedFontFixtures.Load("LiberationSans-Bold.ttf");

    internal static LayoutDocument NewDocument(PdfConformance claim, bool? tagged = null)
    {
        var doc = new LayoutDocument
        {
            Conformance = claim,
            Timestamp = Pinned,
            DocumentId = new byte[16],
            PageSize = new PdfRectangle(0, 0, 400, 500),
            Margins = new EdgeInsets(40),
            Language = "en-US",
        };
        doc.Info.Title = "Structure audit";
        if (tagged is { } t)
            doc.Tagged = t;
        else if (claim is PdfConformance.PdfA2a or PdfConformance.PdfUA1)
            doc.Tagged = true;
        if (claim is PdfConformance.PdfA2u or PdfConformance.PdfA2b or PdfConformance.PdfA2a)
            doc.SetPdfAOutputIntent(IccProfiles.Srgb, 3, "sRGB");
        return doc;
    }

    internal static byte[] MainFile(PdfConformance claim, bool links = true) =>
        Cache.GetOrAdd((links ? "main" : "main-nolinks", claim), k => Save(MainDocument(k.Item2, links)));

    /// <summary>The saved file of the named fixture under <paramref name="claim"/>.</summary>
    internal static byte[] File(string name, PdfConformance claim) => name switch
    {
        "main" => MainFile(claim),
        "main-nolinks" => MainFile(claim, links: false),
        _ => Cache.GetOrAdd((name, claim), k => Save(Named(k.Item1, k.Item2))),
    };

    internal static readonly string[] Names =
    [
        "main", "main-nolinks", "split-note", "split-heading", "split-list", "table-header-data",
        "table-all-header", "artifact-page", "empties", "empty-more", "languages", "preformatted-wrap", "ordered-lists",
    ];

    private static LayoutDocument Named(string name, PdfConformance claim) => name switch
    {
        "split-note" => Probe(claim, (doc, font) =>
        {
            var st = new TextStyle { FontRef = font, FontSize = 11 };
            doc.Add(new Paragraph(Words(120), st));
            doc.Add(new NoteBlock { Background = new ColorRgb(0.9, 0.95, 1), BorderWidth = 1, Padding = new EdgeInsets(6) }
                .Add(Words(100), st).Add(Words(100), st));
        }),
        "split-heading" => Probe(claim, (doc, font) =>
        {
            doc.Add(new Paragraph(Words(190), new TextStyle { FontRef = font, FontSize = 11 }));
            doc.Add(new Heading(Words(40), new TextStyle { FontRef = font, FontSize = 18 }) { Level = 0 });
        }),
        "split-list" => Probe(claim, (doc, font) =>
        {
            var st = new TextStyle { FontRef = font, FontSize = 11 };
            doc.Add(new Paragraph(Words(195), st));
            var list = new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = st };
            list.Add(new ListItem([new TextRun(Words(90), st)]));
            doc.Add(list);
        }),
        "ordered-lists" => Probe(claim, OrderedLists),
        "table-header-data" => Probe(claim, (doc, font) =>
        {
            var table = new TableElement { DefaultCellStyle = new TextStyle { FontRef = font, FontSize = 11 } }
                .SetColumnWidths(150, 150);
            table.AddHeaderRow().AddCell("H1").AddCell("H2");
            for (var i = 0; i < 60; i++)
                table.AddRow().AddCell("a" + i).AddCell("b" + i);
            doc.Add(table);
        }),
        "table-all-header" => Probe(claim, (doc, font) =>
        {
            var table = new TableElement { DefaultCellStyle = new TextStyle { FontRef = font, FontSize = 11 } }
                .SetColumnWidths(150, 150);
            for (var i = 0; i < 40; i++)
                table.AddHeaderRow().AddCell("a" + i).AddCell("b" + i);
            doc.Add(table);
        }),
        // The second page holds nothing but artifacts: a separator and the footer.
        "artifact-page" => Probe(claim, (doc, font) =>
        {
            doc.Footer = new RunningBand("page {page}", new TextStyle { FontRef = font, FontSize = 9 });
            doc.Add(new Paragraph("first", new TextStyle { FontRef = font, FontSize = 11 }));
            doc.Add(new PageBreak());
            doc.Add(new LineSeparator());
        }),
        "empties" => Probe(claim, (doc, font) =>
        {
            var st = new TextStyle { FontRef = font, FontSize = 11 };
            doc.Add(new Paragraph("", st));
            doc.Add(new Heading("", st));
            doc.Add(new Paragraph("x", st));
        }),
        "empty-more" => Probe(claim, (doc, font) =>
        {
            var st = new TextStyle { FontRef = font, FontSize = 11 };
            doc.Add(new Paragraph("   ", st));
            var list = new ListElement { DefaultStyle = st };
            list.Add(new ListItem([new TextRun("", st)]));
            list.Add("", st);
            doc.Add(list);
            var table = new TableElement { DefaultCellStyle = st }.SetColumnWidths(100, 100);
            table.AddRow().AddCell("").AddCell("x");
            doc.Add(table);
            doc.Add(new Preformatted("", new TextStyle { FontRef = doc.UseTrueTypeFont(EmbeddedFontFixtures.Load("LiberationMono-Regular.ttf")), FontSize = 10 }));
        }),
        "languages" => Probe(claim, (doc, font) =>
        {
            var st = new TextStyle { FontRef = font, FontSize = 11 };
            doc.Add(new Paragraph("x", st) { Language = "nl-NL" });
            doc.Add(new Heading("y", st) { Language = "fr" });
            doc.Add(new NoteBlock().Add(new Paragraph("n", st) { Language = "de" }));
            var list = new ListElement { DefaultStyle = st };
            list.Add(new ListItem([new TextRun("i", st)]) { Language = "es" });
            doc.Add(list);
            var table = new TableElement { DefaultCellStyle = st }.SetColumnWidths(100);
            table.AddHeaderRow().AddCell(new Cell("h") { Language = "it" });
            table.AddRow().AddCell(new Cell("c") { Language = "pt-BR" });
            doc.Add(table);
            doc.Add(new Preformatted("code", new TextStyle { FontRef = doc.UseTrueTypeFont(EmbeddedFontFixtures.Load("LiberationMono-Regular.ttf")), FontSize = 10 }));
        }),
        // A line of 160 characters in Courier 10 point is wider than the 320 point content box.
        "preformatted-wrap" => Probe(claim, (doc, font) =>
        {
            var mono = doc.UseTrueTypeFont(EmbeddedFontFixtures.Load("LiberationMono-Regular.ttf"));
            doc.Add(new Preformatted(string.Concat(Enumerable.Repeat("0123456789", 16)) + "\nshort",
                new TextStyle { FontRef = mono, FontSize = 10 }));
        }),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    /// <summary>
    /// The main fixture: a zoned band with a logo and a rule, a string band with {chapter}, a chapter heading, a
    /// heading from three runs, a list item from runs, a note block of three paragraphs (one empty), a
    /// Preformatted block that splits over a page, a table of all header rows, a table with run cells and a link.
    /// </summary>
    // The link in the table cell is left out under PDF/UA-1, where it cannot be tagged yet and the save refuses it
    // (#550, #745), unless cellLink asks for it.
    internal static LayoutDocument MainDocument(PdfConformance claim, bool links = true, bool? tagged = null, bool? cellLink = null)
    {
        var doc = NewDocument(claim, tagged);
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        var bold = doc.UseTrueTypeFont(Bold);
        var mono = doc.UseTrueTypeFont(EmbeddedFontFixtures.Load("LiberationMono-Regular.ttf"));
        TextStyle Plain() => new() { FontRef = font, FontSize = 11 };
        TextStyle Strong() => new() { FontRef = bold, FontSize = 11 };
        TextStyle ToUri() => new() { FontRef = font, FontSize = 11, LinkUri = links ? Link : null };

        var logo = new LayoutImage(VellumPdf.Images.BmpImageLoader.Load(TinyBmp())) { Width = 20 };
        doc.Header = new RunningBand(
            BandZone.Logo(logo),
            new BandZone("Zoned header", new TextStyle { FontRef = font, FontSize = 9 }),
            new BandZone("{page}", new TextStyle { FontRef = font, FontSize = 9 }))
        {
            Height = 28,
            Rule = new BandRule(BandRulePosition.Below),
        };
        doc.Footer = new RunningBand("{chapter} - page {page} of {pages}", new TextStyle { FontRef = font, FontSize = 9 })
        {
            ChapterToken = true,
        };

        doc.Add(new Heading([new TextRun("Chapter one", Plain())]) { Level = 0 });
        doc.Add(new Heading([new TextRun("A heading with ", Plain()), new TextRun("bold", Strong()),
            new TextRun(" and a link", ToUri())])
        { Level = 1 });
        var list = new ListElement { DefaultStyle = Plain() };
        list.Add(new ListItem([new TextRun("Item with ", Plain()), new TextRun("bold", Strong()),
            new TextRun(" and a link", ToUri())]));
        list.Add("Plain item", Plain());
        doc.Add(list);
        doc.Add(new NoteBlock { Background = new ColorRgb(0.9, 0.95, 1), BorderWidth = 1, Padding = new EdgeInsets(6) }
            .Add("First note paragraph.", Plain()).Add("", Plain()).Add("Third note paragraph.", Plain()));

        var headerTable = new TableElement { DefaultCellStyle = Plain() }.SetColumnWidths(150, 150);
        headerTable.AddHeaderRow().AddCell("Name").AddCell("Value");
        headerTable.AddHeaderRow().AddCell("Second header").AddCell("row");
        doc.Add(headerTable);

        var runTable = new TableElement { DefaultCellStyle = Plain() }.SetColumnWidths(150, 150);
        runTable.AddHeaderRow().AddCell("Column A").AddCell("Column B");
        var row = runTable.AddRow();
        row.AddCell(new Cell([new TextRun("cell with ", Plain()), new TextRun("bold", Strong())]));
        row.AddCell(new Cell([new TextRun("a link", cellLink ?? claim != PdfConformance.PdfUA1 ? ToUri() : Plain())]));
        doc.Add(runTable);

        var code = string.Join('\n', Enumerable.Range(1, 40).Select(i => $"line {i:00}  code()"));
        doc.Add(new Preformatted(code, new TextStyle { FontRef = mono, FontSize = 10 }));
        return doc;
    }

    // ── Probe documents ───────────────────────────────────────────────────────────────────────

    /// <summary>
    /// One list of each style, a captioned ordered list, an empty ordered list, an ordered list with a nested level,
    /// and an ordered list the page end splits, for the ListNumbering tests (#515).
    /// </summary>
    internal static void OrderedLists(LayoutDocument doc, FontReference font)
    {
        var st = new TextStyle { FontRef = font, FontSize = 11 };
        doc.DrawNestedListLevels = true;
        foreach (var style in new[] { ListStyle.OrderedDecimal, ListStyle.OrderedAlpha, ListStyle.OrderedRoman, ListStyle.Unordered })
        {
            var list = new ListElement(style) { DefaultStyle = st };
            list.Add("first", st).Add("second", st);
            doc.Add(list);
        }
        doc.Add(new ListElement(ListStyle.OrderedRoman) { DefaultStyle = st, Caption = new Caption("captioned", st) }.Add("one", st));
        doc.Add(new ListElement(ListStyle.OrderedAlpha) { DefaultStyle = st });
        var nested = new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = st };
        var parent = new ListItem("parent", st);
        parent.AddChild("child", st);
        nested.Add(parent);
        doc.Add(nested);
        doc.Add(new Paragraph(Words(120), st));
        var split = new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = st };
        split.Add(new ListItem([new TextRun(Words(90), st)]));
        doc.Add(split);
    }

    internal static LayoutDocument Probe(PdfConformance claim, Action<LayoutDocument, FontReference> fill, bool? tagged = null)
    {
        var doc = NewDocument(claim, tagged);
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        fill(doc, font);
        return doc;
    }

    internal static string Words(int count) => string.Join(' ', Enumerable.Range(1, count).Select(i => "word" + i));

    /// <summary>
    /// A Kernel document whose structure tree is one chain of <paramref name="depth"/> grouping elements (L, LI and
    /// LBody in turn) with a paragraph at every <paramref name="every"/> levels, the paragraphs' content spread over
    /// the first two of three pages. The third page holds an artifact and nothing else. Every paragraph is a leaf with
    /// a marked-content sequence of its own on its page.
    /// </summary>
    internal static (PdfDocument Document, int Leaves) Deep(PdfConformance claim, int depth, int every)
    {
        var doc = new PdfDocument
        {
            Conformance = claim,
            Tagged = true,
            Timestamp = Pinned,
            DocumentId = PinnedId,
            Language = "en-US",
        };
        doc.Info.Title = "Deep structure audit";
        var pages = new[] { doc.AddPage(), doc.AddPage(), doc.AddPage() };
        var handle = doc.UseTrueTypeFont(DejaVu);
        foreach (var page in pages)
            doc.RegisterEmbeddedFontUsage(page, handle);
        var canvases = pages.Select(p => new PdfCanvas(p).BeginText()).ToArray();
        var glyphs = new ushort[1];
        handle.GetGlyphIds("x", glyphs);

        string[] types = ["L", "LI", "LBody"];
        var root = new PdfStructElem("L");
        var current = root;
        var leaves = 0;
        for (var i = 1; i < depth; i++)
        {
            var type = types[i % 3];
            current = current.AddChild(new PdfStructElem(type));
            if (type == "LBody" && (i / 3) % every == 0)
            {
                var k = leaves % 2;
                canvases[k].EndText();
                var mcid = canvases[k].BeginMarkedContent("P");
                canvases[k].BeginText().SetFontByName(handle.ResourceName, 12)
                    .SetTextMatrix(1, 0, 0, 1, 72, 720 - 12 * (leaves / 2 % 50))
                    .ShowGlyphs(glyphs).EndText().EndMarkedContent().BeginText();
                current.AddChild(new PdfStructElem("P") { Page = pages[k], Mcid = mcid });
                leaves++;
            }
        }

        doc.RegisterStructElem(root);
        for (var i = 0; i < 2; i++)
            canvases[i].EndText().Finish();
        canvases[2].EndText().BeginArtifactMarkedContent().SaveState().MoveTo(72, 700).LineTo(300, 700).Stroke()
            .RestoreState().EndMarkedContent().Finish();
        return (doc, leaves);
    }
}
