// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.CaptionNumberingGridTests;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// <see cref="TextRun.CaptionReference"/> over the three kinds of target, with and without the label,
/// in each place a run can sit, before and after its target, with and without a chapter prefix, under
/// two claims (#301). One generated test saves a document with a reference to every counted caption in
/// it, and reads back from the saved file the text of each reference, the number text of each caption
/// and the destination of each link. The expected text is written here from the order of the elements
/// and the counter settings, with its own arithmetic, never from the library.
/// </summary>
public sealed class CaptionReferenceGridTests
{
    // Tokens: F figure, B figure in a block that is not an artifact, T table, S table of 40 rows that
    // splits over pages, L list; H0 and H1 a numbered heading of that level. B counts as a figure and S as a table.
    private static readonly string[] Orders =
    [
        "H0 F T L H0 F F T L H0 L F T B S",
        "F H0 F H1 T H1 L F H0 T F H1 L F S B",
    ];

    private static int KindOf(string token) => token is "F" or "B" ? 0 : token is "T" or "S" ? 1 : 2;

    // Label, format and start of each kind: figures count 1 2 3, tables from 3, lists as a b c.
    private static readonly (string Label, bool Alpha, int Start)[] Kinds =
    [
        ("Figuur", false, 1),
        ("Tabel", false, 3),
        ("Lijst", true, 1),
    ];

    private static readonly string[] Holders =
        ["paragraph", "table-cell", "list-1", "list-2", "list-3-deep", "caption", "note-block", "block-paragraph", "block-image"];

    public static TheoryData<string> Cells()
    {
        var data = new TheoryData<string>();
        for (var order = 0; order < Orders.Length; order++)
            foreach (var chapter in new[] { "null", "0", "1" })
                foreach (var holder in Holders)
                    foreach (var position in new[] { "before", "after" })
                        foreach (var label in new[] { true, false })
                            foreach (var claim in new[] { PdfConformance.None, PdfConformance.PdfA2a })
                                data.Add($"{order}|{chapter}|{holder}|{position}|{(label ? "label" : "bare")}|{claim}");
        return data;
    }

    private static string Numeral(int value, bool alpha)
    {
        if (!alpha) return value.ToString(CultureInfo.InvariantCulture);
        var letters = "";
        while (value > 0)
        {
            value--;
            letters = (char)('a' + value % 26) + letters;
            value /= 26;
        }

        return letters;
    }

    /// <summary>The count of every figure, table and list of an order, by token index: what a reference prints.</summary>
    private static Dictionary<int, string> Model(string[] tokens, int? chapterLevel)
    {
        var parts = new int[6];
        var counts = new int[3];
        var result = new Dictionary<int, string>();
        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            if (token[0] == 'H')
            {
                var at = token[1] - '0';
                parts[at]++;
                for (var k = at + 1; k < parts.Length; k++) parts[k] = 0;
                if (chapterLevel is { } through && through >= at)
                    for (var k = 0; k < counts.Length; k++) counts[k] = 0;
                continue;
            }

            var kind = KindOf(token);
            counts[kind] = counts[kind] == 0 ? Kinds[kind].Start : counts[kind] + 1;
            var chapter = chapterLevel is { } level
                ? string.Join(".", Enumerable.Range(0, level + 1).Select(k => parts[k].ToString(CultureInfo.InvariantCulture))) + "."
                : "";
            result[i] = chapter + Numeral(counts[kind], Kinds[kind].Alpha);
        }

