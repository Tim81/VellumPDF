// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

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
/// Pins which message each caption refusal gives today (#295), by element, reason and the context
/// the renderer is laid out in. The remarks of <see cref="Caption"/> promise only that the save
/// throws <see cref="InvalidOperationException"/>, so these cases record current behaviour and are
/// not a documented contract. The page is 300 by 300 with a 20 pt margin, so the content box is
/// 260 tall, and a one-line caption in 10 pt Courier takes 12 pt plus its gap.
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

    private static string Lines(int n) =>
        string.Join((char)10, Enumerable.Range(0, n).Select(k => "x" + k));

    private static TableElement Plain(double gap)
    {
        var table = new TableElement
        {
            DefaultCellStyle = Courier10,
            Caption = Gap(gap),
            CaptionPlacement = CaptionPlacement.After,
        };
        table.SetColumnWidths(100, 100);
        return table;
    }

    private static void AddRow(TableElement table, string text, double padding = 0, bool header = false)
    {
        var row = table.AddRow(header);
        row.AddCell(new Cell(text) { Padding = new EdgeInsets(padding, 0, padding, 0) });
        row.AddCell(new Cell(string.Empty) { Padding = EdgeInsets.Zero });
    }

    // Two rows, the last of them held by a caption after: a twenty-line row, then one line. At a
    // gap of 236.5 the last row does not fit beside the caption on the first page, so the table
    // moves it, and the document lays out that later piece.
    private static TableElement Later()
    {
        var table = Plain(236.5);
        AddRow(table, Lines(20));
        AddRow(table, "s");
        return table;
    }

    // A repeated header of 272 pt (130 pt of padding above and below one line) on a 260 pt page.
    private static TableElement TallHeader()
    {
        var table = Plain(6);
        AddRow(table, "h", 130, true);
        AddRow(table, "s");
        AddRow(table, "s");
        return table;
    }

    // A RowSpan group of 304 pt, rows 0 and 1, then one more row. The height is padding, which no
    // reflow of the text takes back.
    private static TableElement TallGroup()
    {
        var table = Plain(6);
        var first = table.AddRow();
        first.AddCell(new Cell("a") { Padding = EdgeInsets.Zero, RowSpan = 2 });
        first.AddCell(new Cell("b") { Padding = new EdgeInsets(70, 0, 70, 0) });
        table.AddRow().AddCell(new Cell("c") { Padding = new EdgeInsets(70, 0, 70, 0) });
        AddRow(table, "s");
        return table;
    }

    // A first row whose cell needs 362 pt for its padding and one line, then one more row.
    private static TableElement TallCell()
    {
        var table = Plain(6);
        AddRow(table, "c", 175);
        AddRow(table, "s");
        return table;
    }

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
        ("table-after-later-piece-held-row", false,
            () => Later()),
        ("table-after-header-taller-than-page", false,
            () => TallHeader()),
        ("table-after-rowspan-group-taller-than-page", false,
            () => TallGroup()),
        ("table-after-cell-needs-more-than-a-page", false,
            () => TallCell()),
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

    // The messages as they are today, measured from this grid. The first twelve refusals follow
    // one pattern: the document's own context and a pass-through of it name the caption, a built
    // or narrowed context names it only for a table's held rows, and a renderer that answers its
    // own Nothing never does. The four after them are measured one by one: the refusal of a later
    // piece is raised by the document itself and names the caption on every path, and a table's
    // refusals that the caption did not cause name it everywhere except under the renderer's own
    // Nothing. The remarks promise none of this (see "The message of a refusal"); the cases pin
    // current behaviour, so a change in them is a decision to make, not a regression to undo.
    private static bool NamesTheCaption(string id, bool heldRows, string path) => id switch
    {
        "table-after-later-piece-held-row" => true,
        "table-after-header-taller-than-page"
            or "table-after-rowspan-group-taller-than-page"
            or "table-after-cell-needs-more-than-a-page" => !path.StartsWith("own-", StringComparison.Ordinal),
        _ => path switch
        {
            "direct" or "doc" => true,
            "new" or "with" or "inset" => heldRows,
            _ => false,
        },
    };

    /// <summary>
    /// Pins the message each refusal gives today, for each element, reason and context path. The
    /// remarks of <see cref="Caption"/> do not promise it.
    /// </summary>
    [Theory]
    [MemberData(nameof(MessageCases))]
    public void ARefusalGivesTheMessagePinnedHereForItsElementReasonAndContext(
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
            NamesTheCaption(id, heldRows, path),
            message.Contains("caption", StringComparison.OrdinalIgnoreCase));
    }

    private static string Refusal(Document doc) =>
        Assert.Throws<InvalidOperationException>(() => Save(doc)).Message;
}
