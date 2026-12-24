// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Annotations;
using VellumPdf.Core;
using VellumPdf.Document;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The <c>/Count</c> values and sibling order of saved outlines. The tree is read from the file, and
/// every value is compared with the definition written out here: an item's direct children plus, for
/// each open child, that child's own count (ISO 32000-2, 12.3.3).
/// </summary>
public sealed class OutlineCountTests
{
    // Every sequence of up to four levels from 0 to 2, with every choice of closed entries.
    [Fact]
    public void Save_EveryShortOutline_WritesTheCountsOfTheDefinition()
    {
        for (var length = 1; length <= 4; length++)
        {
            for (var code = 0; code < (int)Math.Pow(3, length); code++)
            {
                var levels = new int[length];
                for (int i = 0, rest = code; i < length; i++, rest /= 3)
                    levels[i] = rest % 3;

                for (var closed = 0; closed < 1 << length; closed++)
                    Check(levels, [.. Enumerable.Range(0, length).Select(i => (closed & (1 << i)) == 0)]);
            }
        }
    }

    // Longer outlines, with many siblings and several levels, from a fixed seed.
    [Fact]
    public void Save_LongerOutlines_WriteTheCountsOfTheDefinition()
    {
        var random = new Random(20261224);
        for (var run = 0; run < 100; run++)
        {
            var length = random.Next(5, 41);
            var levels = new int[length];
            var open = new bool[length];
            for (var i = 0; i < length; i++)
            {
                levels[i] = i == 0 ? 0 : random.Next(0, Math.Min(levels[i - 1] + 2, 5));
                open[i] = random.Next(3) != 0;
            }

            Check(levels, open);
        }
    }

    // The levels at the limits of the property's type, and a negative one.
    [Theory]
    [InlineData(new[] { -1, 0 })]
    [InlineData(new[] { int.MaxValue, int.MinValue })]
    [InlineData(new[] { int.MinValue, int.MinValue + 1 })]
    public void Save_LevelsAtTheLimits_WritesTheCountsOfTheDefinition(int[] levels) => Check(levels, [true, true]);

    private static void Check(int[] levels, bool[] open)
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        for (var i = 0; i < levels.Length; i++)
        {
            doc.AddOutlineEntry(new PdfOutlineEntry
            {
                Title = i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture),
                DestPage = page,
                Level = levels[i],
                IsExpanded = open[i],
            });
        }

        using var ms = new MemoryStream();
        doc.Save(ms);
        using var pdf = new Pdf(ms.ToArray());

        // ReadOutline checks Parent, Prev, Next, First and Last on the way.
        var (root, top) = ReadOutline(pdf);
        var name = $"levels {string.Join(",", levels)}, open {string.Join(",", open)}";

        Assert.True(Flatten(top).Count() == levels.Length, $"{name}: not every entry is in the outline");
        AssertInOrderAdded(top, name);
        foreach (var item in Flatten(top))
        {
            var entry = int.Parse(item.Title, System.Globalization.CultureInfo.InvariantCulture);
            var expected = open[entry] ? Visible(item.Children, open) : -Visible(item.Children, open);

            Assert.True(item.HasCount == item.Children.Count > 0, $"{name}: /Count presence on entry {entry}");
            Assert.True(!item.HasCount || item.Count == expected, $"{name}: entry {entry} has {item.Count}, not {expected}");
        }

        var rootCount = (int)Assert.IsType<PdfInteger>(pdf.Get(root, "Count")).Value;
        Assert.True(rootCount == Visible(top, open), $"{name}: the root has {rootCount}, not {Visible(top, open)}");
    }

    private static void AssertInOrderAdded(List<OutlineItem> siblings, string name)
    {
        for (var i = 1; i < siblings.Count; i++)
            Assert.True(string.CompareOrdinal(siblings[i - 1].Title, siblings[i].Title) < 0, $"{name}: siblings out of order");
        foreach (var item in siblings)
            AssertInOrderAdded(item.Children, name);
    }

    private static int Visible(List<OutlineItem> children, bool[] open)
    {
        var total = children.Count;
        foreach (var child in children)
        {
            if (open[int.Parse(child.Title, System.Globalization.CultureInfo.InvariantCulture)])
                total += Visible(child.Children, open);
        }

        return total;
    }
}