        return result;
    }

    [Theory]
    [MemberData(nameof(Cells))]
    public void ACaptionReferencePrintsTheNumberOfItsCaption_andLinksToItsElement(string cell)
    {
        var parts = cell.Split('|');
        var tokens = Orders[int.Parse(parts[0], CultureInfo.InvariantCulture)].Split(' ');
        int? chapter = parts[1] == "null" ? null : int.Parse(parts[1], CultureInfo.InvariantCulture);
        var holder = parts[2];
        var before = parts[3] == "before";
        var includeLabel = parts[4] == "label";
        var claim = Enum.Parse<PdfConformance>(parts[5]);

        using var doc = Doc(height: 300, tagged: claim == PdfConformance.PdfA2a);
        doc.Timestamp = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero);
        doc.DocumentId = new byte[16];
        doc.Conformance = claim;
        doc.DrawNestedListLevels = true;
        var style = claim == PdfConformance.None
            ? Courier10
            : new TextStyle { FontRef = doc.LoadTrueTypeFont(DejaVuPath), FontSize = 10 };
        doc.HeadingNumbering = new HeadingNumbering();
        CaptionCounter Counter(int kind) => new()
        {
            Label = Kinds[kind].Label,
            Suffix = ":",
            Start = Kinds[kind].Start,
            Format = Kinds[kind].Alpha ? NumberingFormat.LowerAlpha : NumberingFormat.Decimal,
            ChapterLevel = chapter,
        };
        doc.CaptionNumbering = new CaptionNumbering { Figures = Counter(0), Tables = Counter(1), Lists = Counter(2) };

        var targets = Enumerable.Range(0, tokens.Length).Where(i => tokens[i][0] != 'H').ToList();
        if (before) AddReferences(doc, style, holder, targets, includeLabel);
        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            var anchor = "tg" + i.ToString(CultureInfo.InvariantCulture);
            var caption = new Caption("cap-" + i.ToString(CultureInfo.InvariantCulture), style);
            switch (token[0])
            {
                case 'H':
                    doc.Add(new Heading("hd" + i.ToString(CultureInfo.InvariantCulture), style) { Level = token[1] - '0' });
                    break;
                case 'F':
                    doc.Add(Image(10, 10, caption, width: 50, anchor: anchor));
                    break;
                case 'B':
                    doc.Add(new AnchoredBlock(150) { Position = AnchorPosition.TopLeft, RelativeTo = AnchorFrame.Page }
                        .Add(Image(10, 10, caption, width: 50, anchor: anchor)));
                    break;
                case 'T' or 'S':
                    var table = new TableElement { DefaultCellStyle = style, Caption = caption, Anchor = anchor };
                    table.SetColumnWidths(200);
                    for (var row = 0; row < (token == "S" ? 40 : 1); row++)
                        table.AddRow().AddCell("t" + i.ToString(CultureInfo.InvariantCulture));
                    doc.Add(table);
                    break;
                default:
                    doc.Add(new ListElement(ListStyle.Unordered) { DefaultStyle = style, Caption = caption, Anchor = anchor }
                        .Add("l" + i.ToString(CultureInfo.InvariantCulture)));
                    break;
            }
        }

        if (!before) AddReferences(doc, style, holder, targets, includeLabel);

        var pdf = Save(doc);
        var lines = PageContents(pdf).SelectMany(c => Tjs(c).Select(o => Decode(o, loose: true))).ToList();
        var expected = Model(tokens, chapter);

        // The text of each reference: everything between its markers.
        var all = string.Concat(lines);
        var references = Regex.Matches(all, @"<(?<i>\d+):(?<t>[^>]*)>")
            .ToDictionary(m => int.Parse(m.Groups["i"].Value, CultureInfo.InvariantCulture), m => m.Groups["t"].Value);
        Assert.Equal(targets.Count, references.Count);

        foreach (var target in targets)
        {
            var kind = KindOf(tokens[target]);
            var count = expected[target];

            // The caption's number text, read from its own line: what comes before the suffix.
            var marker = ": cap-" + target.ToString(CultureInfo.InvariantCulture);
            var line = Assert.Single(lines, l => l.EndsWith(marker, StringComparison.Ordinal));
            var captionNumber = line[..^marker.Length];
            Assert.Equal(Kinds[kind].Label + " " + count, captionNumber);

            // The reference equals it, with or without the label in front.
            var shown = references[target];
            Assert.True(
                shown == (includeLabel ? captionNumber : count),
                $"{cell}: the reference to target {target} reads '{shown}', the caption '{captionNumber}'");

            // The link goes to the element's own anchor, once.
            Assert.Single(LinkSupport.Links(pdf), l => l.Dest == "tg" + target.ToString(CultureInfo.InvariantCulture));
        }
    }

    // One holder for each target, each with its reference between markers that tell the reference apart
    // from the text around it: "<index:" before and ">" after.
    private static void AddReferences(Document doc, TextStyle style, string holder, List<int> targets, bool includeLabel)
    {
        TextRun[] Runs(int target) =>
        [
            new TextRun("<" + target.ToString(CultureInfo.InvariantCulture) + ":", style),
            TextRun.CaptionReference("tg" + target.ToString(CultureInfo.InvariantCulture), style, includeLabel),
            new TextRun(">", style),
        ];

        switch (holder)
        {
            case "paragraph":
                foreach (var t in targets) doc.Add(new Paragraph(Runs(t)));
                break;
            case "table-cell":
                var table = new TableElement { DefaultCellStyle = style };
                table.SetColumnWidths(200);
                foreach (var t in targets) table.AddRow().AddCell(new Cell(Runs(t)));
                doc.Add(table);
                break;
            case "list-1":
                var one = new ListElement(ListStyle.Unordered) { DefaultStyle = style };
                foreach (var t in targets) one.Add(new ListItem(Runs(t)));
                doc.Add(one);
                break;
            case "list-2":
                var two = new ListElement(ListStyle.Unordered) { DefaultStyle = style };
                foreach (var t in targets) two.Add(new ListItem("x", style).AddChild(new ListItem(Runs(t))));
                doc.Add(two);
                break;
            case "list-3-deep":
                var deep = new ListElement(ListStyle.Unordered) { DefaultStyle = style };
                foreach (var t in targets)
                    deep.Add(new ListItem("x", style).AddChild(new ListItem("y", style).AddChild(new ListItem(Runs(t)))));
                doc.Add(deep);
                break;
            case "caption":
                // The caption of an element that takes no number, so the counts of the others do not move.
                foreach (var t in targets) doc.Add(Image(10, 10, new Caption(Runs(t)) { Numbered = false }, width: 20));
                break;
            case "note-block":
                doc.Add(new NoteBlock(targets.Select(t => new Paragraph(Runs(t)))));
                break;
            case "block-image":
                // The caption of an image in a block that is not an artifact, which takes no number either.
                foreach (var t in targets)
                    doc.Add(new AnchoredBlock(150) { Position = AnchorPosition.TopRight, RelativeTo = AnchorFrame.Page }
                        .Add(Image(10, 10, new Caption(Runs(t)) { Numbered = false }, width: 20)));
                break;
            default:
                foreach (var t in targets)
                    doc.Add(new AnchoredBlock(150) { Position = AnchorPosition.TopRight, RelativeTo = AnchorFrame.Page }.Add(new Paragraph(Runs(t))));
                break;
        }
    }
}
