// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// A renderer that can say where a part of what it placed landed. <see cref="DocumentRenderer"/>
/// calls <see cref="ReportPlacements"/> on the renderer whose result it accepted: the renderer
/// itself for <see cref="LayoutResult.Outcome.Full"/>, the <see cref="LayoutResult.SplitRenderer"/>
/// for <see cref="LayoutResult.Outcome.Partial"/>. The call comes from the placement loop, not from
/// <see cref="IRenderer.Draw"/>, so the measuring run, which never draws, reports the same
/// positions as the drawing run (#288).
/// </summary>
/// <remarks>
/// Implement it explicitly. The built-in renderers are public classes, so an implicit
/// implementation would be a new public method.
/// </remarks>
internal interface IPlacementSource
{
    /// <summary>
    /// Reports only what lies in the placed part: a split heading reports from the piece that holds
    /// its first line and the overflow piece reports nothing.
    /// </summary>
    void ReportPlacements(PlacementSink sink);
}

/// <summary>
/// One reported placement. A struct with named fields so a later target kind (an anchor, an index
/// mark, a structure element's page) adds a field rather than changing every report site.
/// </summary>
/// <param name="Key">What was placed, compared by reference.</param>
/// <param name="PageIndex">0-based, relative to the first page of this layout.</param>
/// <param name="Y">The layout-space y of the top of <paramref name="Box"/>, which for a heading
/// is its first placed line.</param>
/// <param name="Renderer">The renderer whose result was accepted.</param>
/// <param name="Box">The area the placed part occupies.</param>
/// <param name="Anchor">The caller's anchor name when this placement is where that anchor lands
/// (#262), otherwise null. The drawing pass registers a named destination for it.</param>
/// <param name="Owner">For the anchor of a run, the element the renderer drew the run in: the
/// paragraph, heading, note block paragraph, list item or cell. Null for every other placement.</param>
/// <param name="WalkedOrigin">For the anchor of a table or list that a renderer started past its
/// first row or item, the renderer the caller built that this piece was split or resumed from; the
/// plan keeps the report only when it walked that renderer itself (#825). Null for every other
/// placement.</param>
internal readonly record struct Placement(
    object Key, int PageIndex, double Y, IRenderer Renderer, LayoutBox Box, string? Anchor = null, object? Owner = null,
    object? WalkedOrigin = null);

/// <summary>
/// Collects the placements of one pass. The loop says which renderer is reporting and on which page
/// with <see cref="Enter"/>; the renderer supplies only the key and the box.
/// </summary>
internal sealed class PlacementSink
{
    // Created on the first report: a document without a reporting renderer allocates no list.
    private List<Placement>? _placements;
    private IRenderer? _renderer;
    private int _pageIndex;

    internal int Count => _placements?.Count ?? 0;

    internal Placement this[int index] => _placements![index];

    internal IReadOnlyList<Placement> Placements => _placements ?? (IReadOnlyList<Placement>)[];

    internal void Enter(IRenderer renderer, int pageIndex)
    {
        _renderer = renderer;
        _pageIndex = pageIndex;
    }

    /// <summary>Reports that <paramref name="key"/> was placed in <paramref name="box"/>.</summary>
    internal void Report(object key, LayoutBox box)
    {
        _placements ??= [];
        _placements.Add(new Placement(key, _pageIndex, box.Y, _renderer!, box));
    }

    /// <summary>
    /// Reports that the element <paramref name="key"/>, which holds the anchor
    /// <paramref name="anchor"/>, has its first line at the top of <paramref name="box"/>. A
    /// renderer calls it for the piece that holds that line and no other, so a split element
    /// reports once, on the page its first line is on. With <paramref name="walkedOrigin"/> the
    /// report is dropped, when the document holds an anchor to check against, unless the navigation
    /// plan walked that renderer itself. So a piece that a renderer of the caller's draws, which the
    /// plan never saw, gains no destination from a start the document did not place, whether or not
    /// the plan walked another renderer of the same element (#825). A document that holds no anchor
    /// never checks, and the report stays in the placements, where nothing reads it.
    /// </summary>
    internal void ReportAnchor(object key, string anchor, LayoutBox box, object? walkedOrigin = null)
    {
        _placements ??= [];
        _placements.Add(new Placement(key, _pageIndex, box.Y, _renderer!, box, anchor, WalkedOrigin: walkedOrigin));
    }

    /// <summary>
    /// Reports that <paramref name="run"/>, which holds the anchor <paramref name="anchor"/> and
    /// was drawn in <paramref name="owner"/>, has its first word on the line at the top of
    /// <paramref name="box"/>. The document keeps the report only when the navigation plan holds
    /// that run in that element (see <see cref="DropUnheldRuns"/>).
    /// </summary>
    internal void ReportRunAnchor(TextRun run, object owner, string anchor, LayoutBox box)
    {
        _placements ??= [];
        _placements.Add(new Placement(run, _pageIndex, box.Y, _renderer!, box, anchor, owner));
    }

    /// <summary>
    /// Removes, from the reports made since <paramref name="first"/>, every run anchor that
    /// <paramref name="plan"/> does not hold in the element that reported it, and every element
    /// anchor whose name the plan holds on a run, and every anchor of a table or list piece started
    /// past its first row or item whose renderer the plan did not walk (#825). This is the one place
    /// a run anchor is accepted, so no later reader of the placements, a destination or a page reference, can see a copy of
    /// the run that the plan does not hold.
    /// </summary>
    internal void DropUnheldRuns(int first, NavigationPlan plan)
    {
        if (_placements is null) return;
        var kept = first;
        for (var i = first; i < _placements.Count; i++)
        {
            var placement = _placements[i];
            if (placement.Anchor is not null && !plan.Holds(placement)) continue;
            _placements[kept++] = placement;
        }

        _placements.RemoveRange(kept, _placements.Count - kept);
    }
}
