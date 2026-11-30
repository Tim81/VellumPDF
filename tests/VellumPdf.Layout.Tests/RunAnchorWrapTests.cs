// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using static VellumPdf.Layout.Tests.RunAnchorSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The line an anchored run is on, in every path the wrap places a word by: whole, joined across
/// runs that share a style instance, cut by <c>HardBreakWord</c> at a character or after a place,
/// and placed after a tab. The expected line comes from the wrap's own output: the k-th character
/// of a word, counted over the runs in order, is on the line that holds the k-th word character of
/// the lines.
/// </summary>
public sealed class RunAnchorWrapTests
{
    private static bool IsWordChar(char c) => !(c is ' ' or '\n' or '\r' or '\t');

    // The line of each word character of the wrap, in order.
    private static List<int> LinesOfWordChars(List<LineFragment[]> lines)
    {
        var found = new List<int>();
        for (var l = 0; l < lines.Count; l++)
            foreach (var fragment in lines[l])
                foreach (var c in fragment.Text)
                    if (IsWordChar(c)) found.Add(l);
        return found;
    }

    private static void Check(IReadOnlyList<TextRun> runs, double width, bool atPlaces, IReadOnlyList<TabStop>? stops, string what)
    {
        var map = new RunAnchorMap();
        var (lines, _) = ParagraphRenderer.WordWrapWith(runs, width, out _, stops, atPlaces, map);
        var resolved = map.Resolve(lines.Count);
        var where = LinesOfWordChars(lines);

        var expected = new List<int>();
        var before = 0;
        foreach (var run in runs)
        {
            if (run.Anchor is not null) expected.Add(before < where.Count ? where[before] : lines.Count - 1);
            before += run.Text.Count(IsWordChar);
        }

        Assert.True(
            expected.SequenceEqual(resolved.Select(r => r.Line)),
            $"{what}: expected [{string.Join(",", expected)}] but the map says [{string.Join(",", resolved.Select(r => r.Line))}]"
            + $" for width {width}, atPlaces {atPlaces}, runs [{string.Join("|", runs.Select(r => r.Text.Replace("\n", "\\n").Replace("\t", "\\t")))}]");
    }

    private static readonly TextStyle Courier = new() { Font = Standard14.Courier, FontSize = 10 };
    private static readonly TextStyle CourierTwin = new() { Font = Standard14.Courier, FontSize = 10 };
    private static readonly TextStyle Big = new() { Font = Standard14.Courier, FontSize = 14 };

    [Fact]
    public void ARunThatContinuesAWordACutSplits_isOnTheLineItsFirstCharacterIsCutOnto()
    {
        // 16 characters a line; the word is 40, in eight runs of five that share one style instance,
        // so it is one token and the runs begin at offsets 0, 5, 10, ... of it: characters 0 to 15
        // are on the first line, 16 to 31 on the second.
        var runs = Enumerable.Range(0, 8)
            .Select(i => new TextRun(new string((char)('a' + i), 5), Courier) { Anchor = "r" + i })
            .ToArray();
        var map = new RunAnchorMap();
        var (lines, _) = ParagraphRenderer.WordWrapWith(runs, 96, out _, null, false, map);

        Assert.Equal(3, lines.Count);
        Assert.Equal([0, 0, 0, 0, 1, 1, 1, 2], map.Resolve(lines.Count).Select(r => r.Line));
    }

    [Fact]
    public void ARunThatContinuesAWordInAnotherStyleInstance_isOnTheLineItsFirstCharacterIsCutOnto()
    {
        // The same word, but each run is a style instance of its own, so each is a token of the word.
        var runs = Enumerable.Range(0, 8)
            .Select(i => new TextRun(new string((char)('a' + i), 5), i % 2 == 0 ? Courier : CourierTwin) { Anchor = "r" + i })
            .ToArray();
        var map = new RunAnchorMap();
        var (lines, _) = ParagraphRenderer.WordWrapWith(runs, 96, out _, null, false, map);

        Assert.Equal([0, 0, 0, 0, 1, 1, 1, 2], map.Resolve(lines.Count).Select(r => r.Line));
    }

    [Fact]
    public void ARunInALongPathCutAfterAPlace_isOnTheLineItsCharacterIsCutOnto()
    {
        var path = "/usr/share/doc/some-package-name/changelog";
        var runs = new List<TextRun>();
        for (var i = 0; i < path.Length; i += 4)
            runs.Add(new TextRun(path.Substring(i, Math.Min(4, path.Length - i)), Courier) { Anchor = "r" + i });
        Check(runs, 96, atPlaces: true, null, "a path");
        Check(runs, 96, atPlaces: false, null, "a path");
    }

