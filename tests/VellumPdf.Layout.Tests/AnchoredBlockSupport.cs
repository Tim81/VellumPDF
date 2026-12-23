// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>Documents and readbacks the anchored block tests share.</summary>
internal static class AnchoredBlockSupport
{
    /// <summary>Page 300 x 400, margin 20: the content area is (20, 20) and 260 x 360.</summary>
    internal static Document Page() => NewDoc(300, 400);

    /// <summary>Every page's text with where it is drawn: the text, then x and y as written.</summary>
    internal static List<(string Text, double X, double Y)> TextAt(string content) =>
        [.. Regex.Matches(PdfTestUtil.WithoutLineEndSpaces(content), @"^1 0 0 1 (?<x>\S+) (?<y>\S+) Tm\n\((?<t>(?:\\.|[^\\)])*)\) Tj$", RegexOptions.Multiline)
            .Select(m => (m.Groups["t"].Value,
                double.Parse(m.Groups["x"].Value, CultureInfo.InvariantCulture),
                double.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture)))];

    /// <summary>The page index (0-based) of the first page that shows <paramref name="text"/>, or -1.</summary>
    internal static int PageOf(List<string> pages, string text) =>
        pages.FindIndex(p => Shown(p).Contains(text));

    /// <summary>Courier 10 text of <paramref name="lines"/> lines, one <c>Ln</c> label each, 12 pt apiece.</summary>
    internal static Paragraph Fill(int lines, double spaceAfter = 0) =>
        new(Lines(lines), Courier10) { SpaceAfter = spaceAfter };

    /// <summary>A block with one Courier 10 paragraph of the given text.</summary>
    internal static AnchoredBlock Block(
        string text = "ZZ", double width = 100, AnchorPosition position = AnchorPosition.TopLeft,
        AnchorFrame frame = AnchorFrame.Page, double x = 0, double y = 0, bool artifact = false) =>
        new AnchoredBlock(width)
        {
            Position = position,
            RelativeTo = frame,
            OffsetX = x,
            OffsetY = y,
            IsArtifact = artifact,
        }.Add(new Paragraph(text, Courier10));

    internal static string Message(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    internal static bool Tagged(PdfConformance claim) => claim != PdfConformance.None;
}
