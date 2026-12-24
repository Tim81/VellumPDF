// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Elements;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Layout.Tests;

// The uppercase list styles (#302): the markers they format and the ones a save draws.
public sealed class ListUpperStyleTests
{
    [Fact]
    public void TheTwoNewStylesFollowTheFourThatShipped() =>
        Assert.Equal(
            [
                (0, ListStyle.Unordered), (1, ListStyle.OrderedDecimal), (2, ListStyle.OrderedAlpha),
                (3, ListStyle.OrderedRoman), (4, ListStyle.OrderedUpperAlpha), (5, ListStyle.OrderedUpperRoman),
            ],
            Enum.GetValues<ListStyle>().Take(6).Select(s => ((int)s, s)));

    [Theory]
    [InlineData(1, "A.")]
    [InlineData(26, "Z.")]
    [InlineData(27, "AA.")]
    [InlineData(52, "AZ.")]
    [InlineData(53, "BA.")]
    [InlineData(702, "ZZ.")]
    [InlineData(703, "AAA.")]
    [InlineData(0, ".")]
    [InlineData(-1, ".")]
    public void UpperAlphaMarkers(int index, string marker) =>
        Assert.Equal(marker, new ListElement(ListStyle.OrderedUpperAlpha).FormatMarker(index));

    [Theory]
    [InlineData(1, "I.")]
    [InlineData(4, "IV.")]
    [InlineData(9, "IX.")]
    [InlineData(40, "XL.")]
    [InlineData(90, "XC.")]
    [InlineData(400, "CD.")]
    [InlineData(900, "CM.")]
    [InlineData(1994, "MCMXCIV.")]
    [InlineData(3999, "MMMCMXCIX.")]
    [InlineData(4000, "MMMM.")]
    public void UpperRomanMarkers(int index, string marker) =>
        Assert.Equal(marker, new ListElement(ListStyle.OrderedUpperRoman).FormatMarker(index));

    [Theory]
    [InlineData("en-US", 0)]
    [InlineData("en-US", -1)]
    [InlineData("sv-SE", -1)]
    public void UpperRomanBelowOneFollowsTheLowercaseStyle(string culture, int index)
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(culture);
            var lower = new ListElement(ListStyle.OrderedRoman).FormatMarker(index);
            Assert.Equal(lower, new ListElement(ListStyle.OrderedUpperRoman).FormatMarker(index));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }

    // Turkish and Azerbaijani give i a dotted capital; a list marker does not follow them.
    [Theory]
    [InlineData(ListStyle.OrderedUpperRoman, 1, "I.")]
    [InlineData(ListStyle.OrderedUpperRoman, 9, "IX.")]
    [InlineData(ListStyle.OrderedUpperAlpha, 9, "I.")]
    public void TheCapitalIIsTheSameUnderTurkishCasing(ListStyle style, int index, string marker)
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
            Assert.Equal("\u0130", "i".ToUpper(System.Globalization.CultureInfo.CurrentCulture));
            Assert.Equal(marker, new ListElement(style).FormatMarker(index));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }

    // Three levels, each numbered from 1 under its parent.
    [Theory]
    [InlineData(ListStyle.OrderedUpperAlpha, "A.|one|A.|child|A.|grandchild|B.|second child|B.|two")]
    [InlineData(ListStyle.OrderedUpperRoman, "I.|one|I.|child|I.|grandchild|II.|second child|II.|two")]
    public void EveryNestedLevelDrawsTheStyleOfItsList(ListStyle style, string shown)
    {
        using var doc = new LayoutDocument { DrawNestedListLevels = true };
        var one = new ListItem("one");
        var child = new ListItem("child");
        child.AddChild("grandchild");
        one.AddChild(child);
        one.AddChild("second child");
        doc.Add(new ListElement(style, [one, new ListItem("two")]));

        Assert.Equal(shown.Split('|'), Shown(doc, out _));
    }

    [Theory]
    [InlineData(ListStyle.OrderedUpperAlpha, "Z.", "AA.", "BD.")]
    [InlineData(ListStyle.OrderedUpperRoman, "XXVI.", "XXVII.", "LVI.")]
    public void TheMarkersRunOnOverAPageEnd(ListStyle style, string at26, string at27, string at56)
    {
        using var doc = new LayoutDocument { PageSize = new PdfRectangle(0, 0, 300, 200) };
        var list = new ListElement(style);
        for (var i = 1; i <= 56; i++) list.Add($"item {i}");
        doc.Add(list);

        var markers = Shown(doc, out var pages).Where((_, i) => i % 2 == 0).ToList();

        Assert.True(pages > 1, "the construct: the list splits");
        Assert.Equal(Enumerable.Range(1, 56).Select(list.FormatMarker), markers);
        Assert.Equal([at26, at27, at56], [markers[25], markers[26], markers[55]]);
    }

    private static List<string> Shown(LayoutDocument doc, out int pages)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        pages = Regex.Matches(System.Text.Encoding.Latin1.GetString(ms.ToArray()), @"/Type\s*/Page\b").Count;
        return
        [
            .. Regex.Matches(PdfTestUtil.DecompressAllFlatStreams(ms.ToArray()), @"\(((?:\\.|[^\\)])*)\)\s*Tj")
                .Select(m => m.Groups[1].Value),
        ];
    }
}
