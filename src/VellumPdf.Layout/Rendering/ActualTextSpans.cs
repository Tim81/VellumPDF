// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// The <c>Span</c> sequences of the runs with <c>ActualText</c> in one element's content, and those
/// that declare the language of a reference's label. Of each kind one is open at a time, over every
/// string that follows without another between. A language sequence is outside: the sequence of a
/// replaced run nests in it (ISO 32000-1, 14.9.2.3).
/// </summary>
internal sealed class ActualTextSpans
{
    private RunReplacement? _open;
    private HashSet<RunReplacement>? _written;
    private string? _language;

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
        CloseReplacement(canvas);
        var write = first && (_written ??= []).Add(next);
        canvas.BeginSpanMarkedContent(actualText: write ? Text(next.Text, space) : string.Empty);
        _open = next;
    }

    /// <summary>
    /// Makes <paramref name="language"/> the one declared, or none when it is null. A change closes
    /// both sequences and, for a language, opens one.
    /// </summary>
    internal void Declare(PdfCanvas canvas, string? language)
    {
        if (string.Equals(language, _language, StringComparison.Ordinal)) return;
        Close(canvas);
        if (language is null) return;
        canvas.BeginSpanMarkedContent(lang: language);
        _language = language;
    }

    /// <summary>Closes the sequences when they declare a language other than <paramref name="language"/>.</summary>
    internal void CloseLanguageUnless(PdfCanvas canvas, string? language)
    {
        if (_language is not null && !string.Equals(language, _language, StringComparison.Ordinal)) Close(canvas);
    }

    /// <summary>Closes the sequences that do not hold what is shown next.</summary>
    internal void CloseUnless(PdfCanvas canvas, RunReplacement? next, string? language)
    {
        CloseLanguageUnless(canvas, language);
        if (!ReferenceEquals(next, _open)) CloseReplacement(canvas);
    }

    internal void CloseReplacement(PdfCanvas canvas)
    {
        if (_open is null) return;
        canvas.EndMarkedContent();
        _open = null;
    }

    internal void Close(PdfCanvas canvas)
    {
        CloseReplacement(canvas);
        if (_language is null) return;
        canvas.EndMarkedContent();
        _language = null;
    }
}
