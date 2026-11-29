// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// The walk over the items of a list below its first level that <see
/// cref="Document.DrawNestedListLevels"/>
/// asks for. The layout, the size the document reads, the check of what a list can draw and the
/// report of a list laid out as it was before the fixes <see cref="ListElement"/> names all read
/// the items from it, so they agree about every level.
/// </summary>
/// <remarks>
/// A walk of one top-level item yields the items of level 2 and below in reading order: an item,
/// then everything under it, then its next sibling. It uses an explicit stack, so no depth is a
/// call-stack hazard. It stops at the first thing a list cannot draw, an item that is its own
/// ancestor, a chain below <see cref="ListItem.MaxNestingDepth"/> levels or more than
/// <see cref="MaxItemsBelowSecondLevel"/> items, and records it in <see cref="Refusal"/>; the
/// layout
/// refuses the save with it, and the other readers go on with what they have. The graph the caller
/// built can share a subtree between parents, so an item is yielded once for each path to it.
/// </remarks>
internal sealed class ListItemWalk
{
    /// <summary>
    /// The most items below the second level one list draws. Each is two paragraphs, so a list that
    /// shares subtrees, which the depth bound does not limit, could otherwise ask for memory in
    /// proportion to the number of paths through them.
    /// </summary>
    internal const int MaxItemsBelowSecondLevel = 100_000;

    private readonly Stack<Frame> _frames = new();

    // The items from the top of the list to the one whose children the walk is in, each with the
    // number of times it is on the path: an item that is its own child is on it twice. An item met
    // again on the path is its own ancestor.
    private readonly Dictionary<ListItem, int> _path = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// One yielded item: its level (2 for a child of a top-level item), its place among its
    /// siblings counted from 1, and the style it inherits.
    /// </summary>
    internal readonly record struct Node(ListItem Item, int Level, int Seq, TextStyle Style);

    /// <summary>The items at level 3 and below the caller accepted.</summary>
    internal int Drawn { get; private set; }

    /// <summary>The first thing the walk had to leave out, or null.</summary>
    internal string? Refusal { get; private set; }

    /// <summary>
    /// Starts the walk under <paramref name="top"/>, a top-level item laid out in
    /// <paramref name="topStyle"/>, whose children are at <paramref name="firstLevel"/>. What an
    /// earlier walk left unfinished is dropped.
    /// </summary>
    internal void Begin(ListItem top, TextStyle topStyle, int firstLevel = 2)
    {
        _frames.Clear();
        _path.Clear();
        if (top.Children is not null) Enter(top, topStyle, firstLevel);
    }

    /// <summary>Yields the next item, or false at the end.</summary>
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

            if (level >= 3 && _path.ContainsKey(child))
            {
                Refuse(child, level, "is its own ancestor, so the list has no last level");
                continue;
            }

            if (level > ListItem.MaxNestingDepth)
            {
                Refuse(child, level, "is below the " + ListItem.MaxNestingDepth + " levels a list draws");
                continue;
            }

            if (level >= 3 && Drawn >= MaxItemsBelowSecondLevel)
            {
                Refuse(
                    child, level,
                    "is past the " + MaxItemsBelowSecondLevel + " items a list draws below its second level");
                continue;
            }

            node = new Node(child, level, seq, style);
            return true;
        }

        node = default;
        return false;
    }

    /// <summary>Takes <paramref name="node"/> as laid out: counts it, and enters its
    /// children.</summary>
    internal void Accept(in Node node)
    {
        if (node.Level >= 3) Drawn++;
        if (node.Item.Children is not null) Enter(node.Item, node.Style, node.Level + 1);
    }

    /// <summary>Throws <see cref="InvalidOperationException"/> if the walk was refused.</summary>
    internal void ThrowIfRefused()
    {
        if (Refusal is not null) throw new InvalidOperationException(Refusal);
    }

    // The first thing a list cannot draw is kept, the item is left out with what is under it, and
    // the walk goes on, so what a caller decides from the rest of the list does not depend on where
    // the first refusal sits.
    private void Refuse(ListItem item, int level, string why) => Refusal ??= Describe(item, level, why);

    private static string Describe(ListItem item, int level, string why)
    {
        var text = item.Text.Length <= 40 ? item.Text : item.Text[..40] + "...";
        return "The list item \"" + text + "\" at level " + level + " " + why
            + ", so a list cannot be drawn with Document.DrawNestedListLevels on. Do not make an item its "
            + "own descendant, nest more than " + ListItem.MaxNestingDepth + " levels, or put more than "
            + MaxItemsBelowSecondLevel + " items below the second level of one list.";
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
