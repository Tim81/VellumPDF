// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// The one walk over the items of a list below its first level. The layout, the size bound, the
/// report of a list laid out as its twin and the check of anchors before the layout all read what
/// the list draws from it, so none can disagree with another about a loop, a depth or a fault.
/// </summary>
/// <remarks>
/// A walk of one top-level item yields the items of level 2 and below in reading order: an item,
/// then everything under it, then its next sibling. It uses an explicit stack, so no depth is a
/// call-stack hazard. <b>Levels 1 and 2 are never cut</b>: they were drawn before deeper levels
/// were, loops included, so every item of level 2 is yielded. At level 3 and below the walk skips,
/// with the items under it, an item met again on its own path (a loop), an item below
/// <see cref="ListItem.MaxNestingDepth"/>, one past <see cref="MaxItemsBelowSecondLevel"/> in the
/// list, and one that the walk's checks refuse. The caller accepts a yielded item with
/// <see cref="Accept"/>, which makes the walk enter its children, or refuses it with
/// <see cref="Fault"/>, for a fault only the caller can find while it builds the item. A skipped
/// item is counted once in <see cref="Skipped"/> with its reason in <see cref="Reasons"/>.
/// <para>The caller's graph can share a subtree between parents, so an item is yielded once for
/// each path to it, up to the limit above.</para>
/// </remarks>
internal sealed class ListItemWalk(double indent, double areaWidth, ListLayoutRun? run)
{
    internal const int SkipDepth = 1;
    internal const int SkipLoop = 2;
    internal const int SkipCap = 4;
    internal const int SkipOther = 8;

    /// <summary>The reasons the layout adds after the walk: the list would take more page
    /// continuations than one element may use with its deep items, or the item fits no page.
    /// </summary>
    internal const int SkipLimit = 16;
    internal const int SkipNoPage = 32;

    /// <summary>
    /// The most items below the second level one list draws. Each is two paragraphs, so a list that
    /// shares subtrees, which the depth bound does not limit, could otherwise ask for memory in
    /// proportion to the number of paths through them.
    /// </summary>
    internal const int MaxItemsBelowSecondLevel = 100_000;

    // The most items below the second level one walk looks at, taken or skipped.
    private const int MaxVisits = 1_000_000;

    private int _visited;

    private readonly Stack<Frame> _frames = new();

    // The items from the top of the list to the one whose children the walk is in, each with the
    // number of times it is on the path: an item that is its own child is on it twice, because the
    // first two levels draw as they always did, loops included. An item below the second level
    // that is met again on the path is its own ancestor.
    private readonly Dictionary<ListItem, int> _path = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// One yielded item: its level (2 for a child of a top-level item), its place among its
    /// siblings counted from 1, and the style it inherits.
    /// </summary>
    internal readonly record struct Node(ListItem Item, int Level, int Seq, TextStyle Style);

    /// <summary>The items at level 3 and below the walk skipped.</summary>
    internal int Skipped { get; private set; }

    /// <summary>The items at level 3 and below the caller accepted.</summary>
    internal int Drawn { get; private set; }

    /// <summary>Whether the walk stopped taking items at a limit.</summary>
    internal bool HitCap { get; private set; }

    /// <summary>Why items were skipped, as the <c>Skip</c> bits that applied.</summary>
    internal int Reasons { get; private set; }

    /// <summary>
    /// Starts the walk under <paramref name="top"/>, a top-level item laid out in
    /// <paramref name="topStyle"/>. What an earlier walk left unfinished is dropped.
    /// </summary>
    internal void Begin(ListItem top, TextStyle topStyle)
    {
        _frames.Clear();
        _path.Clear();
        if (top.Children is not null) Enter(top, topStyle, 2);
    }

