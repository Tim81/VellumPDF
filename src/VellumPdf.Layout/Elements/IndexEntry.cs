// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements;

/// <summary>One term of an <see cref="IndexElement"/> and the anchors it is found at.</summary>
/// <remarks>
/// An entry is immutable once built. The anchors are names that other elements of the document hold
/// with their <c>Anchor</c> property (see <see cref="Paragraph.Anchor"/> and
/// <see cref="TextRun.Anchor"/>); whether an element holds each name is checked by the save, not
/// here.
/// </remarks>
public sealed class IndexEntry
{
    /// <summary>Creates an entry for <paramref name="term"/> found at <paramref name="anchors"/>.</summary>
    /// <remarks>
    /// <b>A term that is null, empty or only white space, an empty list of anchors, a null anchor,
    /// and an anchor outside the rule of <see cref="Paragraph.Anchor"/> are refused here.</b> The
    /// constructor throws <see cref="ArgumentNullException"/> for a null term or sequence and
    /// <see cref="ArgumentException"/> for the rest, naming the anchor's index; the message gives
    /// a length or a character position and never the name. The list is copied, so changing the
    /// array afterwards has no effect, and a name given twice is kept once, at its first
    /// position. A name no element holds is refused by the save, before any layout, not here, and
    /// so is a name that starts with the library's reserved prefix.
    /// </remarks>
    /// <param name="term">The text printed for the entry.</param>
    /// <param name="anchors">The anchors the term is found at; each is a link target.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="term"/> or <paramref name="anchors"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="term"/> is empty or white space, <paramref name="anchors"/> is empty or holds
    /// a null item, or an anchor breaks the rule of <see cref="Paragraph.Anchor"/>.
    /// </exception>
    public IndexEntry(string term, params string[] anchors)
    {
        ArgumentNullException.ThrowIfNull(term);
        ArgumentNullException.ThrowIfNull(anchors);
        if (string.IsNullOrWhiteSpace(term))
            throw new ArgumentException("An index term must hold a character other than white space.", nameof(term));
        if (anchors.Length == 0)
            throw new ArgumentException("An index entry needs at least one anchor to point at.", nameof(anchors));

        var copy = new List<string>(anchors.Length);
        for (var i = 0; i < anchors.Length; i++)
        {
            if (anchors[i] is null)
                throw new ArgumentException(
                    $"Anchor {i.ToString(CultureInfo.InvariantCulture)} of the index entry is null.", nameof(anchors));
            AnchorNames.Validate(anchors[i]);
            if (!copy.Contains(anchors[i], StringComparer.Ordinal)) copy.Add(anchors[i]);
        }

        Term = term;
        Anchors = copy.AsReadOnly();
    }

    /// <summary>The text printed for the entry, as given.</summary>
    /// <remarks>Never null, empty or only white space.</remarks>
    public string Term { get; }

    /// <summary>The anchors the term is found at, in the order given, each once.</summary>
    /// <remarks>Never empty and never holds a null; each is a valid anchor name.</remarks>
    public IReadOnlyList<string> Anchors { get; }
}
