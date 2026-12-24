// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// What a table of contents and an index share: a column of entries, each one a paragraph the
/// layout places whole, and a split between two entries. The entries are the paragraphs the
/// document would lay out if the caller had added them one by one, so wrapping, tab stops with a
/// leader, links, page references and tagging are the paragraph's own.
/// </summary>
/// <remarks>
/// A piece is the part of the block on one page. The split piece is drawn where it stands, and the
/// overflow starts at the entry where the split ended. An entry the room left cannot hold whole
/// ends the piece, so one entry never spans two pages; one that an empty page cannot hold answers
/// <see cref="LayoutResult.Outcome.Nothing"/>, and the document refuses it as too tall. The block
/// draws no box of its own, and its paragraphs have no margin that the room would have to count.
/// </remarks>
internal abstract class EntryBlockRenderer : IRenderer, IPageBreakSource, ISpaceAfterSource
{
    // A paragraph placed in a piece, with where its renderer put it. The renderer is shared by every
    // layout of the block, and a later layout writes over what it holds, so the piece restores its
    // own placement before it draws.
    internal readonly record struct Placed(
        ParagraphRenderer Renderer, LayoutBox Box, (int EndLine, LayoutBox Occupied) Placement);

    private List<Placed> _placed = [];

    /// <summary>The entries, as paragraph renderers. Read at each layout, so an index can replace
    /// them between two measuring runs.</summary>
    protected abstract IReadOnlyList<ParagraphRenderer> Entries { get; }

    /// <summary>The gap between two entries, which one that does not fit below an entry
    /// drops.</summary>
    protected abstract double EntryGap { get; }

    /// <summary>The page break the block asks for before it.</summary>
    protected abstract PageBreakMode BreakBefore { get; }

    /// <summary>The gap after the block.</summary>
    protected abstract double SpaceAfter { get; }

    /// <summary>Whether an entry is kept on the page of the one after it. False for the last
    /// entry.</summary>
    protected virtual bool KeptWithNext(int entry) => false;

    /// <summary>What an entry is called in the reason an entry that no page holds is refused with.</summary>
    protected abstract string Describe(int entry);

    PageBreakMode IPageBreakSource.BreakBefore => BreakBefore;

    double ISpaceAfterSource.SpaceAfter => SpaceAfter;

    internal double GapAfterBlock => SpaceAfter;

    public LayoutResult Layout(LayoutContext context)
    {
        var result = Fill(0, context, out var placed);
        if (result.Status == LayoutResult.Outcome.Full) _placed = placed;
        return result;
    }

    public void Draw(DrawContext ctx) => DrawPlaced(_placed, ctx);

    internal static void DrawPlaced(List<Placed> placed, DrawContext ctx)
    {
        foreach (var piece in placed)
        {
            piece.Renderer.RestorePlacement(piece.Placement);
            piece.Renderer.Draw(ctx);
        }
    }

    // Lays the entries out from `start` until one does not fit whole. `placed` is what this piece
    // holds; the caller keeps it when it answers Full, so the document draws what that instance
    // holds.
    internal LayoutResult Fill(int start, LayoutContext context, out List<Placed> placed)
    {
        var entries = Entries;
        var area = context.Area;
        placed = [];
        var i = Place(start, entries.Count, context, area, placed);
        if (i < entries.Count)
        {
            var kept = PageEnd(start, i, context);
            if (kept < i) placed.RemoveRange(kept - start, i - kept);
            i = kept;
        }

        if (placed.Count == 0)
            return LayoutResult.Nothing(
                $"{Describe(start)} does not fit on an empty page, and an entry is never split between pages.");

        var occupied = new LayoutBox(area.X, area.Y, area.Width, placed[^1].Box.Bottom - area.Y);
        if (i >= entries.Count) return LayoutResult.Full(occupied);

        return LayoutResult.Partial(occupied, new EntryBlockPiece(placed, this), new EntryBlockPiece(this, i));
    }

