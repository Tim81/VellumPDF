// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// Renderer for <see cref="TableOfContents"/>. It is internal, as <see cref="HeadingRenderer"/> is,
/// so a table is only ever a top-level element added with
/// <see cref="Document.Add(TableOfContents)"/> and the checks the document runs before any layout
/// see every instance. Its lines are built from the document's headings by
/// <see cref="GeneratedContents.Prepare"/> before the first layout, and laid out by
/// <see cref="EntryBlockRenderer"/> as paragraphs.
/// </summary>
internal sealed class TableOfContentsRenderer : EntryBlockRenderer
{
    private readonly TableOfContents _element;
    private ParagraphRenderer[] _entries = [];
    private Paragraph[] _paragraphs = [];
    private string[] _titles = [];
    private string[] _anchors = [];
    private bool[] _named = [];
    private int[] _levels = [];

    internal TableOfContentsRenderer(TableOfContents element)
    {
        ArgumentNullException.ThrowIfNull(element);
        _element = element;
    }

    internal TableOfContents Element => _element;

    /// <summary>The line paragraphs the last <see cref="GeneratedContents.Prepare"/> built.</summary>
    internal IReadOnlyList<Paragraph> Paragraphs => _paragraphs;

    internal void SetEntries(
        Paragraph[] paragraphs, string[] titles, string[] anchors, bool[] named, int[] levels)
    {
        _levels = levels;
        _paragraphs = paragraphs;
        _titles = titles;
        _anchors = anchors;
        _named = named;
        _entries = new ParagraphRenderer[paragraphs.Length];
        for (var i = 0; i < _entries.Length; i++)
            _entries[i] = new ParagraphRenderer(paragraphs[i]);
    }

    /// <summary>
    /// The words for the heading a line links to, for a message, or null when no line of this table
    /// links to <paramref name="anchor"/> or when the heading has an anchor of its own. A message
    /// names a heading by its title only when the destination is one the library made up for it,
    /// which the caller never wrote; an anchor the caller wrote is the name the caller knows.
    /// </summary>
    internal string? HeadingNamed(string anchor)
    {
        var at = Array.IndexOf(_anchors, anchor);
        return at < 0 || !_named[at] ? null : $"the heading \"{Shorten(_titles[at])}\"";
    }

    protected override IReadOnlyList<ParagraphRenderer> Entries => _entries;

    protected override double EntryGap => _element.EntrySpacing;

    // A line stays with a deeper line after it (#1041). Levels only rise within such a group, so it
    // holds at most as many lines as the table has levels.
    protected override bool KeptWithNext(int entry) =>
        entry + 1 < _levels.Length && _levels[entry + 1] > _levels[entry];

    protected override PageBreakMode BreakBefore => _element.BreakBefore;

    protected override double SpaceAfter => _element.SpaceAfter;

    protected override string Describe(int entry) =>
        $"The table of contents line for the heading \"{Shorten(_titles[Math.Min(entry, _titles.Length - 1)])}\"";

    private static string Shorten(string title) => title.Length <= 60 ? title : string.Concat(title.AsSpan(0, 57), "...");
}
