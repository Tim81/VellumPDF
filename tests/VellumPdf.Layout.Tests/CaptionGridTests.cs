// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Images;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The two grids the remarks of <see cref="Caption"/> state (#295), each enforced from a data table
/// that mirrors the remarks: which message a caption refusal gives, by element, reason and the
/// context the renderer is laid out in, and which table rows the caption holds. The page is 300 by
/// 300 with a 20 pt margin, so the content box is 260 tall, and a one-line caption in 10 pt
/// Courier takes 12 pt plus its gap.
/// </summary>
public sealed class CaptionGridTests
{
    private const string General = "An element is too tall to fit on a single page";

    private static readonly TextStyle Courier20 =
        new() { Font = Standard14.Courier, FontSize = 20 };

    private static readonly string TallCaption = string.Join(" ", Enumerable.Repeat("word", 250));

    // A renderer of the caller's that passes the built-in renderer the document's context ("doc"),
    // a context it built ("new") or a narrowed one ("with", "inset"), and returns the result
    // unchanged, or answers its own Nothing where the built-in renderer does ("own-" and a path).
    private sealed class Through(IRenderer inner, string path) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            var own = path.StartsWith("own-", StringComparison.Ordinal);
            var how = own ? path[4..] : path;
            var a = context.Area;
            var area = how == "inset"
                ? new LayoutBox(a.X + 5, a.Y + 5, a.Width - 10, a.Height - 10)
                : new LayoutBox(a.X, a.Y, a.Width, a.Height);
            var ctx = how switch
            {
                "doc" => context,
                "new" => new LayoutContext(area),
                _ => context.WithArea(area),
            };
            var result = inner.Layout(ctx);
            return own && result.Status == LayoutResult.Outcome.Nothing
                ? LayoutResult.Nothing()
                : result;
        }

        public void Draw(DrawContext ctx) => inner.Draw(ctx);
    }

    private static TableElement OneRow(double padding, CaptionPlacement placement, Caption caption)
    {
        var table = new TableElement
        {
            DefaultCellStyle = Courier10,
            Caption = caption,
            CaptionPlacement = placement,
        };
        table.SetColumnWidths(200);
        table.AddRow().AddCell(new Cell("a") { Padding = new EdgeInsets(padding, 6, padding, 6) });
        return table;
    }

    private static ListElement List(Caption caption, bool mixedFirstEntry)
    {
        var list = new ListElement(ListStyle.OrderedDecimal)
        {
            DefaultStyle = Courier10,
            Caption = caption,
        };
        if (mixedFirstEntry)
            list.Add(new ListItem([new TextRun("FIRSTITEM", Courier20)]) { Style = Courier10 });
        else
            list.Add("one");
        list.Add("second");
        return list;
    }

    private static LayoutImage Square(Caption caption, double width) =>
        new(BmpImageLoader.Load(ImageFitToPageTests.Bmp(10, 10)))
        {
            Width = width,
            Caption = caption,
            AltText = "A square",
        };

    private static Caption Gap(double gap) => new("CAPT", Courier10) { Spacing = gap };

    private static Caption Tall() => new(TallCaption, Courier10);

    // The refusals the caption code gives, one input each. HeldRows marks the one reason that is
    // kept under a context the renderer builds or narrows: a table's held rows that do not fit
    // beside the caption.
    private static readonly (string Id, bool HeldRows, Func<object> Make)[] Refusals =
    [
        ("table-before-caption-taller-than-page", false,
            () => OneRow(10, CaptionPlacement.Before, Tall())),
        ("table-after-caption-taller-than-page", false,
            () => OneRow(10, CaptionPlacement.After, Tall())),
        ("table-before-gap-leaves-no-height", false,
            () => OneRow(10, CaptionPlacement.Before, Gap(250))),
        ("table-before-row-does-not-fit", true,
            () => OneRow(119, CaptionPlacement.Before, Gap(6))),
        ("table-after-row-does-not-fit", true,
            () => OneRow(119, CaptionPlacement.After, Gap(6))),
        ("table-after-gap-leaves-no-height", true,
            () => OneRow(10, CaptionPlacement.After, Gap(250))),
        ("list-caption-taller-than-page", false, () => List(Tall(), false)),
        ("list-first-entry-does-not-fit", false, () => List(Gap(240), true)),
        ("list-gap-leaves-no-height", false, () => List(Gap(250), false)),
        ("image-caption-taller-than-page", false, () => Square(Tall(), 40)),
        ("image-does-not-fit", false, () => Square(Gap(6), 250)),
        ("image-gap-leaves-no-height", false, () => Square(Gap(250), 40)),
    ];

    private static readonly string[] Paths =
        ["direct", "doc", "new", "with", "inset", "own-doc", "own-new", "own-with"];

    public static TheoryData<string, string> MessageCases()
    {
        var data = new TheoryData<string, string>();
        foreach (var refusal in Refusals)
            foreach (var path in Paths)
                data.Add(refusal.Id, path);
        return data;
    }

    // The rule of the remarks, "Which message names the caption": the document's own context and a
    // pass-through of it name the caption, a built or narrowed context names it only for the held
    // rows, and a renderer that answers its own Nothing never does.
    private static bool NamesTheCaption(bool heldRows, string path) => path switch
    {
        "direct" or "doc" => true,
        "new" or "with" or "inset" => heldRows,
        _ => false,
    };

    /// <summary>
    /// A refusal gives the message the remarks of <see cref="Caption"/> say it gives, for each
    /// element, reason and context path.
    /// </summary>
    [Theory]
    [MemberData(nameof(MessageCases))]
    public void ARefusalGivesTheMessageTheRemarksStateForItsElementReasonAndContext(
        string id, string path)
    {
        var (_, heldRows, make) = Refusals.Single(r => r.Id == id);
        var element = make();
        using var doc = Doc();
        if (path == "direct")
        {
            switch (element)
            {
                case TableElement table: doc.Add(table); break;
                case ListElement list: doc.Add(list); break;
                default: doc.Add((LayoutImage)element); break;
            }
        }
        else
        {
            IRenderer inner = element switch
            {
                TableElement table => new Rendering.Table.TableRenderer(table),
                ListElement list => new Rendering.ListRenderer(list),
                _ => new Rendering.LayoutImageRenderer((LayoutImage)element),
            };
            doc.Add(new Through(inner, path));
        }

        var message = Refusal(doc);
        Assert.StartsWith(General, message, StringComparison.Ordinal);
        Assert.Equal(
            NamesTheCaption(heldRows, path),
            message.Contains("caption", StringComparison.OrdinalIgnoreCase));
    }

    // A table of rows, one letter each: S is one line, T twenty lines (240 pt, which fits an empty
    // page whole), X twenty-five lines (300 pt, which does not), h a header row of one line, and G
    // a RowSpan group of two rows of ten lines. Rows are numbered from 0 for the shape.
    private static TableElement Rows(string spec, CaptionPlacement placement, double gap)
    {
        var table = new TableElement
        {
            DefaultCellStyle = Courier10,
            Caption = Gap(gap),
            CaptionPlacement = placement,
        };
        table.SetColumnWidths(100, 100);
        var id = 0;
        static string Text(int lines, int id) =>
            string.Join((char)10, Enumerable.Range(0, lines).Select(k => $"r{id}x{k}"));
        static Cell Of(string text, int rowSpan = 1) =>
            new(text) { Padding = EdgeInsets.Zero, RowSpan = rowSpan };
        foreach (var c in spec)
        {
            if (c == 'h')
            {
                var header = table.AddRow(true);
                header.AddCell(Of("HDR"));
                header.AddCell(Of("H2"));
            }
            else if (c == 'G')
            {
                var first = table.AddRow();
                first.AddCell(Of(Text(10, id), 2));
                first.AddCell(Of(Text(10, id + 1)));
                table.AddRow().AddCell(Of(Text(10, id + 2)));
                id += 3;
            }
            else
            {
                var row = table.AddRow();
                row.AddCell(Of(Text(c switch { 'S' => 1, 'T' => 20, _ => 25 }, id)));
                row.AddCell(Of(string.Empty));
                id++;
            }
        }

        return table;
    }

    // The lines of each row on each page, "C" marking the page that holds the caption.
    private static string Shape(byte[] pdf) => string.Join("|", PageTexts(pdf).Select(page =>
    {
        var lines = new SortedDictionary<int, int>();
        foreach (var text in page.Where(t => t.Length > 2 && t[0] == 'r' && t.Contains('x')))
        {
            var row = int.Parse(text[1..text.IndexOf('x')], CultureInfo.InvariantCulture);
            lines[row] = lines.GetValueOrDefault(row) + 1;
        }

        return (page.Contains("CAPT") ? "C" : string.Empty)
            + "[" + string.Join(",", lines.Select(kv => kv.Key + ":" + kv.Value)) + "]";
    }));

    // Mirrors "Which table rows are held with the caption". For each table and placement: the
    // largest gap in steps of 0.5 pt that saves (-1 when none does, because the header rows and
    // the held row do not fit with the caption's line), and the shape at a gap of 0, empty where
    // that is refused. The rows that are not held (the T after a first S with the caption before,
    // the T before a last S with the caption after) do not change the boundary.
    private static readonly
        (string Rows, CaptionPlacement Placement, double Largest, string Shape)[] Held =
    [
        ("T", CaptionPlacement.Before, 8, "C[0:20]"),
        ("T", CaptionPlacement.After, 8, "C[0:20]"),
        ("X", CaptionPlacement.Before, 236, "C[0:20]|[0:5]"),
        ("X", CaptionPlacement.After, 236, "[0:20]|C[0:5]"),
        ("ST", CaptionPlacement.Before, 236, "C[0:1]|[1:20]"),
        ("ST", CaptionPlacement.After, 8, "[0:1]|C[1:20]"),
        ("TS", CaptionPlacement.Before, 8, "C[0:20]|[1:1]"),
        ("TS", CaptionPlacement.After, 236, "[0:20]|C[1:1]"),
        ("TT", CaptionPlacement.Before, 8, "C[0:20]|[1:20]"),
        ("TT", CaptionPlacement.After, 8, "[0:20]|C[1:20]"),
        ("SX", CaptionPlacement.Before, 236, "C[0:1,1:19]|[1:6]"),
        ("SX", CaptionPlacement.After, 236, "[0:1,1:19]|C[1:6]"),
        ("XS", CaptionPlacement.Before, 236, "C[0:20]|[0:5,1:1]"),
        ("XS", CaptionPlacement.After, 236, "[0:21]|C[0:4,1:1]"),
        ("STS", CaptionPlacement.Before, 236, "C[0:1]|[1:20,2:1]"),
        ("STS", CaptionPlacement.After, 236, "[0:1,1:20]|C[2:1]"),
        ("SST", CaptionPlacement.Before, 236, "C[0:1,1:1]|[2:20]"),
        ("SST", CaptionPlacement.After, 8, "[0:1,1:1]|C[2:20]"),
        ("TTS", CaptionPlacement.Before, 8, "C[0:20]|[1:20,2:1]"),
        ("TTS", CaptionPlacement.After, 236, "[0:20]|[1:20]|C[2:1]"),
        ("STT", CaptionPlacement.Before, 236, "C[0:1]|[1:20]|[2:20]"),
        ("STT", CaptionPlacement.After, 8, "[0:1,1:20]|C[2:20]"),
        ("SSTS", CaptionPlacement.Before, 236, "C[0:1,1:1]|[2:20,3:1]"),
        ("SSTS", CaptionPlacement.After, 236, "[0:1,1:1]|[2:20]|C[3:1]"),
        ("TST", CaptionPlacement.Before, 8, "C[0:20]|[1:1,2:20]"),
        ("TST", CaptionPlacement.After, 8, "[0:20,1:1]|C[2:20]"),
        ("hT", CaptionPlacement.Before, -1, ""),
        ("hT", CaptionPlacement.After, -1, ""),
        ("hTS", CaptionPlacement.Before, -1, ""),
        ("hTS", CaptionPlacement.After, 224, "[0:20]|C[1:1]"),
        ("hST", CaptionPlacement.Before, 224, "C[0:1]|[1:20]"),
        ("hST", CaptionPlacement.After, -1, ""),
        ("hX", CaptionPlacement.Before, 224, "C[0:19]|[0:6]"),
        ("hX", CaptionPlacement.After, 224, "[0:19]|C[0:6]"),
        ("G", CaptionPlacement.Before, 8, "C[0:10,1:10,2:10]"),
        ("G", CaptionPlacement.After, 8, "C[0:10,1:10,2:10]"),
        ("GS", CaptionPlacement.Before, 8, "C[0:10,1:10,2:10]|[3:1]"),
        ("GS", CaptionPlacement.After, 236, "[0:10,1:10,2:10]|C[3:1]"),
        ("SG", CaptionPlacement.Before, 236, "C[0:1]|[1:10,2:10,3:10]"),
        ("SG", CaptionPlacement.After, 8, "[0:1]|C[1:10,2:10,3:10]"),
        ("SSG", CaptionPlacement.Before, 236, "C[0:1,1:1]|[2:10,3:10,4:10]"),
        ("SSG", CaptionPlacement.After, 8, "[0:1,1:1]|C[2:10,3:10,4:10]"),
    ];

    public static TheoryData<string, CaptionPlacement, double, string> HeldCases()
    {
        var data = new TheoryData<string, CaptionPlacement, double, string>();
        foreach (var held in Held)
            data.Add(held.Rows, held.Placement, held.Largest, held.Shape);
        return data;
    }

    /// <summary>
    /// A table saves up to the gap the held rows allow and is refused half a point above it, and
    /// lays its rows out as the remarks of <see cref="Caption"/> say.
    /// </summary>
    [Theory]
    [MemberData(nameof(HeldCases))]
    public void TheRowsTheCaptionHoldsDecideWhereTheTableStopsSaving(
        string rows, CaptionPlacement placement, double largest, string shape)
    {
        if (largest >= 0)
        {
            using var atLargest = Of(Rows(rows, placement, largest));
            Save(atLargest);
            if (shape.Length > 0)
            {
                using var atZero = Of(Rows(rows, placement, 0));
                Assert.Equal(shape, Shape(Save(atZero)));
            }
        }

        using var above = Of(Rows(rows, placement, largest >= 0 ? largest + 0.5 : 0));
        Assert.StartsWith(General, Refusal(above), StringComparison.Ordinal);
    }

    private static Document Of(TableElement table)
    {
        var doc = Doc();
        doc.Add(table);
        return doc;
    }

    private static string Refusal(Document doc) =>
        Assert.Throws<InvalidOperationException>(() => Save(doc)).Message;
}
