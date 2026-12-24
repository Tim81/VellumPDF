// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Rendering;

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
    /// <see cref="ArgumentException"/> for the rest. The message for a null anchor and for an
    /// invalid one names the anchor's position in the list, counted from 0, and for an invalid one
    /// also gives a length or a character position and never the name; the parameter is
    /// <c>anchors</c>. The list is copied, so changing the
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
            try
            {
                AnchorNames.Validate(anchors[i]);
            }
            catch (ArgumentException ex)
            {
                // The rule's message names a parameter called value; this one names the position.
                var detail = ex.Message;
                var suffix = detail.LastIndexOf(" (Parameter '", StringComparison.Ordinal);
                if (suffix > 0) detail = detail[..suffix];
                throw new ArgumentException(
                    $"Anchor {i.ToString(CultureInfo.InvariantCulture)} of the index entry is refused: {detail}",
                    nameof(anchors), ex);
            }

            if (!copy.Contains(anchors[i], StringComparer.Ordinal)) copy.Add(anchors[i]);
        }

        Term = term;
        Anchors = copy.AsReadOnly();
    }

    /// <summary>The text printed for the entry, as given.</summary>
    /// <remarks>Never null, empty or only white space.</remarks>
    public string Term { get; }

    /// <summary>
    /// The language of the entry, a language tag such as <c>"nl-NL"</c>, or null, the default, when
    /// it is the document's. In a tagged document it is written as <c>/Lang</c> on the <c>P</c> of
    /// the entry's line, so it covers the term and the page labels (ISO 32000-1, 14.9.2.3).
    /// </summary>
    /// <remarks>
    /// <b>A value that is not a well-formed language tag is refused.</b> This <c>init</c> accessor
    /// throws <see cref="ArgumentException"/> with <c>ParamName</c> <c>Language</c>, whatever the
    /// document that later holds the entry claims, tagged or not. The form is that of BCP 47 (RFC
    /// 5646, section 2.1), which <c>ISO 32000-2:2020, 14.9.2.2</c> names. A file with a PDF/A-2
    /// claim is PDF 1.7, and <c>ISO 32000-1:2008, 14.9.2.2</c> names the older RFC 3066, whose
    /// grammar also takes <c>en-1</c>. This member holds every document to the newer form, and each
    /// tag it takes is a tag by RFC 3066 too. The value is read after white space is trimmed from
    /// both ends; no registry is read, so <c>xx</c> passes. <c>en_US</c>, <c>en-</c> and
    /// <c>en-1</c> are refused.
    /// <para><b>What is ignored.</b> Null, an empty string and white space write no <c>/Lang</c>,
    /// and an untagged document writes none. The value is trimmed where it is written.
    /// <see cref="IndexElement.Add(string, string[])"/> makes an entry with none; set this on an
    /// entry you pass to <see cref="IndexElement.Add(IndexEntry)"/>.</para>
    /// <para><b>A term has one line and one language.</b> A second entry with the same term is
    /// refused, whatever its language. One spelling in two languages needs two different terms,
    /// such as <c>chat (fr)</c> beside <c>chat</c>.</para>
    /// <para><b>Under a PDF/A-2 claim a tag over 32,767 bytes as written is refused by the
    /// save</b> (ISO 19005-2, 6.1.13). The refusal comes after the layout, so the document cannot be
    /// saved again. <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from this <c>init</c> accessor for a value that is not a well-formed language tag.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this property, under a PDF/A-2 claim, for a tag over 32,767
    /// bytes as written in a tagged document.
    /// </exception>
    public string? Language
    {
        get => _language;
        init => _language = LanguageTags.Require(value, nameof(Language));
    }

    private readonly string? _language;

    /// <summary>The anchors the term is found at, in the order given, each once.</summary>
    /// <remarks>Never empty and never holds a null; each is a valid anchor name.</remarks>
    public IReadOnlyList<string> Anchors { get; }
}
