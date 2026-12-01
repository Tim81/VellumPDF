// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.NoteBlockSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The geometry the run anchor tests share. Courier at 10 pt draws every character 6 pt wide on a
/// 12 pt line, so a page 140 pt wide with a 20 pt margin holds 16 characters a line and one word
/// of 15 characters on each, and a page 200 pt tall holds 13 such lines.
/// </summary>
internal static class RunAnchorSupport
{
    internal const double Width = 140;
    internal const double Height = 200;
    internal const double Margin = 20;
    internal const double Line = 12;
    internal const int LinesPerPage = 13;

    internal static TextStyle C => Courier10;

    internal static Document NewPage(PdfConformance conformance = PdfConformance.None, double width = Width)
    {
        var doc = new Document
        {
            PageSize = new PdfRectangle(0, 0, width, Height),
            Margins = new EdgeInsets(Margin),
            Timestamp = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
            DocumentId = new byte[16],
        };
        if (conformance != PdfConformance.None) doc.Conformance = conformance;
        return doc;
    }

    /// <summary>The word that fills line <paramref name="k"/> of a page: 15 characters.</summary>
    internal static string Word(int k) => "L" + k.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + "xxxxxxxxxxxx";

    /// <summary>Words <paramref name="from"/> up to <paramref name="to"/>, each followed by a space.</summary>
    internal static string Words(int from, int to) =>
        string.Concat(Enumerable.Range(from, to - from).Select(k => Word(k) + " "));

    /// <summary>A paragraph of <paramref name="count"/> lines whose run <paramref name="at"/> starts the line of the
    /// same index and is anchored <paramref name="name"/>.</summary>
    internal static Paragraph Anchored(int count, int at, string name, TextStyle? style = null)
    {
        var s = style ?? C;
        return new Paragraph(
        [
            new TextRun(Words(0, at), s),
            new TextRun(Words(at, at + 1), s) { Anchor = name },
            new TextRun(Words(at + 1, count), s),
        ]);
    }

    /// <summary>The PDF y of the top of line <paramref name="line"/> of a piece that starts at the top
    /// margin of a page.</summary>
    internal static double Top(int line) => Height - Margin - (line * Line);

    internal static Dest Where(Document doc, string name) => Dests(LinkSupport.Save(doc))[name];

    /// <summary>The text each page shows, with where it is shown, in page-tree order.</summary>
    internal static List<List<ContentStreamReadback.TextPlacement>> PagePlacements(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var kids = Regex.Match(text, @"/Kids \[([^\]]*)\]").Groups[1].Value;
        var pages = new List<List<ContentStreamReadback.TextPlacement>>();
        foreach (Match kid in Regex.Matches(kids, @"(\d+) 0 R"))
        {
            var number = int.Parse(kid.Groups[1].Value, CultureInfo.InvariantCulture);
            var page = Regex.Match(text, $@"(?m)^{number} 0 obj
<<(?<d>.*?)>>
endobj", RegexOptions.Singleline);
            var contents = int.Parse(
                Regex.Match(page.Groups["d"].Value, @"/Contents (\d+) 0 R").Groups[1].Value, CultureInfo.InvariantCulture);
            var head = Regex.Match(text, $@"(?m)^{contents} 0 obj
(?<d><<.*?>>)
stream
", RegexOptions.Singleline);
            var length = int.Parse(
                Regex.Match(head.Groups["d"].Value, @"/Length (\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
            using var input = new MemoryStream(pdf, head.Index + head.Length, length);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            zlib.CopyTo(output);
            pages.Add(ContentStreamReadback.TextPlacements(Encoding.Latin1.GetString(output.ToArray())));
        }

        return pages;
    }

    /// <summary>
    /// Asserts that the destination <paramref name="name"/> is on the page where a text shows
    /// <paramref name="word"/> and at the top of the line that text sits on: the baseline is the
    /// font size below the top, for the single style the tests draw in.
    /// </summary>
    internal static void AssertAt(byte[] pdf, string name, string word, double fontSize = 10)
    {
        var dest = Dests(pdf)[name];
        var pages = PagePlacements(pdf);
        for (var p = 0; p < pages.Count; p++)
        {
            foreach (var shown in pages[p])
            {
                if (!shown.Text.Contains(word, StringComparison.Ordinal)) continue;
                Assert.Equal(p, dest.Page);
                Assert.Equal(shown.Y + fontSize, dest.Top, 4);
                return;
            }
        }

        Assert.Fail($"no page shows '{word}'");
    }
}
