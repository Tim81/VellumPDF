// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;

namespace VellumPdf.Annotations;

/// <summary>
/// Describes a /Link annotation to be attached to a page.
/// Use <see cref="Uri"/> for external hyperlinks, <see cref="DestPage"/> for an internal link to a
/// position on a page, or <see cref="DestName"/> for an internal link to a destination added with
/// <see cref="PdfDocument.AddNamedDestination"/>.
/// </summary>
public sealed class PdfLinkAnnotation
{
    /// <summary>Annotation bounding rectangle in PDF user-space (points, Y-up).</summary>
    /// <remarks><b>Under a PDF/A-2 claim the save refuses a written coordinate of magnitude above
    /// 3.403 × 10^38</b> with <see cref="InvalidOperationException"/>, because ISO 19005-2, 6.1.13
    /// allows no larger real and the file would not comply. A registered link cannot be removed, so
    /// a new value needs a new document.</remarks>
    public required PdfRectangle Rect { get; init; }

    /// <summary>
    /// External URI action target, written as <c>/A &lt;&lt; /S /URI &gt;&gt;</c>.
    /// </summary>
    /// <remarks>
    /// <b>A <see cref="Uri"/> together with <see cref="DestName"/> is refused.</b>
    /// <see cref="PdfDocument.RegisterLinkAnnotation"/> throws <see cref="ArgumentException"/> for
    /// it (<c>ParamName</c> <c>annotation</c>), because ISO 32000-2, Table 176 does not permit
    /// <c>Dest</c> beside an <c>A</c> entry. An empty string counts as set.
    /// <para>When <see cref="Uri"/> and <see cref="DestPage"/> are both set, the save writes the
    /// <c>/A</c> action and leaves <see cref="DestPage"/>, <see cref="DestLeft"/> and
    /// <see cref="DestTop"/> out, without a message. <b>Do not pass</b> both: 3.0 will refuse the
    /// pair.</para>
    /// <para><b>Under a PDF/A-2 claim a URI over 32,767 bytes as written, which is percent-encoded, is refused by the
    /// save</b> (ISO 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for a URI over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="VellumPdf.Document.PdfDocument.Save(System.IO.Stream)"/>.</exception>
    public string? Uri { get; init; }

    /// <summary>
    /// Target page for an internal /XYZ destination, written as
    /// <c>/Dest [page /XYZ left top null]</c>. Resolved to a page indirect-reference during
    /// <see cref="PdfDocument.Save"/>.
    /// </summary>
    /// <remarks>
    /// <b>A <see cref="DestPage"/> together with <see cref="DestName"/> is refused.</b>
    /// <see cref="PdfDocument.RegisterLinkAnnotation"/> throws <see cref="ArgumentException"/> for
    /// it (<c>ParamName</c> <c>annotation</c>), because both would fill the one <c>Dest</c> entry.
    /// <para><b>Silently ignored:</b> a page that is not one of the saving document's pages. The
    /// link is then written with neither <c>/A</c> nor <c>/Dest</c>. When <see cref="Uri"/> is also
    /// set, this property is ignored; see <see cref="Uri"/>.</para>
    /// </remarks>
    public PdfPage? DestPage { get; init; }

    private string? _destName;

    /// <summary>
    /// The name of a destination added with <see cref="PdfDocument.AddNamedDestination"/>. When
    /// set, the link is written as <c>/Dest (name)</c>, a byte string of the name's ASCII
    /// characters (ISO 32000-2, 12.3.2.4 and Table 176), and a reader looks the name up in the
    /// document's <c>/Dests</c> name tree.
    /// </summary>
    /// <remarks>
    /// <b>A name outside the rule is refused.</b> The <see langword="init"/> accessor throws
    /// <see cref="ArgumentException"/> (<c>ParamName</c> <c>value</c>) for a name that is empty,
    /// has more than 127 characters, or holds a character other than <c>A-Z a-z 0-9 . _ - :</c>.
    /// <see langword="null"/> means no name and is accepted. The message gives the index and code
    /// point of a bad character and never quotes the name.
    /// <para><b>Combinations are refused by <see cref="PdfDocument.RegisterLinkAnnotation"/>,</b>
    /// not here, because an initializer sees one property at a time: <see cref="Uri"/> or
    /// <see cref="DestPage"/> set beside this name throws <see cref="ArgumentException"/> there
    /// (<c>ParamName</c> <c>annotation</c>). A link on one of the document's pages whose name no
    /// destination carries is refused from <see cref="PdfDocument.Save(System.IO.Stream)"/>,
    /// <see cref="PdfDocument.SaveAsync"/> and <see cref="PdfDocument.PrepareForSigning"/> with
    /// <see cref="InvalidOperationException"/> naming the destination, before anything is written;
    /// the document stays usable. A link on a page the document does not own is never written and
    /// is not judged.</para>
    /// <para><b>Silently ignored:</b> <see cref="DestLeft"/> and <see cref="DestTop"/>. The
    /// destination's own coordinates apply, and zero cannot be told from "not set", so no value of
    /// them is refused.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">The value is empty, longer than 127 characters or holds
    /// a character outside <c>A-Z a-z 0-9 . _ - :</c>.</exception>
    public string? DestName
    {
        get => _destName;
        init
        {
            if (value is not null)
                DestinationName.Validate(value, nameof(value));
            _destName = value;
        }
    }

