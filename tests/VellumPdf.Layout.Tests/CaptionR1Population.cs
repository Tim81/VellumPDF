// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The documents whose bytes must not change when a document does not number its captions: every
/// valid pair of element and caption position, in each context a caption can be drawn in, under
/// each claim, with and without heading numbering, at both alignments and with a caption of one
/// line and of several. A document that saves is recorded as the SHA-256 of its bytes and one that
/// is refused as the exception type and the hash of its message, so a changed refusal is a change
/// too. The eight variants of one context and claim are folded into one hash, because the
/// population is read by a person only when one of them differs.
/// </summary>
internal static class CaptionR1Population
{
    internal static readonly PdfConformance[] Claims =
        [PdfConformance.None, PdfConformance.PdfA2b, PdfConformance.PdfA2u, PdfConformance.PdfA2a, PdfConformance.PdfUA1];

    private const string Short = "Cap";
    private const string Long = "A caption long enough to wrap over several lines of a narrow column, again and again";

    internal sealed class Ctx(Document doc, TextStyle style, HorizontalAlignment alignment, bool wrapped)
    {
        internal Document Doc { get; } = doc;

        internal TextStyle Style { get; } = style;

        internal Caption Cap() => new(wrapped ? Long : Short, Style) { Alignment = alignment };

        /// <summary>A caption whose first run has no style, then a run that has one.</summary>
        internal Caption NullStyleCap() =>
            new([new TextRun("", null!), new TextRun(wrapped ? Long : Short, Style)]) { Alignment = alignment };

        internal TableElement Table(int rows, Caption? caption, CaptionPlacement placement, string? anchor = null)
        {
            var table = new TableElement { DefaultCellStyle = Style, Caption = caption, CaptionPlacement = placement, Anchor = anchor };
            table.SetColumnWidths(200);
            for (var i = 1; i <= rows; i++)
                table.AddRow().AddCell("R" + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture));
            return table;
        }

