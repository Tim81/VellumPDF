// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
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
/// Checks the effect of a table caption as a difference from the same table without one (#295),
/// over generated geometry, and does not model the table's own geometry. The generator varies
/// one to three columns of different widths, top and bottom padding of 0 to 40 pt on each cell,
/// a font size per cell (so lines of different heights), up to two header rows of one or two lines,
/// RowSpan groups, the element's vertical margins, and rows around the page boundary. Each table
/// is laid out on a 300 by 300 page with 20 pt margins (a 260 pt content box).
/// <para>For a caption of height plus gap R, three differences are checked, each against the same
/// table without a caption. The save outcome: with a caption before, the table saves when it saves
/// after a spacer of height R and starts on the spacer's page. With a caption after, it saves when
/// the whole table saves and the header with the last row group, laid out on a page R shorter,
/// does, and a held group that is whole on an empty page is whole on that page. The rows and lines
/// on each page, with a caption before: they equal those of the table after the spacer. The rows
/// and lines on each page, with a caption after: for the header with the last row group alone,
/// they equal those of the same rows without a caption on a page R shorter, and every page before
/// the first page that carries part of the last row equals the page of the table without a caption,
/// in the cells where both tables save and neither is read unbroken.
/// One class of cell is excluded from the comparison with a page R shorter, because that page
/// changes the comparison and not the table; see <see cref="ReferenceReadsUnbroken"/>.</para>
/// <para>The rule is checked over these 800 generated seeds and claimed for no others. A table
/// whose whole layout reads its cells unbroken (#679, see <see cref="Elements.Table.TableElement"/>),
/// header cells included, has a header of a different height in the full table than in the
/// comparison that holds only the header and the held group, so the comparison can disagree with
/// the captioned table there. That case is outside the rule and outside this test.</para>
/// </summary>
public sealed class CaptionDifferentialTests
{
    private sealed record CellSpec(int Lines, double Size, double Top, double Bottom);

    // One table row: a cell per column that the row holds, and whether it is a header row. A row
    // with SpanDown joins its first cell with the first cell of the next row (RowSpan 2); the
    // next row then holds no cell for the first column.
    private sealed record RowSpec(bool Header, bool SpanDown, bool Spanned, CellSpec[] Cells);

    private sealed record TableSpec(
        double[] Widths, RowSpec[] Rows, double MarginTop, double MarginBottom);

    private const double PageHeight = 300;
    private const double Content = 260;

    private static readonly (double Top, double Bottom)[] MarginChoices = [(0, 0), (10, 10), (30, 0), (0, 30)];

    private static readonly double[] Sizes = [8, 10, 12];

    private static string Describe(TableSpec t) =>
        "w=" + string.Join("/", t.Widths) + " m=" + t.MarginTop + "/" + t.MarginBottom + " " + string.Join(" ; ", t.Rows.Select(r =>
            (r.Header ? "H" : "") + (r.SpanDown ? "^" : "") + (r.Spanned ? "v" : "") + "[" + string.Join(" | ", r.Cells.Select(c => $"{c.Lines}@{c.Size}t{c.Top}b{c.Bottom}")) + "]"));

    private static CellSpec Cell(Random r, int maxLines)
    {
        var size = Sizes[r.Next(Sizes.Length)];
        var lines = r.Next(5) == 0 ? r.Next(14, 31) : r.Next(1, maxLines + 1);
        double Pad() => r.Next(3) == 0 ? Math.Round(r.NextDouble() * 40) : 0;
        return new CellSpec(lines, size, Pad(), Pad());
    }

