// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Checks the held-row rule that the remarks of <see cref="Caption"/> state (#295) against the
/// layout. <see cref="RulePredict"/> is written clause by clause from those remarks and reads
/// only the inputs the renderer reads: the heights of the row groups, the repeated header, the
/// caption's share, the element's vertical margins and the placement. The theory lays each table
/// out with the caption's gap swept through the values where the model changes its answer, and
/// with the table first on a page and below other content, and every cell must agree.
/// <para>The model holds three inputs fixed: a cell's bottom padding is 0, every line is 12 pt
/// (Courier 10) and the table has two columns of 100 pt. It therefore says nothing about bottom
/// padding, lines of other heights or other column counts. <see cref="CaptionDifferentialTests"/>
/// varies those. The page is 300 by 300 with a 20 pt margin, so the content box is 260 tall, and a
/// one-line caption takes 12 pt plus its gap.</para>
/// </summary>
public sealed class CaptionRuleTests
{
    private const double Line = 12;
    private const double Page = 260;

    // A row group the rule reads: its height, whether a RowSpan joins its rows (such a group is
    // never cut), the padding above the first line of its cell (the bottom padding is 0), and its
    // number of lines.
    private sealed record Group(double Height, bool Span, double Pad, int Lines);

    // One letter per row group. S is one line, U 18 lines (216 pt), T 20 lines (240 pt), V 21
    // lines (252 pt, which fits an empty page whole only without a header), X 25 lines (300 pt,
    // which fits no page), Z a cell with 200 pt of padding above 5 lines (260 pt, exactly a page),
    // G a RowSpan group of two rows of 120 pt and K one of three rows of 84 pt. The heights of G
    // and K are padding, which no change of the text takes back.
    private static Group Kind(char c) => c switch
    {
        'S' => new(Line, false, 0, 1),
        'U' => new(216, false, 0, 18),
        'T' => new(240, false, 0, 20),
        'V' => new(252, false, 0, 21),
        'X' => new(300, false, 0, 25),
        'Z' => new(260, false, 200, 5),
        'G' => new(240, true, 0, 0),
        'K' => new(252, true, 0, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(c)),
    };

    /// <summary>
    /// The rule of the remarks, clause by clause. Returns whether the save succeeds.
    /// </summary>
    /// <param name="groups">The row groups in table order.</param>
    /// <param name="headerRows">The repeated header rows, each one line.</param>
    /// <param name="placement">Where the caption sits.</param>
    /// <param name="gap">The caption's gap.</param>
    /// <param name="margins">The element's top and bottom margin together.</param>
    private static bool RulePredict(
        IReadOnlyList<Group> groups, int headerRows, CaptionPlacement placement, double gap,
        double margins)
    {
        var page = Page - margins;
        var header = headerRows * Line;
        var reserve = Line + gap;

        // A row that fits an empty page under the header rows is whole. A row that does not is cut
        // between its lines when it is single, is not a header row, and its cell can place a line
        // on that page. Without a caption a row that is neither is refused, and the same holds with
        // one. A RowSpan group whose cells hold more text can instead have them read unbroken, which
        // shortens it (#679, see TableElement); the heights of G and K come from padding, which that
        // does not shorten, so the model has no such group.
        static bool Cuts(Group g, double room) => !g.Span && g.Pad + Line <= room;
        foreach (var g in groups)
            if (header + g.Height > page && !Cuts(g, page - header))
                return false;

        // The caption holds the first group when it is before, the last when it is after. A held
        // group that is whole must fit beside the header and the caption. One that is cut needs a
        // line above the caption's share.
        var held = groups[placement == CaptionPlacement.Before ? 0 : groups.Count - 1];
        return header + held.Height <= page
            ? header + held.Height + reserve <= page
            : held.Pad + Line <= page - header - reserve;
    }

    // The lines the model expects a single held row to place on each page, for its fixed inputs.
    private static int[] SlicesOf(
        Group row, int headerRows, CaptionPlacement placement, double gap, double margins)
    {
        var page = Page - margins;
        var header = headerRows * Line;
        var reserve = Line + gap;
        if (header + row.Height + reserve <= page) return [row.Lines];
        var first = (int)Math.Floor((page - header - reserve - row.Pad + 0.001) / Line);
        var later = (int)Math.Floor(
            (page - header - (placement == CaptionPlacement.Before ? 0 : reserve) - row.Pad + 0.001) / Line);
        var slices = new List<int>();
        var left = row.Lines;
        for (var take = first; left > 0; take = later)
        {
            slices.Add(Math.Min(take, left));
            left -= take;
        }

        return [.. slices];
    }

    private static readonly string[] Specs =
    [
        "S", "U", "T", "V", "X", "Z", "G", "K",
        "ST", "TS", "SU", "US", "SV", "VS", "SX", "XS", "SZ", "ZS", "SG", "GS", "SK", "KS",
        "TT", "STS", "TST", "SST", "XX",
    ];

    // The element's top and bottom margins: none, 10 and 10, and 30 above.
    private static readonly (double Top, double Bottom)[] Margins = [(0, 0), (10, 10), (30, 0)];

    public static TheoryData<string, int, CaptionPlacement, int, bool> Cases()
    {
        var data = new TheoryData<string, int, CaptionPlacement, int, bool>();
        foreach (var headers in new[] { 0, 1, 2 })
            foreach (var placement in new[] { CaptionPlacement.Before, CaptionPlacement.After })
                foreach (var margin in new[] { 0, 1, 2 })
                    foreach (var above in new[] { false, true })
                    {
                        foreach (var spec in Specs)
                            data.Add(spec, headers, placement, margin, above);
                    }

        return data;
    }