        internal ListElement List(int items, Caption? caption, string? anchor = null)
        {
            var list = new ListElement(ListStyle.Unordered) { DefaultStyle = Style, Caption = caption, Anchor = anchor };
            for (var i = 1; i <= items; i++)
                list.Add("I" + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture));
            return list;
        }

        internal LayoutImage Image(Caption? caption, string? anchor = null) => CaptionSupport.Image(10, 10, caption, width: 50, anchor: anchor);
    }

    /// <summary>The contexts, each a name and what it adds to the document.</summary>
    private static readonly (string Name, Action<Ctx> Fill)[] Contexts =
    [
        ("img-flow", c => c.Doc.Add(c.Image(c.Cap()))),
        ("tbl-before-flow", c => c.Doc.Add(c.Table(3, c.Cap(), CaptionPlacement.Before))),
        ("tbl-after-flow", c => c.Doc.Add(c.Table(3, c.Cap(), CaptionPlacement.After))),
        ("list-before-flow", c => c.Doc.Add(c.List(3, c.Cap()))),
        ("list-no-items", c => c.Doc.Add(c.List(0, c.Cap()))),
        ("tbl-before-split", c => c.Doc.Add(c.Table(30, c.Cap(), CaptionPlacement.Before))),
        ("tbl-after-split", c => c.Doc.Add(c.Table(30, c.Cap(), CaptionPlacement.After))),
        ("list-split", c => c.Doc.Add(c.List(40, c.Cap()))),
        ("img-in-block", c => c.Doc.Add(Block(false, c.Image(c.Cap())))),
        ("img-in-artifact-block", c => c.Doc.Add(Block(true, c.Image(c.Cap())))),
        ("tbl-before-renderer", c => c.Doc.Add(new TableRenderer(c.Table(3, c.Cap(), CaptionPlacement.Before)))),
        ("tbl-after-renderer", c => c.Doc.Add(new TableRenderer(c.Table(3, c.Cap(), CaptionPlacement.After)))),
        ("list-renderer", c => c.Doc.Add(new ListRenderer(c.List(3, c.Cap())))),
        ("img-renderer", c => c.Doc.Add(new LayoutImageRenderer(c.Image(c.Cap())))),
        ("tbl-before-start2", c => c.Doc.Add(new TableRenderer(c.Table(6, c.Cap(), CaptionPlacement.Before), 2))),
        ("tbl-after-start2", c => c.Doc.Add(new TableRenderer(c.Table(6, c.Cap(), CaptionPlacement.After), 2))),
        ("list-start2", c => c.Doc.Add(new ListRenderer(c.List(6, c.Cap()), 2))),
        ("tbl-before-handsplit", c => HandSplit(c, CaptionPlacement.Before, 3)),
        ("tbl-after-handsplit", c => HandSplit(c, CaptionPlacement.After, 2)),
        ("list-handsplit", c =>
        {
            var list = c.List(6, c.Cap());
            c.Doc.Add(new ListRenderer(list));
            c.Doc.Add(new ListRenderer(list, 2));
        }),
        ("img-null-style", c => c.Doc.Add(c.Image(c.NullStyleCap()))),
        ("tbl-null-style", c => c.Doc.Add(c.Table(3, c.NullStyleCap(), CaptionPlacement.Before))),
        ("list-null-style", c => c.Doc.Add(c.List(3, c.NullStyleCap()))),
        ("artifact-block-twice", c =>
        {
            var block = Block(true, c.Image(c.Cap()));
            c.Doc.Add(block);
            c.Doc.Add(block);
        }),
        ("tbl-twice", c =>
        {
            var table = c.Table(3, c.Cap(), CaptionPlacement.Before);
            c.Doc.Add(table);
            c.Doc.Add(table);
        }),
        ("img-twice", c =>
        {
            var image = c.Image(c.Cap());
            c.Doc.Add(image);
            c.Doc.Add(image);
        }),
        ("one-caption-image-and-table", c =>
        {
            var caption = c.Cap();
            c.Doc.Add(c.Image(caption));
            c.Doc.Add(c.Table(3, caption, CaptionPlacement.After));
        }),
        ("one-caption-two-tables", c =>
        {
            var caption = c.Cap();
            c.Doc.Add(c.Table(3, caption, CaptionPlacement.Before));
            c.Doc.Add(c.Table(3, caption, CaptionPlacement.Before));
        }),
        ("img-flow-and-artifact-block", c =>
        {
            var image = c.Image(c.Cap());
            c.Doc.Add(image);
            c.Doc.Add(Block(true, image));
        }),
        ("caption-run-anchor", c => c.Doc.Add(c.Image(RunCaption(c, new TextRun("Anchored", c.Style) { Anchor = "run-a" })))),
        ("caption-page-reference", c =>
        {
            c.Doc.Add(new Paragraph("target", c.Style) { Anchor = "target" });
            c.Doc.Add(c.Image(RunCaption(c, TextRun.PageReference("target", c.Style))));
        }),
        ("caption-heading-reference", c =>
        {
            c.Doc.Add(new Heading("Target", c.Style) { Anchor = "heading-target" });
            c.Doc.Add(c.Image(RunCaption(c, TextRun.HeadingReference("heading-target", c.Style))));
        }),
        ("ref-heading-paragraph", c =>
        {
            c.Doc.Add(new Heading("Target", c.Style) { Anchor = "ht" });
            c.Doc.Add(new Paragraph([new TextRun("see ", c.Style), TextRun.HeadingReference("ht", c.Style)]));
        }),
        ("ref-heading-title", c =>
        {
            c.Doc.Add(new Heading("Target", c.Style) { Anchor = "ht" });
            c.Doc.Add(new Paragraph([new TextRun("see ", c.Style), TextRun.HeadingReference("ht", c.Style, includeTitle: true)]));
        }),
        ("ref-heading-table-cell", c =>
        {
            c.Doc.Add(new Heading("Target", c.Style) { Anchor = "ht" });
            var table = new TableElement { DefaultCellStyle = c.Style };
            table.SetColumnWidths(200);
            table.AddRow().AddCell(new Cell([new TextRun("see ", c.Style), TextRun.HeadingReference("ht", c.Style)]));
            c.Doc.Add(table);
        }),
        ("ref-heading-list-item", c =>
        {
            c.Doc.Add(new Heading("Target", c.Style) { Anchor = "ht" });
            var list = new ListElement(ListStyle.Unordered) { DefaultStyle = c.Style };
            list.Add(new ListItem([new TextRun("see ", c.Style), TextRun.HeadingReference("ht", c.Style)]));
            c.Doc.Add(list);
        }),
        ("ref-heading-in-block", c =>
        {
            c.Doc.Add(new Heading("Target", c.Style) { Anchor = "ht" });
            c.Doc.Add(new AnchoredBlock(150) { Position = AnchorPosition.TopRight, RelativeTo = AnchorFrame.Page }
                .Add(new Paragraph([new TextRun("see ", c.Style), TextRun.HeadingReference("ht", c.Style)])));
        }),
        ("ref-heading-in-heading", c =>
        {
            c.Doc.Add(new Heading("Target", c.Style) { Anchor = "ht" });
            c.Doc.Add(new Heading([new TextRun("see ", c.Style), TextRun.HeadingReference("ht", c.Style)]));
        }),
        ("ref-heading-unnumbered", c =>
        {
            c.Doc.Add(new Heading("Target", c.Style) { Anchor = "ht", Numbered = false });
            c.Doc.Add(new Paragraph([TextRun.HeadingReference("ht", c.Style)]));
        }),
        ("ref-heading-unknown", c => c.Doc.Add(new Paragraph([TextRun.HeadingReference("nowhere", c.Style)]))),
        ("ref-heading-on-paragraph", c =>
        {
            c.Doc.Add(new Paragraph("target", c.Style) { Anchor = "pt" });
            c.Doc.Add(new Paragraph([TextRun.HeadingReference("pt", c.Style)]));
        }),
        ("ref-heading-on-captioned-table", c =>
        {
            c.Doc.Add(c.Table(3, c.Cap(), CaptionPlacement.Before, "tbl-anchor"));
            c.Doc.Add(new Paragraph([TextRun.HeadingReference("tbl-anchor", c.Style)]));
        }),
        ("ref-page-paragraph", c =>
        {
            c.Doc.Add(new Paragraph("target", c.Style) { Anchor = "pt" });
            c.Doc.Add(new Paragraph([new TextRun("see page ", c.Style), TextRun.PageReference("pt", c.Style)]));
        }),
        ("ref-page-captioned-table", c =>
        {
            c.Doc.Add(c.Table(3, c.Cap(), CaptionPlacement.After, "tbl-anchor"));
            c.Doc.Add(new Paragraph([new TextRun("see page ", c.Style), TextRun.PageReference("tbl-anchor", c.Style)]));
        }),
        ("ref-page-captioned-image", c =>
        {
            c.Doc.Add(c.Image(c.Cap(), "img-anchor"));
            c.Doc.Add(new Paragraph([new TextRun("see page ", c.Style), TextRun.PageReference("img-anchor", c.Style)]));
        }),
        ("ref-page-captioned-list", c =>
        {
            c.Doc.Add(c.List(3, c.Cap(), "list-anchor"));
            c.Doc.Add(new Paragraph([new TextRun("see page ", c.Style), TextRun.PageReference("list-anchor", c.Style)]));
        }),
        ("ref-page-unknown", c => c.Doc.Add(new Paragraph([TextRun.PageReference("nowhere", c.Style)]))),
        ("tbl-before-wrapper", c => c.Doc.Add(new Wrapper(new TableRenderer(c.Table(3, c.Cap(), CaptionPlacement.Before))))),
        ("tbl-in-flow-and-wrapper", c =>
        {
            var table = c.Table(3, c.Cap(), CaptionPlacement.Before);
            c.Doc.Add(table);
            c.Doc.Add(new Wrapper(new TableRenderer(table)));
        }),
    ];

    private static Caption RunCaption(Ctx c, TextRun run) => new([new TextRun("See ", c.Style), run]);

    private static void HandSplit(Ctx c, CaptionPlacement placement, int second)
    {
        var table = c.Table(6, c.Cap(), placement);
        c.Doc.Add(new TableRenderer(table));
        c.Doc.Add(new TableRenderer(table, second));
    }

    private static AnchoredBlock Block(bool artifact, LayoutImage image) =>
        new AnchoredBlock(150) { IsArtifact = artifact, Position = AnchorPosition.TopRight, RelativeTo = AnchorFrame.Page }.Add(image);

    private sealed class Wrapper(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    internal static Document NewDocument(PdfConformance claim, bool headingNumbering, out TextStyle style)
    {
        var doc = Doc(tagged: claim is PdfConformance.None or PdfConformance.PdfA2a or PdfConformance.PdfUA1);
        doc.Timestamp = new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
        doc.DocumentId = new byte[16];
        doc.Conformance = claim;
        style = claim == PdfConformance.None
            ? Courier10
            : new TextStyle { FontRef = doc.LoadTrueTypeFont(DejaVuPath), FontSize = 10 };
        if (headingNumbering) doc.HeadingNumbering = new HeadingNumbering();
        doc.Add(new Heading("Chapter", style) { Level = 0 });
        return doc;
    }

    /// <summary>The key of each (context, claim) cell, in a fixed order.</summary>
    internal static IEnumerable<string> Keys() =>
        from context in Contexts
        from claim in Claims
        select Key(context.Name, claim);

    internal static string Key(string context, PdfConformance claim) => context + "|" + claim;

    /// <summary>
    /// The result of saving the eight variants of one cell, as one hash. <paramref name="configure"/>
    /// runs on every document before it is saved and may set <see cref="Document.CaptionNumbering"/>.
    /// </summary>
    internal static string Outcome(string key, Action<Document>? configure = null) =>
        Hex(Encoding.UTF8.GetBytes(string.Join("\n", Variants(key, configure).Select(v => v.Result))));

    /// <summary>One saved (or refused) document for each combination of the cell's variants.</summary>
    internal static IEnumerable<(string Variant, byte[]? Pdf, string Result)> Variants(string key, Action<Document>? configure = null)
    {
        var parts = key.Split('|');
        var claim = Enum.Parse<PdfConformance>(parts[1]);
        var fill = Contexts.Single(c => c.Name == parts[0]).Fill;
        foreach (var alignment in new[] { HorizontalAlignment.Left, HorizontalAlignment.Center })
            foreach (var wrapped in new[] { false, true })
                foreach (var numbered in new[] { false, true })
                {
                    var variant = $"{alignment}/{(wrapped ? "wrapped" : "short")}/{(numbered ? "hn" : "plain")}";
                    using var doc = NewDocument(claim, numbered, out var style);
                    byte[]? pdf = null;
                    string result;
                    try
                    {
                        fill(new Ctx(doc, style, alignment, wrapped));
                        configure?.Invoke(doc);
                        pdf = Save(doc);
                        result = Hex(pdf);
                    }
                    catch (Exception e)
                    {
                        result = e.GetType().Name + ":" + Hex(Encoding.UTF8.GetBytes(e.Message));
                    }

                    yield return (variant, pdf, result);
                }
    }

    internal static string Hex(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