    private static TableSpec Generate(int seed)
    {
        var r = new Random(seed * 7919 + 11);
        var cols = r.Next(1, 4);
        var widths = Enumerable.Range(0, cols).Select(_ => (double)new[] { 60, 80, 100 }[r.Next(3)]).ToArray();
        var rows = new List<RowSpec>();
        var headers = r.Next(3) == 0 ? 0 : r.Next(0, 3);
        for (var h = 0; h < headers; h++)
            rows.Add(new RowSpec(true, false, false, Enumerable.Range(0, cols)
                .Select(_ => new CellSpec(r.Next(1, 3), 10, 0, 0)).ToArray()));
        var data = r.Next(1, 5);
        for (var i = 0; i < data; i++)
        {
            var span = cols > 1 && i < data - 1 && r.Next(4) == 0;
            rows.Add(new RowSpec(false, span, false, Enumerable.Range(0, cols).Select(_ => Cell(r, 8)).ToArray()));
            if (span)
            {
                i++;
                rows.Add(new RowSpec(false, false, true, Enumerable.Range(1, cols - 1).Select(_ => Cell(r, 8)).ToArray()));
            }
        }

        var (top, bottom) = MarginChoices[r.Next(MarginChoices.Length)];
        return new TableSpec(widths, [.. rows], top, bottom);
    }

    // The rows the caption holds: the header rows with the first data row group (before) or the
    // last (after). A group is a spanning row and the row it spans.
    private static TableSpec HeldOnly(TableSpec t, CaptionPlacement placement)
    {
        var header = t.Rows.TakeWhile(x => x.Header).ToList();
        var data = t.Rows.Skip(header.Count).ToList();
        var groups = new List<List<RowSpec>>();
        for (var i = 0; i < data.Count; i++)
        {
            var g = new List<RowSpec> { data[i] };
            if (data[i].SpanDown) g.Add(data[++i]);
            groups.Add(g);
        }

        var held = placement == CaptionPlacement.Before ? groups[0] : groups[^1];
        return t with { Rows = [.. header, .. held] };
    }

    private static Table BuildTable(TableSpec t, Caption? caption, CaptionPlacement placement)
    {
        var table = new TableElement
        {
            DefaultCellStyle = Courier10,
            Caption = caption,
            CaptionPlacement = placement,
            Margins = new EdgeInsets(t.MarginTop, 0, t.MarginBottom, 0),
        };
        table.SetColumnWidths(t.Widths);
        var id = 0;
        foreach (var spec in t.Rows)
        {
            var row = table.AddRow(spec.Header);
            var col = spec.Spanned ? 1 : 0;
            foreach (var c in spec.Cells)
            {
                var tokens = string.Join((char)10, Enumerable.Range(0, c.Lines)
                    .Select(k => (spec.Header ? "H" : string.Empty) + id + "." + col + "." + k));
                row.AddCell(new Cell(tokens)
                {
                    Style = new TextStyle { Font = Courier10.Font, FontSize = c.Size },
                    Padding = new EdgeInsets(c.Top, 0, c.Bottom, 0),
                    RowSpan = spec.SpanDown && col == 0 ? 2 : 1,
                });
                col++;
            }

            id++;
        }

        return new Table(table);
    }

    // Wraps TableElement so the tests below read as table-in-document operations.
    private sealed record Table(TableElement Element);

    // How a table is laid out: refused, whole on one page, cut over several, or with its cells read
    // unbroken. A cell read unbroken is drawn as running text, so a line of text that is neither a
    // token nor a marker (caption, spacer, content above) is the sign of it.
    private static string Decision(byte[]? pdf)
    {
        if (pdf is null) return "refused";
        var pages = PageTexts(pdf);
        // A cell with another after it on its baseline ends in the space of #588.
        return pages.SelectMany(p => p).Select(t => t.TrimEnd(' ')).Any(t => !IsMarker(t) && !Token.IsMatch(t)) ? "unbroken"
            : pages.Count > 1 ? "cut" : "whole";
    }

    // A line that is not table content: the caption, the spacer and the content above.
    private static bool IsMarker(string text) => text is "CAPT" or "SP" or "ABOVE";

    // A table read unbroken draws its cells as running text, so its tokens run together and wrap
    // mid-token; only the page that carries any table content is told apart from one that does not.
    private static bool HasTableContent(IEnumerable<string> page) => page.Any(t => !IsMarker(t));

