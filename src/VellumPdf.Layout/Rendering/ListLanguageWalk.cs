// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// Reads list item languages before layout runs: those the save writes and, with
/// <c>everyLevel</c>, some it does not. The caller built the item graph, and
/// <see cref="ListItem.AddChild(ListItem)"/> accepts a loop, a chain of 100,000 items and a subtree
/// shared by many parents, so the walk keeps its own stack and expands each item once. Layout
/// refuses a loop, and a chain it draws below 100 levels, later, in <c>ListItemWalk</c>; this walk
/// must neither pre-empt that refusal nor fail on a graph the layout accepts.
/// </summary>
internal sealed class ListLanguageWalk
{
    /// <summary>Items taken off the stack, repeats included. Tests assert on it instead of on time.</summary>
    internal int Visits { get; private set; }

    /// <summary>
    /// The Language of each item in document order. Level 0 is the top of the list. Children are read
    /// for level 0, and for every level when <paramref name="everyLevel"/> is set. The caller passes
    /// <c>Document.DrawNestedListLevels</c>, so a list the layout later draws as two levels is read
    /// to every level too, because the layout decides that later. An item that is already expanded contributes its own Language again but not its
    /// children, so a loop ends at the repeat and a shared subtree is read once.
    /// </summary>
    internal IEnumerable<string?> Languages(IReadOnlyList<ListItem>? items, bool everyLevel)
    {
        var stack = new Stack<(ListItem Item, int Level)>();
        PushAll(stack, items, 0);
        var expanded = new HashSet<ListItem>(ReferenceEqualityComparer.Instance);
        while (stack.Count > 0)
        {
            var (item, level) = stack.Pop();
            Visits++;
            yield return item.Language;
            if ((level == 0 || everyLevel) && expanded.Add(item))
                PushAll(stack, item.Children, level + 1);
        }
    }

    // Pushed last to first so the first child is popped first.
    private static void PushAll(Stack<(ListItem Item, int Level)> stack, IReadOnlyList<ListItem>? items, int level)
    {
        if (items is null) return;
        for (var i = items.Count - 1; i >= 0; i--)
        {
            if (items[i] is { } item) stack.Push((item, level));
        }
    }
}