    /// <summary>X coordinate of the destination viewport origin (PDF user-space).</summary>
    /// <remarks><b>Under a PDF/A-2 claim the save refuses a magnitude above 3.403 × 10^38</b> with
    /// <see cref="InvalidOperationException"/>, because ISO 19005-2, 6.1.13 allows no larger real
    /// and the file would not comply. <b>Do not pass</b> one without a claim. Not used when
    /// <see cref="DestName"/> or <see cref="Uri"/> is set.</remarks>
    public double DestLeft { get; init; }

    /// <summary>Y coordinate of the destination viewport origin (PDF user-space).</summary>
    /// <remarks><b>Under a PDF/A-2 claim the save refuses a magnitude above 3.403 × 10^38</b> with
    /// <see cref="InvalidOperationException"/>, because ISO 19005-2, 6.1.13 allows no larger real
    /// and the file would not comply. <b>Do not pass</b> one without a claim. Not used when
    /// <see cref="DestName"/> or <see cref="Uri"/> is set.</remarks>
    public double DestTop { get; init; }

    /// <summary>
    /// Annotation flags (ISO 32000-1 Table 165). Defaults to <see cref="PdfAnnotationFlags.Print"/>
    /// alone, which ISO 19005-2 §6.3.2 requires of every non-Popup annotation for PDF/A
    /// conformance. Override only for non-PDF/A output (e.g. a non-printing link).
    /// </summary>
    /// <remarks>
    /// <b>Under a PDF/A-2 claim the save refuses a value without <see cref="PdfAnnotationFlags.Print"/>, or with
    /// <see cref="PdfAnnotationFlags.Hidden"/>, <see cref="PdfAnnotationFlags.Invisible"/>,
    /// <see cref="PdfAnnotationFlags.ToggleNoView"/> or <see cref="PdfAnnotationFlags.NoView"/>,</b> with
    /// <see cref="InvalidOperationException"/>, because ISO 19005-2, 6.3.2 does not allow it and the file would not
    /// comply. Without that claim every value is written as given.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from <c>Save</c>, <c>SaveAsync</c> or
    /// <c>PrepareForSigning</c>, not from this property, under a PDF/A-2 claim, for a value named above on a link of
    /// one of the document's pages.</exception>
    public PdfAnnotationFlags Flags { get; init; } = PdfAnnotationFlags.Print;

    private string? _contents;

    /// <summary>
    /// The alternate description of the link, written as <c>/Contents</c> when non-null (ISO 32000-1, 12.5.2, Table 164). A
    /// reader that cannot show the link's text reads this instead.
    /// </summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate, and a value longer than 16,382 characters, are refused.</b> The <see langword="init"/> accessor
    /// throws <see cref="ArgumentException"/> (<c>ParamName</c> <c>value</c>) for a string that holds an unpaired surrogate, because a
    /// text string is written without one, and for one of more than 16,382 UTF-16 code units, whatever the conformance level: a text
    /// string written as UTF-16BE with its byte order mark takes 2 bytes plus 2 per code unit, and 16,383 units would exceed the
    /// 32,767 bytes ISO 19005-2, 6.1.13 allows a string in a PDF/A-2 file. This is the bound and the point of refusal of the
    /// page-label prefix (<c>AddPageLabelRange</c>). <see langword="null"/> means no description and is accepted, and an empty
    /// string is a valid text string and is accepted too.
    /// <para>ISO 14289-1, 7.18.5 requires a link under PDF/UA-1 to have a description in this entry. A link referenced through
    /// <see cref="PdfStructElem.AddLinkReference"/> with a null, empty or white-space value is refused by <c>Save</c>,
    /// <c>SaveAsync</c> and <c>PrepareForSigning</c> under <see cref="PdfConformance.PdfUA1"/>, before anything is written. Under
    /// that claim a link that no structure element references is refused too, with or without this entry, unless ISO
    /// 14289-1, 7.18.1 exempts it (<see cref="PdfDocument.Save(System.IO.Stream)"/>). Without the claim the entry is written
    /// when set, and a missing one is not refused.
    /// The accessor is <see langword="init"/>-only, so a link that was created without a description cannot be given
    /// one. Create the link again with <c>Contents</c> set, in a new document where the old one holds it.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">The value holds an unpaired surrogate, or is longer than 16,382 UTF-16 code
    /// units.</exception>
    public string? Contents
    {
        get => _contents;
        init
        {
            if (value is not null)
            {
                if (value.Length > PageLabelTable.MaxPrefixLength)
                    throw new ArgumentException(
                        $"The description is {value.Length} characters long, and a /Contents string is limited to {PageLabelTable.MaxPrefixLength}, " +
                        "which encode to 32,766 bytes (ISO 19005-2, 6.1.13 limits a string in a PDF/A-2 file to 32,767).",
                        nameof(value));
                for (var i = 0; i < value.Length; i++)
                {
                    if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                        i++;
                    else if (char.IsSurrogate(value[i]))
                        throw new ArgumentException($"The description holds an unpaired surrogate at index {i}.", nameof(value));
                }
            }

            _contents = value;
        }
    }

