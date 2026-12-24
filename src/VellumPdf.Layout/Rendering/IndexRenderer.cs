// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// Renderer for <see cref="IndexElement"/>. Its lines hold a page label for each distinct label its
/// anchors are on, so how many labels a line holds depends on the pagination: it is a plan
/// dependent, and <see cref="DocumentRenderer"/> resolves it between measuring runs until its
/// lines stop changing. Page references cannot stand in for the labels, because a reference prints
/// one label for one anchor and the table of them refuses nothing about a label two anchors share.
/// </summary>
internal sealed class IndexRenderer : EntryBlockRenderer, IPlanDependent
{
    // One row of the printed index: the term, the anchors it is found at, and what the last
    // resolve gave it. The pages are the labels printed, each with the anchor it links to.
    private sealed class Row(string term, IReadOnlyList<string> anchors, string? language)
    {
        internal string Term { get; } = term;

        internal string? Language { get; } = language;

        internal IReadOnlyList<string> Anchors { get; } = anchors;

        internal (string Label, string Anchor)[] Pages { get; set; } = [];

        internal Paragraph? Paragraph { get; set; }

        // What each resolve left the row: the labels as printed, then the anchors they link to. One
        // entry for each pass, so a message can name the lines whose pass state moved.
        internal List<(string Text, string Links)> Passes { get; } = [];
    }

    private readonly IndexElement _element;
    private Row[] _rows = [];
    private ParagraphRenderer[] _entries = [];
    private TextStyle _style = TextStyle.Default;
    private readonly Dictionary<string, TextStyle> _linked = new(StringComparer.Ordinal);
    private string _lastTerm = "";
    private string _lastText = "";

    internal IndexRenderer(IndexElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        _element = element;
    }

    internal IndexElement Element => _element;

    /// <summary>The number of lines, which is the entries the index held at the last prepare.</summary>
    internal int EntryCount => _rows.Length;

    /// <summary>The style the lines are drawn in.</summary>
    internal TextStyle Style => _style;

    /// <summary>The terms, in the order printed, with the anchors of each.</summary>
    internal IEnumerable<(string Term, IReadOnlyList<string> Anchors)> Terms =>
        _rows.Select(row => (row.Term, row.Anchors));

    /// <summary>
    /// Sorts the entries and builds the lines as they read before any layout, every anchor on the
    /// first page, which is what the first measuring run resolves against.
    /// </summary>
    internal void Prepare(TextStyle style)
    {
        _style = style;
        _linked.Clear();
        var comparer = _element.TermComparer ?? StringComparer.Ordinal;
        _rows = _element.Entries
            .OrderBy(entry => entry.Term, comparer)
            .Select(entry => new Row(entry.Term, entry.Anchors, entry.Language))
            .ToArray();
        _entries = new ParagraphRenderer[_rows.Length];
        Resolve(PaginationPlan.Placeholder);

        // That resolve is not a measuring pass, and a message counts passes from the first.
        foreach (var row in _rows)
            row.Passes.Clear();
    }

    protected override IReadOnlyList<ParagraphRenderer> Entries => _entries;

    protected override double EntryGap => _element.EntrySpacing;

    protected override PageBreakMode BreakBefore => _element.BreakBefore;

    protected override double SpaceAfter => _element.SpaceAfter;

    protected override string Describe(int entry) =>
        $"The index line for the term \"{_rows[Math.Min(entry, _rows.Length - 1)].Term}\"";

    // ── IPlanDependent ───────────────────────────────────────────────────────

    public bool Resolve(PaginationPlan plan)
    {
        var changed = false;
        for (var i = 0; i < _rows.Length; i++)
        {
            var row = _rows[i];
            var pages = PagesOf(row, plan);
            if (row.Paragraph is null || !row.Pages.AsSpan().SequenceEqual(pages))
            {
                row.Pages = pages;
                row.Paragraph = BuildLine(row);
                _entries[i] = new ParagraphRenderer(row.Paragraph) { ElementLanguage = row.Language };
                _lastTerm = row.Term;
                _lastText = string.Join(", ", pages.Select(p => p.Label));
                changed = true;
            }

            row.Passes.Add((
                string.Join(", ", row.Pages.Select(p => p.Label)),
                string.Join(", ", row.Pages.Select(p => p.Anchor))));
        }

        return changed;
    }

