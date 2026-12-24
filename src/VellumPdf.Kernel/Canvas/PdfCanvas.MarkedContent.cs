// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Core;
using VellumPdf.Document;

namespace VellumPdf.Canvas;

// Marked-content sequences with a property list (ISO 32000-2, 14.6.2). Each value written here is a direct
// object, so the list goes inline and no /Properties resource is needed.
public sealed partial class PdfCanvas
{
    private readonly MarkedContentStack _sequences = new();

    // Set by m and re, which begin a path object (ISO 32000-2, 8.2), and cleared by the operators that end one.
    private bool _pathBegun;

    private PropertyListExtremes _extremes;

    internal MarkedContentStack Sequences => _sequences;

    /// <summary>
    /// Opens a marked-content sequence with an MCID and, if given, a language and replacement text, and returns the
    /// MCID. Emits <c>/tag &lt;&lt;/MCID n /Lang (…) /ActualText (…)&gt;&gt; BDC</c>. Close it with
    /// <see cref="EndMarkedContent"/>.
    /// </summary>
    /// <remarks>
    /// <b>Refused, with nothing written and no MCID used:</b> a null <paramref name="tag"/>
    /// (<see cref="ArgumentNullException"/>: a null has no name to write); a tag holding U+0000 or a character above
    /// U+00FF, a <paramref name="lang"/> that is not a well-formed language tag of RFC 5646, and an
    /// <paramref name="actualText"/> holding U+001B or an unpaired surrogate (<see cref="ArgumentException"/>); a
    /// call inside a path, which <see cref="MoveTo"/> or <see cref="Rectangle"/> starts, or while a sequence with an
    /// MCID is open (<see cref="InvalidOperationException"/>, ISO 32000-2, 14.6 and 14.7.5.1.1). Under PDF/A-2 the
    /// save refuses a tag over 127 bytes and a <c>Lang</c> or <c>ActualText</c> string over 32,767 bytes
    /// (<see cref="ArgumentException"/>, ISO 19005-2, 6.1.13).
    /// <para>U+001B is refused because ISO 32000-2, 7.9.2.2 reads it as the start of a language escape.
    /// <paramref name="lang"/> is checked for syntax only; no subtag is looked up in a registry. An empty
    /// string is written as <c>()</c>. A null <paramref name="lang"/> or <paramref name="actualText"/> writes no
    /// entry, and with both null the bytes are those of <see cref="BeginMarkedContent(string)"/>.
    /// <paramref name="actualText"/> made of U+0020 to U+007E is written as it stands, any other as UTF-16BE.</para>
    /// <para><b>Do not pass</b> <paramref name="lang"/> or <paramref name="actualText"/> with a tag other than
    /// <c>Span</c> and expect it to be used: ISO 32000-2, 14.9.2 and 14.9.4 define both for a sequence with a
    /// <c>Span</c> tag, so set <see cref="PdfStructElem.Language"/> on the structure element, or put either in a
    /// <see cref="BeginSpanMarkedContent"/> sequence.
    /// <b>Do not</b> open the sequence inside an artifact in a PDF/UA-1 document: real content is tagged and
    /// artifacts are not (ISO 14289-1, 7.1). <b>Do not pass</b> an empty <paramref name="lang"/> under a PDF/UA-1
    /// claim: veraPDF fails the file (rule 7.2-29). <b>Do not pass</b> the tag <c>Artifact</c> in a PDF/UA-1
    /// document.
    /// <b>Do not pass</b> a tag over 127 bytes or a string over 32,767 bytes: without a PDF/A claim both are written.
    /// <b>Do not</b> close the sequence inside a path or across <see cref="EndText"/>, or leave it open at
    /// <see cref="Finish"/>: none of these is refused.</para>
    /// <para><b>The number belongs to this canvas.</b> Every <see cref="PdfCanvas"/> counts from 0, and the page
    /// holds the content of the canvas finished last only. A page drawn again on a new canvas, with the same
    /// sequences in the same order, gets the same numbers. <b>Do not</b> register elements from the numbers of two
    /// canvases of one page; see <see cref="BeginMarkedContent(string)"/>.</para>
    /// </remarks>
    /// <param name="tag">The tag, which should be the structure type of the element that takes the MCID.</param>
    /// <param name="lang">The language identifier of the sequence, or null.</param>
    /// <param name="actualText">The text the sequence stands for, or null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// An argument is one of those above; <c>ParamName</c> is its name. The later save throws it too, for the two
    /// PDF/A-2 limits.
    /// </exception>
    /// <exception cref="InvalidOperationException">A path is open, or a sequence with an MCID is open.</exception>
    public int BeginMarkedContent(string tag, string? lang = null, string? actualText = null)
    {
        ArgumentNullException.ThrowIfNull(tag);
        NameRules.RefuseNull(tag, nameof(tag));
        if (tag.AsSpan().ContainsAnyExceptInRange('\0', (char)0xFF))
        {
            throw new ArgumentException(
                $"The tag '{NameRules.Quote(tag)}' holds a character above U+00FF, which would be written as another " +
                "character.", nameof(tag));
        }

        var langBytes = EncodeLang(lang);
        var textBytes = EncodeActualText(actualText);
        RefuseOpenPath();
        if (_sequences.OpenContentItems > 0)
        {
            throw new InvalidOperationException(
                "A marked-content sequence with an MCID is open, and one cannot hold another (ISO 32000-2, " +
                "14.7.5.1.1). Close it with EndMarkedContent first.");
        }

        var mcid = _mcidCounter;
        var op = new MemoryStream();
        WriteEscapedName(op, tag);
        op.Write(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $" <</MCID {mcid}")));
        WriteEntries(op, langBytes, textBytes, separate: true);
        op.Write(">> BDC\n"u8);
        WriteSequence(op, contentItem: true);
        _mcidCounter++;

        if (_longestTag is null || tag.Length > _longestTag.Length)
            _longestTag = tag;
        Record(lang, langBytes, textBytes);
        return mcid;
    }

    /// <summary>
    /// Opens a <c>Span</c> marked-content sequence that states a language, replacement text or both, and has no MCID.
    /// Emits <c>/Span &lt;&lt;/Lang (…) /ActualText (…)&gt;&gt; BDC</c>. Close it with <see cref="EndMarkedContent"/>.
    /// </summary>
    /// <remarks>
    /// <b>Refused, with nothing written:</b> both arguments null, a <paramref name="lang"/> that is not a well-formed
    /// language tag of RFC 5646, and an <paramref name="actualText"/> holding U+001B or an unpaired surrogate
    /// (<see cref="ArgumentException"/>; a null has no text to write); a call inside a path, which
    /// <see cref="MoveTo"/> or <see cref="Rectangle"/> starts (<see cref="InvalidOperationException"/>, ISO 32000-2,
    /// 14.6). Under PDF/A-2 the save refuses a string over 32,767 bytes (<see cref="ArgumentException"/>, ISO
    /// 19005-2, 6.1.13).
    /// <para>The sequence may be inside one that has an MCID. The values are checked and written as
    /// <see cref="BeginMarkedContent(string, string?, string?)"/> writes them.</para>
    /// <para><b>Do not pass</b> an empty <paramref name="lang"/> under a PDF/UA-1 claim: veraPDF fails the file
    /// (rule 7.2-29). <b>Do not pass</b> a string over 32,767 bytes: without a PDF/A claim it is written.
    /// <b>Do not</b> close the sequence inside a path or across <see cref="EndText"/>, or leave it open at
    /// <see cref="Finish"/>: none of these is refused.</para>
    /// </remarks>
    /// <param name="lang">The language identifier of the sequence, or null.</param>
    /// <param name="actualText">The text the sequence stands for, or null.</param>
    /// <exception cref="ArgumentException">
    /// Both are null (<c>ParamName</c> <c>lang</c>), or one is refused as above. The later save throws it too, for
    /// the PDF/A-2 limit.
    /// </exception>
    /// <exception cref="InvalidOperationException">A path is open.</exception>
    public PdfCanvas BeginSpanMarkedContent(string? lang = null, string? actualText = null)
    {
        if (lang is null && actualText is null)
        {
            throw new ArgumentException(
                "A Span sequence without an MCID needs lang, actualText or both.", nameof(lang));
        }

        var langBytes = EncodeLang(lang);
        var textBytes = EncodeActualText(actualText);
        RefuseOpenPath();

        var op = new MemoryStream();
        op.Write("/Span <<"u8);
        WriteEntries(op, langBytes, textBytes, separate: false);
        op.Write(">> BDC\n"u8);
        WriteSequence(op, contentItem: false);
        Record(lang, langBytes, textBytes);
        return this;
    }

    /// <summary>
    /// Opens an <c>/Artifact</c> marked-content sequence with a property list (ISO 32000-2, 14.8.2.2.2). Emits
    /// <c>/Artifact &lt;&lt;/Type … /Subtype … /BBox […] /Attached […]&gt;&gt; BDC</c>, or <c>/Artifact BMC</c> when
    /// every argument is null or <see cref="PdfPageEdges.None"/>. Close it with <see cref="EndMarkedContent"/>.
    /// </summary>
    /// <remarks>
    /// <b>Refused, with nothing written:</b> an undefined enumeration value or edge bit
    /// (<see cref="ArgumentOutOfRangeException"/>); <paramref name="subtype"/> or <paramref name="attached"/> with a
    /// <paramref name="type"/> other than <see cref="PdfArtifactType.Pagination"/>,
    /// <see cref="PdfArtifactType.Background"/> without <paramref name="bbox"/>, and a box with a number that is
    /// <c>NaN</c> or infinite or whose right is left of its left, or top below its bottom, as written
    /// (<see cref="ArgumentException"/>); a call inside a path, which <see cref="MoveTo"/> or
    /// <see cref="Rectangle"/> starts (<see cref="InvalidOperationException"/>, ISO 32000-2, 14.6). Under PDF/A-2
    /// the save refuses a box number whose magnitude, as written, exceeds 3.403 × 10^38
    /// (<see cref="ArgumentException"/>, ISO 19005-2, 6.1.13).
    /// <para>A <c>Subtype</c> should appear only on a pagination artifact. <c>Attached</c> is also allowed on a
    /// full-page background, which this member does not check for, so it takes edges on pagination only. ISO
    /// 32000-1, Table 330 requires a background's box, so this member asks for one.</para>
    /// <para>A box number is written to at most five decimal places, and one that rounds to zero as <c>0</c>. The
    /// edges are written in the order Top, Bottom, Left, Right.</para>
    /// <para><b>Do not pass</b> a box outside the page's crop box, edges the box does not touch, or
    /// <see cref="PdfPageEdges"/> for edges other than the crop box's: none is checked. <b>Do not pass</b> a box
    /// number of magnitude above 3.403 × 10^38: without a PDF/A claim it is written. <b>Do not</b> open the
    /// sequence inside one with an MCID in a PDF/UA-1 document: what it holds would be inside tagged content, and
    /// an artifact is not tagged (ISO 14289-1, 7.1). <b>Do not</b> close the sequence inside a
    /// path or across <see cref="EndText"/>, or leave it open at <see cref="Finish"/>: none of these is
    /// refused.</para>
    /// </remarks>
    /// <param name="type">The artifact type, or null for none.</param>
    /// <param name="subtype">The subtype of a pagination artifact, or null.</param>
    /// <param name="bbox">The artifact's bounding box in default user space, or null.</param>
    /// <param name="attached">The page edges a pagination artifact is attached to.</param>
    /// <exception cref="ArgumentOutOfRangeException">An enumeration value or edge bit is undefined.</exception>
    /// <exception cref="ArgumentException">
    /// An argument is refused as above; <c>ParamName</c> is its name. The later save throws it too, for the PDF/A-2
    /// limit.
    /// </exception>
    /// <exception cref="InvalidOperationException">A path is open.</exception>
    public PdfCanvas BeginArtifactMarkedContent(PdfArtifactType? type, PdfArtifactSubtype? subtype = null,
        PdfRectangle? bbox = null, PdfPageEdges attached = PdfPageEdges.None)
    {
        if (type is < PdfArtifactType.Pagination or > PdfArtifactType.Background)
            throw new ArgumentOutOfRangeException(nameof(type), type, "Not an artifact type.");

        if (subtype is { } kind)
        {
            if (kind is < PdfArtifactSubtype.Header or > PdfArtifactSubtype.Watermark)
                throw new ArgumentOutOfRangeException(nameof(subtype), subtype, "Not an artifact subtype.");
            if (type != PdfArtifactType.Pagination)
                throw new ArgumentException("A subtype goes with a Pagination artifact only.", nameof(subtype));
        }

        string? box = null;
        var magnitude = 0.0;
        if (bbox is not null)
        {
            var llx = BoxNumber(bbox.LlX, "llx");
            var lly = BoxNumber(bbox.LlY, "lly");
            var urx = BoxNumber(bbox.UrX, "urx");
            var ury = BoxNumber(bbox.UrY, "ury");
            if (urx.Value < llx.Value)
                throw new ArgumentException("The box's urx is less than its llx, as written.", nameof(bbox));
            if (ury.Value < lly.Value)
                throw new ArgumentException("The box's ury is less than its lly, as written.", nameof(bbox));
            box = $"[{llx.Token} {lly.Token} {urx.Token} {ury.Token}]";
            magnitude = Math.Max(
                Math.Max(Math.Abs(llx.Value), Math.Abs(lly.Value)),
                Math.Max(Math.Abs(urx.Value), Math.Abs(ury.Value)));
        }
        else if (type == PdfArtifactType.Background)
        {
            throw new ArgumentException("A Background artifact needs a box.", nameof(bbox));
        }

        const PdfPageEdges every = PdfPageEdges.Top | PdfPageEdges.Bottom | PdfPageEdges.Left | PdfPageEdges.Right;
        if ((attached & ~every) != 0)
            throw new ArgumentOutOfRangeException(nameof(attached), attached, "Not a set of page edges.");
        if (attached != PdfPageEdges.None && type != PdfArtifactType.Pagination)
            throw new ArgumentException("Attached edges go with a Pagination artifact only.", nameof(attached));

        RefuseOpenPath();

        var entries = new List<string>(4);
        if (type is { } t)
            entries.Add($"/Type /{t}");
        if (subtype is { } s)
            entries.Add($"/Subtype /{s}");
        if (box is not null)
            entries.Add($"/BBox {box}");
        if (attached != PdfPageEdges.None)
        {
            var edges = new[] { PdfPageEdges.Top, PdfPageEdges.Bottom, PdfPageEdges.Left, PdfPageEdges.Right }
                .Where(e => attached.HasFlag(e))
                .Select(e => $"/{e}");
            entries.Add($"/Attached [{string.Join(' ', edges)}]");
        }

        var op = new MemoryStream();
        op.Write(Encoding.ASCII.GetBytes(entries.Count == 0
            ? "/Artifact BMC\n"
            : $"/Artifact <<{string.Join(' ', entries)}>> BDC\n"));
        WriteSequence(op, contentItem: false);
        if (magnitude > _extremes.BBoxMagnitude)
            _extremes = _extremes with { BBoxMagnitude = magnitude };
        return this;
    }

    // The artifact of a running band in a PDF/UA-1 file (ISO 14289-1, 7.8). Unlike the public member it does not
    // refuse an open path: a caller's renderer may leave one open when the page's bands are drawn, and that save
    // succeeds today.
    internal PdfCanvas BeginPaginationArtifact(PdfArtifactSubtype subtype)
    {
        var op = new MemoryStream();
        op.Write(Encoding.ASCII.GetBytes($"/Artifact <</Type /Pagination /Subtype /{subtype}>> BDC\n"));
        WriteSequence(op, contentItem: false);
        return this;
    }

    // The token written for a box number, and the number a reader takes from it.
    private static (string Token, double Value) BoxNumber(double number, string coordinate)
    {
        if (!double.IsFinite(number))
        {
            throw new ArgumentException(
                $"The box's {coordinate} is {number.ToString(CultureInfo.InvariantCulture)}, which is not a PDF number.",
                "bbox");
        }

        var token = N(number);
        var value = double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
        return (value == 0 ? "0" : token, value);
    }

    private static byte[]? EncodeLang(string? lang)
    {
        if (lang is null)
            return null;
        if (lang.Length != 0 && !Rfc5646.IsWellFormed(lang))
        {
            throw new ArgumentException(
                $"'{NameRules.Quote(lang)}' is not a well-formed language tag (RFC 5646, section 2.1).", nameof(lang));
        }

        return Encoding.ASCII.GetBytes(lang);
    }

    private static byte[]? EncodeActualText(string? actualText)
    {
        if (actualText is null)
            return null;
        for (var i = 0; i < actualText.Length; i++)
        {
            var c = actualText[i];
            // In a UTF-16BE text string, U+001B starts a language escape (ISO 32000-2, 7.9.2.2.2).
            if (c == 0x1B)
                throw new ArgumentException($"actualText holds U+001B at index {i}.", nameof(actualText));
            if (char.IsHighSurrogate(c) && i + 1 < actualText.Length && char.IsLowSurrogate(actualText[i + 1]))
                i++;
            else if (char.IsSurrogate(c))
                throw new ArgumentException($"actualText holds an unpaired surrogate at index {i}.", nameof(actualText));
        }

        return PdfLiteralString.FromAsciiOrUnicode(actualText).Bytes.ToArray();
    }

    private void RefuseOpenPath()
    {
        if (_pathBegun)
        {
            throw new InvalidOperationException(
                "A marked-content sequence cannot begin inside a path (ISO 32000-2, 14.6). Paint or end the path first.");
        }
    }

    private static void WriteEntries(MemoryStream op, byte[]? lang, byte[]? actualText, bool separate)
    {
        if (lang is not null)
        {
            op.Write(separate ? " /Lang "u8 : "/Lang "u8);
            WritePdfString(op, lang);
            separate = true;
        }

        if (actualText is not null)
        {
            op.Write(separate ? " /ActualText "u8 : "/ActualText "u8);
            WritePdfString(op, actualText);
        }
    }

    // One write, so a failure while the operator is built leaves the stream as it was.
    private void WriteSequence(MemoryStream op, bool contentItem)
    {
        _sequences.Reserve();
        _ops.Write(op.GetBuffer(), 0, (int)op.Length);
        _sequences.Push(contentItem);
    }

    private void Record(string? lang, byte[]? langBytes, byte[]? textBytes)
    {
        if (langBytes is not null && langBytes.Length > _extremes.StringBytes)
        {
            _extremes = _extremes with
            {
                StringBytes = langBytes.Length,
                StringParameter = "lang",
                StringPreview = NameRules.Quote(lang!),
            };
        }

        if (textBytes is not null && textBytes.Length > _extremes.StringBytes)
        {
            _extremes = _extremes with
            {
                StringBytes = textBytes.Length,
                StringParameter = "actualText",
                StringPreview = null,
            };
        }
    }
}
