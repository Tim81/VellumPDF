// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Images;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>The documents and readbacks the caption tests share (#295).</summary>
internal static class CaptionSupport
{
    /// <summary>A tagged document with the content box 260 by 260 at (20, 20).</summary>
    internal static Document Doc(double height = 300, bool tagged = true)
    {
        var doc = NewDoc(300, height);
        doc.Tagged = tagged;
        doc.Language = "en-US";
        doc.Info.Title = "Captions";
        return doc;
    }

    internal static Caption Cap(string text = "Table 1. Totals") => new(text, Courier10);

    /// <summary>A table of one column, with rows <c>R01</c>, <c>R02</c>, ... each one 20 pt
    /// tall.</summary>
    internal static TableElement Table(int rows, Caption? caption, CaptionPlacement placement = CaptionPlacement.Before, string? anchor = null) =>
        Fill(new TableElement { DefaultCellStyle = Courier10, Caption = caption, CaptionPlacement = placement, Anchor = anchor }, rows);

    private static TableElement Fill(TableElement table, int rows)
    {
        table.SetColumnWidths(200);
        for (var i = 1; i <= rows; i++)
            table.AddRow().AddCell("R" + i.ToString("00", CultureInfo.InvariantCulture));
        return table;
    }

    internal static ListElement List(int items, Caption? caption, string? anchor = null) =>
        Items(new ListElement(ListStyle.Unordered) { DefaultStyle = Courier10, Caption = caption, Anchor = anchor }, items);

    private static ListElement Items(ListElement list, int items)
    {
        for (var i = 1; i <= items; i++)
            list.Add("I" + i.ToString("00", CultureInfo.InvariantCulture));
        return list;
    }

    private static byte[] Bmp(int width, int height) => ImageFitToPageTests.Bmp(width, height);

    internal static LayoutImage Image(int w, int h, Caption? caption, double? width = null, bool fit = false, string? anchor = null) =>
        new(BmpImageLoader.Load(Bmp(w, h))) { Width = width, FitToPage = fit, Caption = caption, AltText = "A square", Anchor = anchor };

    /// <summary>The text shown on each page, in the order drawn.</summary>
    internal static List<List<string>> PageTexts(byte[] pdf) =>
        [.. PreformattedSupport.PageContents(pdf).Select(Shown)];

    /// <summary>The elements of the structure tree, as <see cref="NoteBlockSupport.StructTree"/>
    /// prints it.</summary>
    internal static string Tree(byte[] pdf) => StructTree(pdf);

    /// <summary>The tree of every Table element, one per page part, in the order the objects are
    /// written.</summary>
    internal static List<string> Subtrees(byte[] pdf, string type)
    {
        var tree = StructTree(pdf);
        return [.. Regex.Matches(tree, type + @"\(").Select(m => Balanced(tree, m.Index))];

        static string Balanced(string s, int start)
        {
            var depth = 0;
            for (var i = start; i < s.Length; i++)
            {
                if (s[i] == '(') depth++;
                else if (s[i] == ')' && --depth == 0) return s[start..(i + 1)];
            }

            return s[start..];
        }
    }
}
