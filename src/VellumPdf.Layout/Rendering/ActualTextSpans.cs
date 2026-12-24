// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// The <c>Span</c> sequences of the runs with <c>ActualText</c> in one element's content. One is
/// open at a time, over every string of one run that follows without another between.
/// </summary>
internal sealed class ActualTextSpans
{
    private RunReplacement? _open;
    private HashSet<RunReplacement>? _written;

    /// <summary>
    /// The replacement text, with a space at its end when <paramref name="space"/> is set: the run's
    /// last string ends in one, or a tagged line ends there that no word was cut at. The second case
    /// holds also where no font can show the space, since the value needs no glyph.
    /// </summary>
    internal static string Text(string actualText, bool space) =>
        space && !actualText.EndsWith(' ') ? actualText + " " : actualText;

    /// <summary>
    /// Opens the sequence of <paramref name="next"/> when it is not open. The replacement is
    /// written once: <paramref name="first"/> says whether this content shows the run's start.
    /// </summary>
    internal void Enter(PdfCanvas canvas, RunReplacement next, bool first, bool space)
    {
        if (ReferenceEquals(next, _open)) return;
        Close(canvas);
        var write = first && (_written ??= []).Add(next);
        canvas.BeginSpanMarkedContent(actualText: write ? Text(next.Text, space) : string.Empty);
        _open = next;
    }

    /// <summary>Closes the open sequence unless it is that of <paramref name="next"/>.</summary>
    internal void CloseUnless(PdfCanvas canvas, RunReplacement? next)
    {
        if (!ReferenceEquals(next, _open)) Close(canvas);
    }

    internal void Close(PdfCanvas canvas)
    {
        if (_open is null) return;
        canvas.EndMarkedContent();
        _open = null;
    }
}