    [Fact]
    public void ARunWithNothingToDraw_isOnTheLineOfTheNextWord_orTheLastLine()
    {
        var runs = new[]
        {
            new TextRun("", Courier) { Anchor = "start" },
            new TextRun("alpha beta ", Courier),
            new TextRun("   ", Courier) { Anchor = "spaces" },
            new TextRun("gamma\n", Courier),
            new TextRun("\n", Courier) { Anchor = "breaks" },
            new TextRun("delta", Courier),
            new TextRun("", Courier) { Anchor = "end" },
        };
        var map = new RunAnchorMap();

        // 6 characters a line: alpha | beta | gamma | (empty) | delta
        var (lines, _) = ParagraphRenderer.WordWrapWith(runs, 36, out _, null, false, map);
        var at = map.Resolve(lines.Count).ToDictionary(r => r.Name, r => r.Line);

        Assert.Equal(5, lines.Count);
        Assert.Equal(0, at["start"]);
        Assert.Equal(2, at["spaces"]);
        Assert.Equal(4, at["breaks"]);
        Assert.Equal(4, at["end"]);
    }

    [Fact]
    public void ARunOfNoBreakSpaces_isAWord_andNotAMarker()
    {
        var runs = new[]
        {
            new TextRun("alpha ", Courier),
            new TextRun("\u00A0\u00A0", Courier) { Anchor = "nbsp" },
            new TextRun(" beta", Courier),
        };
        var map = new RunAnchorMap();

        // alpha | nbsp | beta on 6-character lines: the run draws, so it is on line 1, not line 2.
        var (lines, _) = ParagraphRenderer.WordWrapWith(runs, 36, out _, null, false, map);

        Assert.Equal(3, lines.Count);
        Assert.Equal(1, map.Resolve(lines.Count).Single().Line);
    }

    [Fact]
    public void AMarkerInsideAWord_isOnTheLineTheWordContinuesOn()
    {
        // "abcdefgh" is cut after six characters; the marker sits between "abcd" and "efgh" of one
        // token, so the next word character is the 'e' of the first line.
        var runs = new[]
        {
            new TextRun("abcd", Courier),
            new TextRun("", Courier) { Anchor = "inside" },
            new TextRun("efghijkl", Courier),
        };
        var map = new RunAnchorMap();
        var (lines, _) = ParagraphRenderer.WordWrapWith(runs, 36, out _, null, false, map);

        Assert.Equal(2, lines.Count);
        Assert.Equal(0, map.Resolve(lines.Count).Single().Line);
    }

    [Fact]
    public void ARunWithANullStyleAndNoWord_isAMarker()
    {
        var runs = new[]
        {
            new TextRun("one ", Courier),
            new TextRun(" ", null!) { Anchor = "nostyle" },
            new TextRun("two", Courier),
        };
        var map = new RunAnchorMap();
        var (lines, _) = ParagraphRenderer.WordWrapWith(runs, 24, out _, null, false, map);

        Assert.Equal(2, lines.Count);
        Assert.Equal(1, map.Resolve(lines.Count).Single().Line);
    }

    // ── The same rule over many shapes ────────────────────────────────────────────────────────

    private static string RandomText(Random random, bool tabs)
    {
        var alphabet = tabs ? "abcdefgh  \n//--\t" : "abcdefgh  \n//--";
        var length = random.Next(0, 14);
        var text = new StringBuilder();
        for (var i = 0; i < length; i++) text.Append(alphabet[random.Next(alphabet.Length)]);
        return text.ToString();
    }

    [Fact]
    public void ForAnyWrap_theLineOfARunIsTheLineOfItsFirstWordCharacter()
    {
        var random = new Random(719);
        TextStyle[] styles = [Courier, CourierTwin, Big];
        for (var trial = 0; trial < 4_000; trial++)
        {
            var tabs = trial % 4 == 3;
            var runs = new List<TextRun>();
            var count = random.Next(1, 9);
            for (var i = 0; i < count; i++)
            {
                var text = RandomText(random, tabs);
                var anchored = random.Next(3) != 0;
                var style = text.Trim().Length == 0 && random.Next(4) == 0 ? null! : styles[random.Next(styles.Length)];
                runs.Add(new TextRun(text, style) { Anchor = anchored ? "a" + i : null });
            }

            IReadOnlyList<TabStop>? stops = tabs ? [new TabStop(30), new TabStop(70, TabAlignment.Right)] : null;
            Check(runs, 20 + random.Next(0, 160), atPlaces: random.Next(2) == 0, stops, "trial " + trial);
        }
    }
}
