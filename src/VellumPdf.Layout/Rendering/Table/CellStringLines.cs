// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering.Table;

/// <summary>The lines a string cell wraps into, with the lines that end inside a word.</summary>
internal sealed class CellStringLines : List<string>
{
    // Null until a word is cut, which most cells never are.
    private HashSet<int>? _cuts;

    /// <summary>True when the line ends inside a word, which goes on in the next line.</summary>
    internal bool CutAfter(int line) => _cuts?.Contains(line) ?? false;

    /// <summary>Adds the lines of a word wider than the line, and marks all but the last as
    /// cut.</summary>
    internal void AddCutWord(string word, TextStyle style, double maxWidth, bool atPlaces)
    {
        var first = Count;
        TableRenderer.HardBreakWord(word, style, maxWidth, this, atPlaces);
        for (var i = first; i < Count - 1; i++)
            (_cuts ??= []).Add(i);
    }

    /// <summary>Adds the lines of <paramref name="other"/> with their marks.</summary>
    internal void Append(CellStringLines other)
    {
        if (other._cuts is { } cuts)
        {
            foreach (var cut in cuts)
                (_cuts ??= []).Add(Count + cut);
        }

        AddRange(other);
    }
}
