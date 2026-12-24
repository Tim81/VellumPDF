// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Annotations;
using VellumPdf.Core;
using VellumPdf.Document;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// Where <see cref="PdfDocument.Save(Stream)"/> puts each outline entry, by the levels the entries
/// were given (#736).
/// </summary>
public sealed class OutlineOrderTests
{
    // An entry is named by its position, A first. A shown /Count follows the name, then the
    // children in brackets.
    [Theory]
    [InlineData(new[] { 0, 1, 2, 1, 0 }, "A(3)[B(1)[C] D] E", 5)]
    [InlineData(new[] { 0, 0, 0 }, "A B C", 3)]
    [InlineData(new[] { 0, 2 }, "A B", 2)]
    [InlineData(new[] { 0, 2, 2, 1 }, "A(3)[B C D]", 4)]
    [InlineData(new[] { 0, 3, 2 }, "A B C", 3)]
    [InlineData(new[] { 1, 3, 2 }, "A(2)[B C]", 3)]
    [InlineData(new[] { 2, 1 }, "A B", 2)]
    [InlineData(new[] { 3, 1, 2 }, "A B(1)[C]", 3)]
    [InlineData(new[] { 1, 2, 1 }, "A(1)[B] C", 3)]
    [InlineData(new[] { 0, 1, 0, 2, 1 }, "A(1)[B] C(2)[D E]", 5)]
    [InlineData(new[] { 2, 3, 1, 2 }, "A(1)[B] C(1)[D]", 4)]
    [InlineData(new[] { -1, 0 }, "A B", 2)]
    [InlineData(new[] { -2, -1 }, "A(1)[B]", 2)]
    [InlineData(new[] { 0, -1, 1 }, "A B(1)[C]", 3)]
    [InlineData(new[] { 0, 1, 3, 2, 3 }, "A(4)[B(3)[C D(1)[E]]]", 5)]
    [InlineData(new[] { 0, 2, 1, 1, 1 }, "A(4)[B C D E]", 5)]
    [InlineData(new[] { 0, 500, 1 }, "A(2)[B C]", 3)]
    // The level one up from int.MinValue wraps to int.MaxValue, and this outline reads in order.
    [InlineData(new[] { int.MaxValue, int.MinValue }, "A(1)[B]", 2)]
    [InlineData(new[] { int.MaxValue - 1, int.MaxValue }, "A(1)[B]", 2)]
    public void Save_GivenLevels_WritesThisOutline(int[] levels, string tree, int rootCount)
    {
        using var pdf = new Pdf(SaveOutline(levels));

        var (root, top) = ReadOutline(pdf);

        Assert.Equal(tree, Describe(top));
        Assert.Equal(rootCount, (int)Assert.IsType<PdfInteger>(pdf.Get(root, "Count")).Value);
    }

    // The entry at index 1 is closed. With levels 0, 1, 0, 2 it would have held the last entry, ahead
    // of the third; it has no children now, so no /Count is written for it.
    [Theory]
    [InlineData(new[] { 0, 1, 2 }, "A(1)[B(-1)[C]]", 2)]
    [InlineData(new[] { 0, 1, 0, 2 }, "A(1)[B] C(1)[D]", 4)]
    public void Save_ClosedEntry_CountsWhatTheTreeHolds(int[] levels, string tree, int rootCount)
    {
        using var pdf = new Pdf(SaveOutline(levels, closed: 1));

        var (root, top) = ReadOutline(pdf);

        Assert.Equal(tree, Describe(top));
        Assert.Equal(rootCount, (int)Assert.IsType<PdfInteger>(pdf.Get(root, "Count")).Value);
    }

    // Every sequence of up to four levels from -1 to 3. An outline that reads in order under "one
    // level up", the whole rule before #736, keeps that tree; any other is nested under the nearest
    // earlier shallower entry still open.
    [Fact]
    public void Save_EveryShortSequence_ReadsInOrderAndKeepsTheTreeThatDid()
    {
        for (var length = 1; length <= 4; length++)
        {
            for (var code = 0; code < (int)Math.Pow(5, length); code++)
            {
                var levels = new int[length];
                for (int i = 0, rest = code; i < length; i++, rest /= 5)
                    levels[i] = (rest % 5) - 1;

                var oneUp = new int[length];
                var shallower = new int[length];
                for (var i = 0; i < length; i++)
                {
                    oneUp[i] = levels[i] == 0 ? -1 : Array.LastIndexOf(levels, levels[i] - 1, i);

                    // Backwards to the first lower level; a level 0 entry on the way has closed the rest.
                    shallower[i] = -1;
                    for (var j = i - 1; j >= 0 && levels[i] != 0; j--)
                    {
                        if (levels[j] < levels[i])
                        {
                            shallower[i] = j;
                            break;
                        }

                        if (levels[j] == 0)
                            break;
                    }
                }

                using var pdf = new Pdf(SaveOutline(levels));
                var actual = new int[length];
                var read = new List<int>();
                Walk(ReadOutline(pdf).Top, -1, actual, read);
                var expected = IsInOrder(oneUp) ? oneUp : shallower;
                var name = string.Join(",", levels);

                Assert.True(Enumerable.Range(0, length).SequenceEqual(read), $"{name}: read as {string.Join(",", read)}");
                Assert.True(expected.SequenceEqual(actual), $"{name}: parents {string.Join(",", actual)}");
            }
        }
    }

    private static byte[] SaveOutline(int[] levels, int closed = -1)
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        for (var i = 0; i < levels.Length; i++)
        {
            doc.AddOutlineEntry(new PdfOutlineEntry
            {
                Title = ((char)('A' + i)).ToString(),
                DestPage = page,
                Level = levels[i],
                IsExpanded = i != closed,
            });
        }

        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static string Describe(IEnumerable<OutlineItem> items) =>
        string.Join(" ", items.Select(item =>
            item.Title
            + (item.HasCount ? $"({item.Count})" : "")
            + (item.Children.Count > 0 ? $"[{Describe(item.Children)}]" : "")));

    private static void Walk(IEnumerable<OutlineItem> items, int parent, int[] parents, List<int> order)
    {
        foreach (var item in items)
        {
            var index = item.Title[0] - 'A';
            parents[index] = parent;
            order.Add(index);
            Walk(item.Children, index, parents, order);
        }
    }

    // Whether the tree with these parents lists the entries in the order they were added: each
    // entry's parent is then the entry before it or one of that entry's ancestors, or none.
    private static bool IsInOrder(int[] parents)
    {
        for (var i = 1; i < parents.Length; i++)
        {
            var found = parents[i] == -1;
            for (var a = i - 1; a >= 0 && !found; a = parents[a])
                found = a == parents[i];
            if (!found)
                return false;
        }

        return true;
    }
}