    /// <summary>Yields the next item the walk does not skip, or false at the end.</summary>
    internal bool Next(out Node node)
    {
        while (_frames.Count > 0)
        {
            var frame = _frames.Peek();
            if (frame.Next >= frame.Children.Count)
            {
                _frames.Pop();
                Leave(frame.Parent);
                continue;
            }

            var child = frame.Children[frame.Next];
            var seq = ++frame.Next;
            var level = frame.Level;
            var style = child.Style ?? frame.ParentStyle;

            // A null text is counted by the walk of the report of nulls, as it was before the
            // levels were drawn, so the walk leaves it out without a report of its own, whatever
            // its level and whatever else would cut it.
            if (level >= 3 && child.HasNullText) continue;
            if (level >= 3 && ++_visited > MaxVisits)
            {
                Skip(SkipCap);
                HitCap = true;
                continue;
            }

            // A loop and a chain past the bound are cut where they are met, with what is under
            // them. An item below the bound can only be reached through one at the bound.
            if (level >= 3 && _path.ContainsKey(child))
            {
                Skip(SkipLoop);
                continue;
            }

            if (level > ListItem.MaxNestingDepth)
            {
                Skip(SkipDepth);
                continue;
            }

            if (level >= 3)
            {
                // The cap is on the items the caller took, which the layout draws: an item the
                // layout skips costs nothing, and the walk does not enter what is under it. A
                // second limit on the items visited bounds the work of a graph that shares one
                // long list of children between many parents.
                if (Drawn >= MaxItemsBelowSecondLevel)
                {
                    Skip(SkipCap);
                    HitCap = true;
                    continue;
                }

                if (!CanLayOut(child, style, level))
                {
                    Skip(SkipOther);
                    continue;
                }
            }

            node = new Node(child, level, seq, style);
            return true;
        }

        node = default;
        return false;
    }

    /// <summary>
    /// Takes <paramref name="node"/> as laid out: counts it when it is at level 3 or below, and
    /// enters its children.
    /// </summary>
    internal void Accept(in Node node)
    {
        if (node.Level >= 3) Drawn++;
        if (node.Item.Children is not null) Enter(node.Item, node.Style, node.Level + 1);
    }

    /// <summary>
    /// Skips the item last yielded, with the items under it, for a fault the caller found while it
    /// built the item.
    /// </summary>
    internal void Fault() => Skip(SkipOther);

    private void Skip(int reason)
    {
        Skipped++;
        Reasons |= reason;
    }

    private void Enter(ListItem parent, TextStyle style, int level)
    {
        _path[parent] = _path.GetValueOrDefault(parent) + 1;
        _frames.Push(new Frame(parent, parent.Children!, style, level));
    }

    private void Leave(ListItem parent)
    {
        if (_path[parent] == 1) _path.Remove(parent);
        else _path[parent]--;
    }

    // Whether an item below the second level can be laid out: it has text, its marker and its text
    // start at positions that are numbers and inside the list's area, the style of its marker and
    // of every run that draws text passes the checks of the walk, and every font is one the
    // document can draw. An item that fails is skipped and reported, because the first two levels
    // are the ones that ever reached the layout, so a fault below them saved. A marker that starts
    // at or past the area's right edge has no width, which no page can give it, and a list that
    // holds such an entry is laid out as its twin, so the levels that did fit would be lost with
    // it. A position that is not finite is what a large indent makes of a deep level: the product
    // overflows, and the canvas refuses the token. It measures nothing, so it records no glyph. The
    // unpaired surrogate an embedded font refuses is not read here: the build refuses it where it
    // measures, and a list laid out as its twin builds nothing, so it counts the item as drawn.
    private bool CanLayOut(ListItem item, TextStyle markerStyle, int level)
    {
        var inset = ListRenderer.MarkerInset(level, indent);
        if (!double.IsFinite(inset) || !double.IsFinite(ListRenderer.UnwidenedGutter(level, indent))) return false;
        if (areaWidth - inset <= 0) return false;
        if (double.IsFinite(areaWidth) && !double.IsFinite(areaWidth - ListRenderer.UnwidenedGutter(level, indent)))
            return false;

        if (!LayoutValidation.IsStyleAccepted(markerStyle) || !CanDraw(markerStyle)) return false;
        if (item.OwnRuns is not { } runs) return true;
        if (!LayoutValidation.AreRunStylesAccepted(runs)) return false;

        for (var i = 0; i < runs.Count; i++)
        {
            if (!runs[i].HoldsText) continue;
            if (runs[i].Style is not { } style || !CanDraw(style)) return false;
        }

        return true;
    }

    // ListLayoutRun.CanDraw asks the document, so with no document an embedded font reads as one it
    // cannot draw. A layout made outside a save has nothing to refuse the font, so there it is
    // drawable.
    private bool CanDraw(TextStyle style) =>
        run is null && style.FontRef.IsEmbedded || ListLayoutRun.CanDraw(run, style);

    private sealed class Frame(ListItem parent, IReadOnlyList<ListItem> children, TextStyle parentStyle, int level)
    {
        // The item whose children these are, which stays on the path of ancestors while the walk
        // is in them.
        internal ListItem Parent { get; } = parent;

        internal IReadOnlyList<ListItem> Children { get; } = children;

        // The style the children inherit: their parent's own, or the one that parent inherited.
        internal TextStyle ParentStyle { get; } = parentStyle;

        internal int Level { get; } = level;

        internal int Next { get; set; }
    }
}
