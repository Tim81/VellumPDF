// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// Where the tokeniser met the first word character of an anchored run: the token that holds it
/// and its UTF-16 offset in that token's text. A token is never split to give a run a boundary,
/// because splitting one would change the width it is measured at and the bytes it is drawn in.
/// <paramref name="Token"/> is -1 for a marker that no word character follows.
/// </summary>
internal readonly record struct RunMark(TextRun Run, int Token, int Offset);

/// <summary>An anchored run and the line its first word character is drawn on.</summary>
internal readonly record struct RunAnchorLine(TextRun Run, string Name, int Line);

/// <summary>
/// The side map from the tokens of one wrap to the line each is drawn on, kept only for the
/// runs that hold an anchor, so a paragraph without one allocates nothing for it.
/// </summary>
/// <remarks>
/// The wrap places a token in one of three ways: whole, on the line being built; as part of a word
/// cut by <c>HardBreakWord</c>, where a line can start inside a token; and, with tab stops, through
/// the same two. Each placement reports the line it starts on, and each cut reports the line it
/// opens, so the line of any (token, offset) is the line of the token's word, moved on by the last
/// cut at or before that offset. Nothing is measured here: the positions come from indices alone,
/// so no glyph is added to an embedded font's subset by an anchor.
/// </remarks>
internal sealed class RunAnchorMap
{
    private int[]? _tokenLine;
    private List<(int Token, int Offset, int Line)>? _cuts;

    /// <summary>The anchored runs the tokeniser found, in the order they were met.</summary>
    internal List<RunMark> Marks { get; } = [];

    /// <summary>Starts a wrap of <paramref name="tokenCount"/> tokens; the marks stay.</summary>
    internal void Begin(int tokenCount)
    {
        _tokenLine = new int[tokenCount];
        _cuts = null;
    }

    /// <summary>The tokens <paramref name="first"/> up to <paramref name="end"/> are one word that
    /// starts on <paramref name="line"/>.</summary>
    internal void Place(int first, int end, int line)
    {
        for (var k = first; k < end; k++) _tokenLine![k] = line;
    }

    /// <summary>A forced cut opens <paramref name="line"/> at <paramref name="offset"/> of
    /// <paramref name="token"/>.</summary>
    internal void Cut(int token, int offset, int line) => (_cuts ??= []).Add((token, offset, line));

    /// <summary>The line of every mark, once the wrap has made <paramref name="lineCount"/> lines.</summary>
    internal RunAnchorLine[] Resolve(int lineCount)
    {
        var result = new RunAnchorLine[Marks.Count];
        for (var m = 0; m < result.Length; m++)
        {
            var mark = Marks[m];
            int line;
            if (mark.Token < 0)
            {
                line = Math.Max(0, lineCount - 1);
            }
            else
            {
                line = _tokenLine![mark.Token];
                if (_cuts is not null)
                {
                    foreach (var cut in _cuts)
                    {
                        if (cut.Token > mark.Token || (cut.Token == mark.Token && cut.Offset > mark.Offset)) break;
                        line = Math.Max(line, cut.Line);
                    }
                }
            }

            result[m] = new RunAnchorLine(mark.Run, mark.Run.Anchor!, line);
        }

        return result;
    }

    /// <summary>Whether any run of <paramref name="runs"/> holds an anchor.</summary>
    internal static bool Holds(IReadOnlyList<TextRun> runs)
    {
        for (var i = 0; i < runs.Count; i++)
            if (runs[i].Anchor is not null) return true;
        return false;
    }
}