    // Every token of a page, whether the line holds one of them or, once the cells are read
    // unbroken, several run together.
    private static IEnumerable<string> Words(IEnumerable<string> page) =>
        page.SelectMany(t => t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Where(w => Token.IsMatch(w));

    private static readonly Regex Token = new(@"^H?\d+\.\d+\.\d+$", RegexOptions.Compiled);

    // The lines of each table cell on each page, the caption and spacer marked, as text.
    private static string Pages(byte[] pdf) => string.Join("|", PageTexts(pdf).Select(page =>
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var text in Words(page))
        {
            var cell = text[..text.LastIndexOf('.')];
            counts[cell] = counts.GetValueOrDefault(cell) + 1;
        }

        return string.Join(",", counts.Select(kv => kv.Key + ":" + kv.Value));
    }).Where(s => s.Length > 0));

    // One signature per page, empty pages kept, and the highest row id the page carries (-1 for none).
    private static List<(string Sig, int MaxRow)> PageSigs(byte[] pdf) => [.. PageTexts(pdf).Select(page =>
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var max = -1;
        foreach (var text in Words(page))
        {
            var cell = text[..text.LastIndexOf('.')];
            counts[cell] = counts.GetValueOrDefault(cell) + 1;
            max = Math.Max(max, int.Parse(cell.TrimStart('H').Split('.')[0], CultureInfo.InvariantCulture));
        }

        return (string.Join(",", counts.Select(kv => kv.Key + ":" + kv.Value)), max);
    })];

    private static Caption Cap(double gap) => new("CAPT", Courier10) { Spacing = gap };

    [ThreadStatic]
    private static string? LastRefusal;

    private static byte[]? TrySave(Table table, double pageHeight, double? spacer, bool above, out string? failure)
    {
        failure = null;
        using var doc = Doc(pageHeight);
        if (above) doc.Add(new Paragraph("ABOVE", Courier10));
        if (spacer is { } s)
            doc.Add(new Paragraph("SP", new TextStyle { Font = Courier10.Font, FontSize = 10, Leading = s }));
        doc.Add(table.Element);
        try
        {
            return Save(doc);
        }
        catch (InvalidOperationException e)
        {
            LastRefusal = e.Message;
            return null;
        }
        catch (Exception e)
        {
            failure = e.GetType().Name + ": " + e.Message;
            return null;
        }
    }

    public static TheoryData<int> Seeds()
    {
        var data = new TheoryData<int>();
        for (var i = 0; i < 20; i++) data.Add(i);
        return data;
    }

    private const int PerBlock = 40;

    // The comparison models the caption's reserve as a page R shorter, and a shorter page also
    // changes which rows can be cut. When the held row is cut on a full page, but the shorter page
    // cannot hold one line of a cell under the header rows, CanCut is false there
    // (TableRenderer.cs:1595-1601, through CellBeyondProgress, :1633, which returns a cell when
    // box.Y + headerHeight + one line + padding goes past box.Bottom), and the comparison table
    // reads the row unbroken and saves. The captioned table keeps the full page, cuts the row, and
    // is refused because no line fits above its reserve (NothingFor, :1713). The difference is in
    // the comparison, not in the captioned table. The class is defined by output, not by that
    // mechanism: the full page cuts, the shorter page reads a cell unbroken, and the captioned table
    // is refused. The mechanism above is the one traced, for one table (the probe at the end of this
    // file measures its threshold). A run over other generators has also shown the shorter page
    // reading the header cells unbroken and cutting the row; that was not traced here, and the
    // captioned outcome is the same.
    private static bool ReferenceReadsUnbroken(string full, string shortPage, bool captionedSaves) =>
        full == "cut" && shortPage == "unbroken" && !captionedSaves;

    [Theory]
    [MemberData(nameof(Seeds))]
    public void TheCaptionIsADifferenceFromTheSameTableWithoutOne(int block)
    {
        var failures = new List<string>();
        var checkedOutcomes = 0;
        var checkedPages = 0;
        var checkedEarlier = 0;
        var checkedEarlierCells = 0;
        var afterCells = 0;
        var checkedBefore = 0;
        var checkedAfter = 0;
        for (var n = 0; n < PerBlock; n++)
        {
            var seed = block * PerBlock + n;
            var spec = Generate(seed);
            var r = new Random(seed * 31 + 5);
            foreach (var placement in new[] { CaptionPlacement.Before, CaptionPlacement.After })
            {
                var gaps = new[] { 0.0, 6, Math.Round(r.NextDouble() * 100) / 2, Math.Round(r.NextDouble() * 300) / 2 };
                foreach (var gap in gaps)
                {
                    var above = r.Next(3) == 0;
                    var reserve = 12 + gap;
                    var id = $"seed {seed} {placement} gap {gap.ToString(CultureInfo.InvariantCulture)} above {above}";
                    var held = HeldOnly(spec, placement);
                    var captioned = TrySave(BuildTable(spec, Cap(gap), placement), PageHeight, null, above, out var f1);
                    var plain = TrySave(BuildTable(spec, null, placement), PageHeight, null, above, out var f2);
                    var heldShort = TrySave(BuildTable(held, null, placement), PageHeight - reserve, null, false, out var f3);
                    var heldFull = TrySave(BuildTable(held, null, placement), PageHeight, null, false, out _);
                    if (f1 is not null || f2 is not null || f3 is not null)
                    {
                        failures.Add($"{id}: unexpected exception {f1 ?? f2 ?? f3}");
                        continue;
                    }

                    var decisionFull = Decision(heldFull);
                    var decisionShort = Decision(heldShort);
                    // A held group that is whole on an empty page is decided there, as without a
                    // caption, and has to stay whole in the room that is left.
                    var wholeThere = heldFull is not null && PageTexts(heldFull).Count == 1;
                    var wholeHere = heldShort is not null && heldFull is not null && Pages(heldShort) == Pages(heldFull);
                    bool predicted;
                    if (placement == CaptionPlacement.Before)
                    {
                        // The caption takes R off the first piece only: the table after a spacer of
                        // height R must start on that page. Content above only moves it to a page top.
                        var withSpacer = TrySave(BuildTable(spec, null, placement), PageHeight, reserve, false, out _);
                        predicted = plain is not null && withSpacer is not null && HasTableContent(PageTexts(withSpacer)[0]);
                    }
                    else
                    {
                        predicted = plain is not null && heldShort is not null && (!wholeThere || wholeHere);
                    }

                    checkedOutcomes++;
                    if (predicted != (captioned is not null)
                        && !(placement == CaptionPlacement.After && ReferenceReadsUnbroken(decisionFull, decisionShort, captioned is not null)))
                        failures.Add($"{id}: predicted {(predicted ? "saves" : "refuses")}, captioned {(captioned is not null ? "saves" : "refuses")}: {Describe(spec)}");

                    if (captioned is not null && !above && placement == CaptionPlacement.Before)
                    {
                        // The pages of a caption before: those of the table after a spacer of height R.
                        var spacer = TrySave(BuildTable(spec, null, placement), PageHeight, reserve, false, out _);
                        checkedPages++;
                        checkedBefore++;
                        if (spacer is null || Pages(spacer) != Pages(captioned))
                            failures.Add($"{id}: pages [{Pages(captioned)}] against spacer [{(spacer is null ? "refused" : Pages(spacer))}]: {Describe(spec)}");
                    }

                    if (placement == CaptionPlacement.After)
                        afterCells++;
                    if (placement == CaptionPlacement.After && captioned is not null && plain is not null
                        && Decision(plain) != "unbroken" && Decision(captioned) != "unbroken")
                    {
                        checkedEarlierCells++;
                        // Every page before the first page that carries part of the last row, in
                        // either table, holds the rows and lines it holds without the caption.
                        var firstHeld = spec.Rows.Length - (held.Rows.Length - spec.Rows.TakeWhile(x => x.Header).Count());
                        var capPages = PageSigs(captioned);
                        var plainPages = PageSigs(plain);
                        var stop = Math.Min(
                            capPages.FindIndex(x => x.MaxRow >= firstHeld) is var a and >= 0 ? a : capPages.Count,
                            plainPages.FindIndex(x => x.MaxRow >= firstHeld) is var b and >= 0 ? b : plainPages.Count);
                        for (var i = 0; i < stop; i++)
                        {
                            checkedEarlier++;
                            if (capPages[i].Sig != plainPages[i].Sig)
                                failures.Add($"{id}: page {i} before the last row holds [{capPages[i].Sig}] against [{plainPages[i].Sig}] without the caption: {Describe(spec)}");
                        }
                    }

                    if (placement == CaptionPlacement.After && !above)
                    {
                        // The pages of a caption after, for the held rows alone: those of the same
                        // rows on a page R shorter, whether the row is whole or cut.
                        var cap = TrySave(BuildTable(held, Cap(gap), placement), PageHeight, null, false, out _);
                        var shortRun = TrySave(BuildTable(held, null, placement), PageHeight - reserve, null, false, out _);
                        checkedPages++;
                        checkedAfter++;
                        var agree = wholeThere && !wholeHere
                            ? cap is null
                            : (cap is null) == (shortRun is null) && (cap is null || Pages(cap) == Pages(shortRun!));
                        if (!agree && !ReferenceReadsUnbroken(decisionFull, decisionShort, cap is not null))
                            failures.Add($"{id}: held pages captioned [{(cap is null ? "refused" : Pages(cap))}] against shorter page [{(shortRun is null ? "refused" : Pages(shortRun))}]: {Describe(held)}");
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures.Take(10)));
        Assert.True(checkedOutcomes == PerBlock * 8 && checkedPages > 0);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"caption differential block {block}: outcomes {checkedOutcomes}, before pages {checkedBefore}, after held pages {checkedAfter}, earlier pages {checkedEarlier} in {checkedEarlierCells} of {afterCells} After cells");
    }

    // The probe for the class above, on one table: the comparison table on a page R shorter than
    // 300 reads the row unbroken, and the page height at which it first cuts it is 158 pt, which is
    // the 40 pt of page margins, the table's 30 pt top margin, the 48 pt of header rows, the 28 pt
    // of padding and one 12 pt line. The captioned table, whose page is 300, is refused.
    [Fact]
    public void AReferenceOnAShorterPageCanReadUnbrokenARowThatTheCaptionedTableCuts()
    {
        var spec = new TableSpec(
            [80],
            [
                new RowSpec(true, false, false, [new CellSpec(2, 10, 0, 0)]),
                new RowSpec(true, false, false, [new CellSpec(2, 10, 0, 0)]),
                new RowSpec(false, false, false, [new CellSpec(28, 10, 28, 0)]),
            ],
            30,
            0);
        var flip = double.NaN;
        for (var h = 100.0; h <= 200; h++)
        {
            var pdf = TrySave(BuildTable(spec, null, CaptionPlacement.After), h, null, false, out _);
            if (Decision(pdf) == "cut")
            {
                flip = h;
                break;
            }
        }

        Assert.Equal("cut", Decision(TrySave(BuildTable(spec, null, CaptionPlacement.After), PageHeight, null, false, out _)));
        Assert.Equal("unbroken", Decision(TrySave(BuildTable(spec, null, CaptionPlacement.After), PageHeight - 144, null, false, out _)));
        Assert.False(double.IsNaN(flip), "the row is never cut between 100 and 200 pt");
        Assert.Equal(158, flip);
        Assert.Null(TrySave(BuildTable(spec, Cap(132), CaptionPlacement.After), PageHeight, null, false, out _));
    }
}
