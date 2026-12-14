// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The pre-layout walk over list item languages (#749). It counts the items it takes off its stack
/// instead of timing itself (#400), so a walk that revisits a subtree fails on a number, not on a
/// slow runner.
/// </summary>
public sealed class ListLanguageWalkTests
{
    private static ListItem Item(string language) => new("x") { Language = language };

    [Fact]
    public void Languages_comeInDocumentOrder_toTwoLevels_orToEveryLevel()
    {
        var a = Item("a");
        var a1 = Item("a1");
        var a11 = Item("a11");
        var b = Item("b");
        a.AddChild(a1);
        a1.AddChild(a11);

        Assert.Equal(["a", "a1", "b"], new ListLanguageWalk().Languages([a, b], everyLevel: false));
        Assert.Equal(["a", "a1", "a11", "b"], new ListLanguageWalk().Languages([a, b], everyLevel: true));
    }

    [Fact]
    public void ItemThatIsItsOwnChild_endsAtTheRepeat()
    {
        var item = Item("a");
        item.AddChild(item);

        var walk = new ListLanguageWalk();
        var languages = walk.Languages([item], everyLevel: true).ToList();

        Assert.Equal(["a", "a"], languages);
        Assert.Equal(2, walk.Visits);
    }

    [Fact]
    public void ChainOf100000Items_isReadWithoutRecursion_oneVisitEach()
    {
        var top = Item("t");
        var last = top;
        for (var i = 1; i < ClaimReportBaseCases.ChainLength; i++)
        {
            var next = Item("n");
            last.AddChild(next);
            last = next;
        }

        var walk = new ListLanguageWalk();
        Assert.Equal(ClaimReportBaseCases.ChainLength, walk.Languages([top], everyLevel: true).Count());
        Assert.Equal(ClaimReportBaseCases.ChainLength, walk.Visits);
    }

    [Fact]
    public void FortyLevelsOfSharedChildren_areVisitedOncePerParentLink_notOncePerPath()
    {
        var level = new[] { Item("a"), Item("b") };
        var top = level;
        for (var l = 1; l < ClaimReportBaseCases.SharedLevels; l++)
        {
            var next = new[] { Item("a"), Item("b") };
            foreach (var parent in level)
            {
                foreach (var child in next)
                    parent.AddChild(child);
            }

            level = next;
        }

        var walk = new ListLanguageWalk();
        _ = walk.Languages(top, everyLevel: true).Count();

        // Two items expand once each and push both children: 2 + 2 * 2 * (levels - 1) items come
        // off the stack. The paths number 2^40.
        Assert.Equal(2 + 2 * 2 * (ClaimReportBaseCases.SharedLevels - 1), walk.Visits);
    }

    [Fact]
    public void ItemSeenFirstAsAChild_isStillExpandedWhenItIsAlsoATopItem_inTwoLevelMode()
    {
        var shared = Item("s");
        shared.AddChild(Item("under-shared"));
        var parent = Item("p");
        parent.AddChild(shared);

        Assert.Equal(["p", "s", "s", "under-shared"], new ListLanguageWalk().Languages([parent, shared], everyLevel: false));
    }
}