    private static string Text(int lines, int id) =>
        string.Join((char)10, Enumerable.Range(0, lines).Select(k => $"r{id}x{k:D9}"));

    private static TableElement Build(
        string spec, int headerRows, CaptionPlacement placement, double gap, int margin)
    {
        var (top, bottom) = Margins[margin];
        var table = new TableElement
        {
            DefaultCellStyle = Courier10,
            Caption = new Caption("CAPT", Courier10) { Spacing = gap },
            CaptionPlacement = placement,
            Margins = new EdgeInsets(top, 0, bottom, 0),
        };
        table.SetColumnWidths(100, 100);
        static Cell Of(string text, double above = 0, double below = 0, int rowSpan = 1) =>
            new(text) { Padding = new EdgeInsets(above, 0, below, 0), RowSpan = rowSpan };
        for (var h = 0; h < headerRows; h++)
        {
            var header = table.AddRow(true);
            header.AddCell(Of("HDR"));
            header.AddCell(Of("H2"));
        }

        var id = 0;
        foreach (var c in spec)
        {
            var group = Kind(c);
            if (c is 'G' or 'K')
            {
                var rows = c == 'G' ? 2 : 3;
                var pad = c == 'G' ? 54 : 36;
                var first = table.AddRow();
                first.AddCell(Of("a", rowSpan: rows));
                first.AddCell(Of("b", pad, pad));
                for (var r = 1; r < rows; r++) table.AddRow().AddCell(Of("c", pad, pad));
            }
            else
            {
                var row = table.AddRow();
                row.AddCell(Of(Text(group.Lines, id), group.Pad));
                row.AddCell(Of(string.Empty, group.Pad));
            }

            id++;
        }

        return table;
    }

    // A renderer of the caller's that lays the table out under a context it builds, which has no
    // fresh page, and returns the result unchanged. It is not part of the model: see
    // ACallersBuiltContextReadsTheCellsUnbrokenAndTheRuleIsNotPromisedThere.
    private sealed class BuiltContext(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) =>
            inner.Layout(new LayoutContext(context.Area));

        public void Draw(DrawContext ctx) => inner.Draw(ctx);
    }

    private static byte[]? TrySave(TableElement table, bool above, bool builtContext = false)
    {
        using var doc = Doc();
        if (above) doc.Add(new Paragraph("ABOVE", Courier10));
        if (builtContext) doc.Add(new BuiltContext(new Rendering.Table.TableRenderer(table)));
        else doc.Add(table);
        try
        {
            return Save(doc);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static int[] RowZeroLines(byte[] pdf) =>
    [
        .. PageTexts(pdf)
            .Select(page => page.Count(t => t.StartsWith("r0x", StringComparison.Ordinal)))
            .Where(n => n > 0),
    ];

    /// <summary>
    /// For each table, the caption's gap swept through 0, the values where the rule changes its
    /// answer and half a point either side of them, the model and the layout agree on whether the
    /// save succeeds. For a table of one row that is cut, the lines on each page agree as well.
    /// </summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public void TheHeldRowRuleAgreesWithTheLayout(
        string spec, int headerRows, CaptionPlacement placement, int margin, bool above)
    {
        var groups = spec.Select(Kind).ToArray();
        var margins = Margins[margin].Top + Margins[margin].Bottom;
        var held = groups[placement == CaptionPlacement.Before ? 0 : groups.Length - 1];
        var page = Page - margins;
        var header = headerRows * Line;

        var gaps = new SortedSet<double> { 0, 4, 8, 50, 100, 200, 224, 236, 250 };
        foreach (var edge in new[] { page - header - held.Height - Line, page - header - Line - held.Pad - Line })
            foreach (var step in new[] { -0.5, 0, 0.5 })
                if (edge + step is >= 0 and <= 250) gaps.Add(edge + step);

        var disagreements = new List<string>();
        foreach (var gap in gaps)
        {
            var expected = RulePredict(groups, headerRows, placement, gap, margins);
            var pdf = TrySave(Build(spec, headerRows, placement, gap, margin), above);
            if (expected != (pdf is not null))
            {
                disagreements.Add($"gap {gap.ToString(CultureInfo.InvariantCulture)}: model "
                    + $"{(expected ? "saves" : "refuses")}, layout {(pdf is not null ? "saves" : "refuses")}");
                continue;
            }

            if (pdf is not null && groups.Length == 1 && !groups[0].Span && !above)
            {
                var want = SlicesOf(groups[0], headerRows, placement, gap, margins);
                var got = RowZeroLines(pdf);
                if (!want.SequenceEqual(got))
                    disagreements.Add($"gap {gap.ToString(CultureInfo.InvariantCulture)}: model slices "
                        + $"[{string.Join(",", want)}], layout [{string.Join(",", got)}]");
            }
        }

        Assert.True(disagreements.Count == 0,
            $"{spec} headers={headerRows} {placement} margins={margins} above={above}: "
            + string.Join("; ", disagreements));
    }

    /// <summary>
    /// A renderer of the caller's that builds its own context gives the table no fresh page, and
    /// the table reads its cells unbroken there, so the held-row rule is not promised under it.
    /// Pins one input where the two differ: a last row of 25 lines after a one-line row, caption
    /// after, a gap of 100 pt. The document's layout cuts the 25-line row between its lines and
    /// saves, and the built context refuses it.
    /// </summary>
    [Fact]
    public void ACallersBuiltContextReadsTheCellsUnbrokenAndTheRuleIsNotPromisedThere()
    {
        Assert.NotNull(TrySave(Build("SX", 0, CaptionPlacement.After, 100, 0), false));
        Assert.Null(TrySave(Build("SX", 0, CaptionPlacement.After, 100, 0), false, builtContext: true));
    }
}