    /// <summary>
    /// The quadrilaterals that are clickable, eight numbers each, written as <c>/QuadPoints</c>;
    /// null writes none. Internal: Layout sets it for a tagged link that covers more than one
    /// (ISO 32000-1, 12.5.6.5).
    /// </summary>
    internal double[]? QuadPoints { get; init; }

    /// <summary>
    /// What the refusal of an untagged link under PDF/UA-1 says to do, for a link whose caller cannot reference it.
    /// Internal: Layout sets it. Null gives the Kernel's own advice.
    /// </summary>
    internal string? UntaggedRemedy { get; init; }

    /// <summary>Builds the annotation dictionary given the resolved destination page reference.</summary>
    internal PdfDictionary BuildDictionary(PdfIndirectReference? destPageRef)
    {
        var border = new PdfArray([new PdfInteger(0), new PdfInteger(0), new PdfInteger(0)]);

        var dict = new PdfDictionary()
            .Set(PdfName.Type, new PdfName("Annot"))
            .Set(PdfName.Subtype, new PdfName("Link"))
            .Set(new PdfName("Rect"), Rect.ToArray())
            .Set(new PdfName("Border"), border)
            // Emit the annotation flags (default /F 4 = Print). ISO 19005-2 §6.3.2 requires the Print
            // bit set and Hidden, Invisible, ToggleNoView and NoView clear on every non-Popup annotation;
            // a Link is exempt from the appearance-stream requirement but not the flag requirements
            // (verified against veraPDF). Under a PDF/A-2 claim the save refuses a link that breaks this
            // (PdfDocument.RefuseLinkFlags).
            .Set(new PdfName("F"), new PdfInteger((int)Flags));

        if (QuadPoints is { } quads)
            dict.Set(new PdfName("QuadPoints"), new PdfArray([.. quads.Select(v => (PdfObject)new PdfReal(v))]));

        if (Contents is not null)
            dict.Set(new PdfName("Contents"), PdfLiteralString.FromTextString(Contents));

        if (Uri is not null)
        {
            // /A << /S /URI /URI (url) >>
            // Percent-encode non-ASCII codepoints (U+0080+) as UTF-8 bytes so the URI
            // is representable as ASCII; avoids lossy Latin-1 '?' substitution.
            var action = new PdfDictionary()
                .Set(new PdfName("S"), new PdfName("URI"))
                .Set(new PdfName("URI"), new PdfLiteralString(
                    System.Text.Encoding.Latin1.GetBytes(PercentEncodeNonAscii(Uri))));
            dict.Set(new PdfName("A"), action);
        }
        else if (DestName is not null)
        {
            // /Dest (name): a byte string looked up in the /Dests name tree (Table 176), not an
            // /A GoTo action, because ISO 32000-1, 12.6.4.2 (NOTE) prefers a direct destination.
            dict.Set(new PdfName("Dest"), new PdfLiteralString(DestinationName.Encode(DestName)));
        }
        else if (destPageRef is not null)
        {
            // /Dest [pageRef /XYZ left top null]
            var dest = new PdfArray([
                destPageRef,
                new PdfName("XYZ"),
                new PdfReal(DestLeft),
                new PdfReal(DestTop),
                PdfNull.Instance,
            ]);
            dict.Set(new PdfName("Dest"), dest);
        }

        return dict;
    }

    /// <summary>
    /// Percent-encodes non-ASCII codepoints (U+0080 and above) as their UTF-8 byte sequence,
    /// producing a string that is representable in ASCII (and therefore in Latin-1).
    /// ASCII characters are passed through unchanged.
    /// </summary>
    internal static string PercentEncodeNonAscii(string uri)
    {
        var sb = new System.Text.StringBuilder(uri.Length);
        Span<byte> utf8 = stackalloc byte[4]; // max UTF-8 length of a single scalar value
        // Enumerate Unicode scalar values (runes), not UTF-16 code units, so that a
        // codepoint above the BMP (a surrogate pair, e.g. an emoji) is encoded as its
        // full multi-byte UTF-8 sequence rather than two replacement characters.
        foreach (var rune in uri.AsSpan().EnumerateRunes())
        {
            if (rune.IsAscii)
            {
                sb.Append((char)rune.Value);
            }
            else
            {
                var n = rune.EncodeToUtf8(utf8);
                for (var i = 0; i < n; i++)
                    sb.Append('%').Append(utf8[i].ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
            }
        }
        return sb.ToString();
    }

    // The length of what PercentEncodeNonAscii returns, without making it.
    internal static long PercentEncodedLength(string uri)
    {
        long length = 0;
        foreach (var rune in uri.AsSpan().EnumerateRunes())
            length += rune.IsAscii ? 1 : 3L * rune.Utf8SequenceLength;
        return length;
    }
}
