// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Layout.Core;

/// <summary>
/// The <c>ActualText</c> of one run, as one wrap draws it. The style the run is drawn in holds it,
/// so the run's text is never joined to a neighbour's, and every fragment of it names it.
/// </summary>
internal sealed class RunReplacement(string text)
{
    /// <summary>The replacement text, as the caller gave it.</summary>
    public string Text { get; } = text;

    /// <summary>The first line that shows a piece of the run; -1 before they are read.</summary>
    public int FirstLine { get; private set; } = -1;

    /// <summary>The last line that shows a piece of the run.</summary>
    public int LastLine { get; private set; }

    /// <summary>The last piece of the run.</summary>
    public string LastShown { get; private set; } = string.Empty;

    /// <summary>Whether that piece closes its line.</summary>
    public bool ClosesLine { get; private set; }

    /// <summary>Records one piece of the run, in the order the lines hold them.</summary>
    public void Note(int line, string shown, bool closesLine)
    {
        if (FirstLine < 0) FirstLine = line;
        LastLine = line;
        LastShown = shown;
        ClosesLine = closesLine;
    }
}