    // Where a piece ends whose room ran out before entry `end`: there, or before the group the page
    // end would divide, a group being entries each kept with the next. A group no empty page holds
    // is placed where it falls, as a keep-with-next run is (DocumentRenderer.ResolveKeepRun). So is
    // a group that starts the piece. For a later piece that is a page top. For the block's first
    // piece it is the group of the table's first line (where the levels start 0, 0, 1 that line
    // alone, and the two after it are kept): it is not kept, so that moving it never leaves the
    // element above the block alone. A piece is therefore never emptied here. Nothing is reported.
    private int PageEnd(int start, int end, LayoutContext context)
    {
        if (end == start || !KeptWithNext(end - 1)) return end;

        var first = end - 1;
        while (first > start && KeptWithNext(first - 1)) first--;
        if (first == start) return end;

        var last = end;
        while (KeptWithNext(last)) last++;

        var fresh = context.FreshPageArea ?? context.Area;
        return Place(first, last + 1, context, fresh, []) > last ? first : end;
    }

    // Lays entries `start` up to `stop` out in `area`, adds each that fits whole to `placed`, and
    // returns the first that did not, or `stop`.
    private int Place(int start, int stop, LayoutContext context, LayoutBox area, List<Placed> placed)
    {
        var entries = Entries;
        var used = 0.0;
        var i = start;
        for (; i < stop; i++)
        {
            // The gap after the entry before, spent when it fits below it. One that does not fit
            // ends the piece and is dropped, as the document drops one at a page end.
            if (placed.Count > 0 && EntryGap > 0)
            {
                if (EntryGap <= area.Height - used) used += EntryGap;
                else break;
            }

            var childArea = new LayoutBox(area.X, area.Y + used, area.Width, area.Height - used);
            var answer = entries[i].Layout(
                new LayoutContext(childArea)
                {
                    BreakLongWordsAtPlaces = context.BreakLongWordsAtPlaces,
                    FitExactHeights = context.FitExactHeights,
                    KeepSpacesInTheirRun = context.KeepSpacesInTheirRun,
                });

            // An entry that comes back split does not fit whole, as one that comes back with
            // nothing does not.
            if (answer.Status != LayoutResult.Outcome.Full) break;

            var box = answer.OccupiedArea!.Value;
            placed.Add(new Placed(entries[i], box, entries[i].Placement));
            used = box.Bottom - area.Y;
        }

        return i;
    }
}

/// <summary>
/// A piece of an <see cref="EntryBlockRenderer"/>: the part that was placed on one page, which only
/// draws, or the rest of the block from an entry on, which lays out again from there.
/// </summary>
internal sealed class EntryBlockPiece : IRenderer, ISpaceAfterSource
{
    private readonly EntryBlockRenderer _root;
    private readonly int _start;
    private List<EntryBlockRenderer.Placed> _placed;
    private readonly bool _isOverflow;

    internal EntryBlockPiece(List<EntryBlockRenderer.Placed> placed, EntryBlockRenderer root)
    {
        _placed = placed;
        _root = root;
    }

    internal EntryBlockPiece(EntryBlockRenderer root, int start)
    {
        _root = root;
        _start = start;
        _placed = [];
        _isOverflow = true;
    }

    // The gap after the block is read from the renderer that ends it, as a note block's is.
    double ISpaceAfterSource.SpaceAfter => _root.GapAfterBlock;

    public LayoutResult Layout(LayoutContext context)
    {
        if (!_isOverflow)
            throw new InvalidOperationException("A piece that was already placed is not laid out again.");

        // The overflow answers Full for itself, so the document draws the entries it placed.
        var result = _root.Fill(_start, context, out var placed);
        if (result.Status == LayoutResult.Outcome.Full) _placed = placed;
        return result;
    }

    public void Draw(DrawContext ctx) => EntryBlockRenderer.DrawPlaced(_placed, ctx);
}