    /// <summary>
    /// Appends what a pass draws and links of this index to <paramref name="state"/>: for each
    /// line, how many labels it prints, then each label and the anchor it links to. The count makes
    /// the vector unambiguous, so two lines of one label each and one line of two are told apart.
    /// The anchor is part of it because a resolve counts a link that moves as a change even when
    /// every label stands still.
    /// </summary>
    internal void AppendState(List<string> state)
    {
        foreach (var row in _rows)
        {
            state.Add(row.Pages.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var (label, anchor) in row.Pages)
            {
                state.Add(label);
                state.Add(anchor);
            }
        }
    }

    /// <summary>
    /// Adds to <paramref name="parts"/> one description for each line whose state differs between
    /// two of the passes from <paramref name="from"/> to the last, counting passes from 0: the term
    /// and what that line, and no other, read in every pass. A line whose labels stood still while
    /// the anchors they link to moved says so, because its labels alone would read as unchanged.
    /// </summary>
    internal void DescribeUnstable(int from, List<string> parts)
    {
        foreach (var row in _rows)
        {
            var passes = row.Passes;
            if (from < 0 || from >= passes.Count) continue;
            var textMoved = false;
            var linksMoved = false;
            for (var p = from + 1; p < passes.Count; p++)
            {
                textMoved |=
                    !string.Equals(passes[p].Text, passes[from].Text, StringComparison.Ordinal);
                linksMoved |=
                    !string.Equals(passes[p].Links, passes[from].Links, StringComparison.Ordinal);
            }

            if (textMoved)
                parts.Add(
                    $"the text for '{row.Term}' read " +
                    string.Join(", ", passes.Select(p => $"'{p.Text}'")));
            else if (linksMoved)
                parts.Add(
                    $"the links of the labels for '{row.Term}' read " +
                    string.Join(", ", passes.Select(p => $"'{p.Links}'")));
        }
    }

    public string TargetName => _lastTerm;

    public string ResolvedText => _lastText;

    // The anchors the plan placed, in the order the elements stand in the document, which is the
    // order the pages ascend in, then one label for each distinct label: the first anchor on the
    // first page that prints it. An anchor nothing placed is left out; the save names it afterwards.
    private static (string Label, string Anchor)[] PagesOf(Row row, PaginationPlan plan)
    {
        var placed = new List<(int Order, string Anchor, int Page)>(row.Anchors.Count);
        foreach (var anchor in row.Anchors)
            if (plan.TryGetAnchorOrder(anchor, out var page, out var order))
                placed.Add((order, anchor, page));

        // A stable sort, so the anchors of the placeholder plan, which all share one order, keep the
        // order they were given in.
        var sorted = placed.OrderBy(p => p.Order);
        var pages = new List<(string Label, string Anchor)>();
        foreach (var (_, anchor, page) in sorted)
        {
            var label = LayoutText.ControlSpacesToSpaces(plan.LabelOf(page));
            var seen = false;
            foreach (var held in pages)
                if (string.Equals(held.Label, label, StringComparison.Ordinal))
                {
                    seen = true;
                    break;
                }

            if (!seen) pages.Add((label, anchor));
        }

        return [.. pages];
    }

    private Paragraph BuildLine(Row row)
    {
        var runs = new List<TextRun>(row.Pages.Length * 2 + 1);
        runs.Add(new TextRun(row.Pages.Length == 0 ? row.Term : row.Term + ", ", _style));
        for (var i = 0; i < row.Pages.Length; i++)
        {
            if (i > 0) runs.Add(new TextRun(", ", _style));
            runs.Add(new TextRun(row.Pages[i].Label, LinkedTo(row.Pages[i].Anchor)));
        }

        return new Paragraph(runs);
    }

    private TextStyle LinkedTo(string anchor)
    {
        if (!_linked.TryGetValue(anchor, out var style))
            _linked[anchor] = style = _style.WithLinkAnchor(anchor);
        return style;
    }

    /// <summary>
    /// Throws for the first label of the settled lines that is empty or only white space, which
    /// would print nothing, naming the term. The labels are those a page reference refuses.
    /// </summary>
    internal void RefuseBlankLabels()
    {
        foreach (var row in _rows)
            foreach (var (label, anchor) in row.Pages)
                if (string.IsNullOrWhiteSpace(label))
                    throw new InvalidOperationException(
                        $"The index line for the term \"{row.Term}\" would print an empty page label for the " +
                        $"anchor '{anchor}', because the page label of the anchor's page has no digits and an " +
                        "empty or white-space prefix, and a label that prints nothing is a link with nothing " +
                        "to click. Give the page label range a prefix or a numbering style. The layout has " +
                        "already run, so this document cannot be saved again; create a new Document.");
    }
}
