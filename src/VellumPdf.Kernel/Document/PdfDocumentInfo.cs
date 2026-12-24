// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Document;

/// <summary>Document information dictionary (ISO 32000-2 §14.3.3).</summary>
public sealed class PdfDocumentInfo
{
    /// <summary>The document's title (<c>/Title</c>).</summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD, and this member refuses nothing.</b> The value
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1), which an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. A language escape (U+001B, a
    /// language code of two ASCII bytes, an optional country code of two, U+001B; ISO 32000-1, 7.9.2.2)
    /// is kept in the Info entry and left out of the XMP packet whole. In a C# string each code is one
    /// character: English is <c>"\u001B\u656E\u001B"</c> and American English
    /// <c>"\u001B\u656E\u5553\u001B"</c>. <c>"\u001Ben\u001B"</c>, one character a letter, is not such
    /// an escape: each U+001B in it is a control code like any other, and the two letters are text.
    /// The XMP packet also leaves out U+FFFE, U+FFFF and the control codes XML 1.0 does not allow
    /// (U+0000 to U+0008, U+000B, U+000C, U+000E to U+001F; fifth edition, 2.2). Under a PDF/A claim
    /// the Info entry leaves those out too, so that the two hold the same text (ISO 19005-2, 6.6.3);
    /// without one the Info entry keeps them. A value that is not empty and has none of those characters, no language escape
    /// and no lone surrogate is written to the Info entry as passed, and reads back from the XMP packet
    /// as passed, a carriage return included.
    /// <para><b>Do not pass</b> a lone surrogate, U+FFFE, U+FFFF or such a control code, the U+001B of a
    /// language escape apart. The first is substituted and the others are left out, of the XMP packet
    /// always and of the Info entry under a PDF/A claim; version 3.0 will refuse them.</para>
    /// <para>A null or empty title leaves <c>dc:title</c> out of the XMP packet, which ISO 14289-1,
    /// 7.1 requires under <see cref="PdfConformance.PdfUA1"/>. A title of only white space is
    /// written there as given. See <see cref="PdfDocument.Conformance"/>.</para>
    /// </remarks>
    public string? Title { get; set; }

    /// <summary>The name of the person who created the document (<c>/Author</c>).</summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD, and this member refuses nothing.</b> The value
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1), which an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. A language escape (U+001B, a
    /// language code of two ASCII bytes, an optional country code of two, U+001B; ISO 32000-1, 7.9.2.2)
    /// is kept in the Info entry and left out of the XMP packet whole. In a C# string each code is one
    /// character: English is <c>"\u001B\u656E\u001B"</c> and American English
    /// <c>"\u001B\u656E\u5553\u001B"</c>. <c>"\u001Ben\u001B"</c>, one character a letter, is not such
    /// an escape: each U+001B in it is a control code like any other, and the two letters are text.
    /// The XMP packet also leaves out U+FFFE, U+FFFF and the control codes XML 1.0 does not allow
    /// (U+0000 to U+0008, U+000B, U+000C, U+000E to U+001F; fifth edition, 2.2). Under a PDF/A claim
    /// the Info entry leaves those out too, so that the two hold the same text (ISO 19005-2, 6.6.3);
    /// without one the Info entry keeps them. A value that is not empty and has none of those characters, no language escape
    /// and no lone surrogate is written to the Info entry as passed, and reads back from the XMP packet
    /// as passed, a carriage return included.
    /// <para><b>Do not pass</b> a lone surrogate, U+FFFE, U+FFFF or such a control code, the U+001B of a
    /// language escape apart. The first is substituted and the others are left out, of the XMP packet
    /// always and of the Info entry under a PDF/A claim; version 3.0 will refuse them.</para>
    /// </remarks>
    public string? Author { get; set; }

    /// <summary>The subject of the document (<c>/Subject</c>).</summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD, and this member refuses nothing.</b> The value
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1), which an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. A language escape (U+001B, a
    /// language code of two ASCII bytes, an optional country code of two, U+001B; ISO 32000-1, 7.9.2.2)
    /// is kept in the Info entry and left out of the XMP packet whole. In a C# string each code is one
    /// character: English is <c>"\u001B\u656E\u001B"</c> and American English
    /// <c>"\u001B\u656E\u5553\u001B"</c>. <c>"\u001Ben\u001B"</c>, one character a letter, is not such
    /// an escape: each U+001B in it is a control code like any other, and the two letters are text.
    /// The XMP packet also leaves out U+FFFE, U+FFFF and the control codes XML 1.0 does not allow
    /// (U+0000 to U+0008, U+000B, U+000C, U+000E to U+001F; fifth edition, 2.2). Under a PDF/A claim
    /// the Info entry leaves those out too, so that the two hold the same text (ISO 19005-2, 6.6.3);
    /// without one the Info entry keeps them. A value that is not empty and has none of those characters, no language escape
    /// and no lone surrogate is written to the Info entry as passed, and reads back from the XMP packet
    /// as passed, a carriage return included.
    /// <para><b>Do not pass</b> a lone surrogate, U+FFFE, U+FFFF or such a control code, the U+001B of a
    /// language escape apart. The first is substituted and the others are left out, of the XMP packet
    /// always and of the Info entry under a PDF/A claim; version 3.0 will refuse them.</para>
    /// <para>A subject that is not null or empty is written to the XMP packet as <c>dc:description</c>
    /// with <c>xml:lang="x-default"</c>, which names no language, so under
    /// <see cref="PdfConformance.PdfUA1"/> a file with a subject and no catalog <c>/Lang</c> fails
    /// veraPDF's rule 7.2-33. The Layout package's <c>Document</c> reports that case. See
    /// <see cref="PdfDocument.Language"/>.</para>
    /// </remarks>
    public string? Subject { get; set; }

    /// <summary>Keywords associated with the document (<c>/Keywords</c>).</summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD, and this member refuses nothing.</b> The value
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1), which an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. A language escape (U+001B, a
    /// language code of two ASCII bytes, an optional country code of two, U+001B; ISO 32000-1, 7.9.2.2)
    /// is kept in the Info entry and left out of the XMP packet whole. In a C# string each code is one
    /// character: English is <c>"\u001B\u656E\u001B"</c> and American English
    /// <c>"\u001B\u656E\u5553\u001B"</c>. <c>"\u001Ben\u001B"</c>, one character a letter, is not such
    /// an escape: each U+001B in it is a control code like any other, and the two letters are text.
    /// The XMP packet also leaves out U+FFFE, U+FFFF and the control codes XML 1.0 does not allow
    /// (U+0000 to U+0008, U+000B, U+000C, U+000E to U+001F; fifth edition, 2.2). Under a PDF/A claim
    /// the Info entry leaves those out too, so that the two hold the same text (ISO 19005-2, 6.6.3);
    /// without one the Info entry keeps them. A value that is not empty and has none of those characters, no language escape
    /// and no lone surrogate is written to the Info entry as passed, and reads back from the XMP packet
    /// as passed, a carriage return included.
    /// <para><b>Do not pass</b> a lone surrogate, U+FFFE, U+FFFF or such a control code, the U+001B of a
    /// language escape apart. The first is substituted and the others are left out, of the XMP packet
    /// always and of the Info entry under a PDF/A claim; version 3.0 will refuse them.</para>
    /// </remarks>
    public string? Keywords { get; set; }

    /// <summary>The application that created the original document (<c>/Creator</c>).</summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD, and this member refuses nothing.</b> The value
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1), which an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. A language escape (U+001B, a
    /// language code of two ASCII bytes, an optional country code of two, U+001B; ISO 32000-1, 7.9.2.2)
    /// is kept in the Info entry and left out of the XMP packet whole. In a C# string each code is one
    /// character: English is <c>"\u001B\u656E\u001B"</c> and American English
    /// <c>"\u001B\u656E\u5553\u001B"</c>. <c>"\u001Ben\u001B"</c>, one character a letter, is not such
    /// an escape: each U+001B in it is a control code like any other, and the two letters are text.
    /// The XMP packet also leaves out U+FFFE, U+FFFF and the control codes XML 1.0 does not allow
    /// (U+0000 to U+0008, U+000B, U+000C, U+000E to U+001F; fifth edition, 2.2). Under a PDF/A claim
    /// the Info entry leaves those out too, so that the two hold the same text (ISO 19005-2, 6.6.3);
    /// without one the Info entry keeps them. A value that is not empty and has none of those characters, no language escape
    /// and no lone surrogate is written to the Info entry as passed, and reads back from the XMP packet
    /// as passed, a carriage return included.
    /// <para><b>Do not pass</b> a lone surrogate, U+FFFE, U+FFFF or such a control code, the U+001B of a
    /// language escape apart. The first is substituted and the others are left out, of the XMP packet
    /// always and of the Info entry under a PDF/A claim; version 3.0 will refuse them.</para>
    /// </remarks>
    public string? Creator { get; set; }

    /// <summary>The application that produced the PDF (<c>/Producer</c>).</summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD, and this member refuses nothing.</b> The value
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1), which an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. A language escape (U+001B, a
    /// language code of two ASCII bytes, an optional country code of two, U+001B; ISO 32000-1, 7.9.2.2)
    /// is kept in the Info entry and left out of the XMP packet whole. In a C# string each code is one
    /// character: English is <c>"\u001B\u656E\u001B"</c> and American English
    /// <c>"\u001B\u656E\u5553\u001B"</c>. <c>"\u001Ben\u001B"</c>, one character a letter, is not such
    /// an escape: each U+001B in it is a control code like any other, and the two letters are text.
    /// The XMP packet also leaves out U+FFFE, U+FFFF and the control codes XML 1.0 does not allow
    /// (U+0000 to U+0008, U+000B, U+000C, U+000E to U+001F; fifth edition, 2.2). Under a PDF/A claim
    /// the Info entry leaves those out too, so that the two hold the same text (ISO 19005-2, 6.6.3);
    /// without one the Info entry keeps them. A value that is not empty and has none of those characters, no language escape
    /// and no lone surrogate is written to the Info entry as passed, and reads back from the XMP packet
    /// as passed, a carriage return included.
    /// <para><b>Do not pass</b> a lone surrogate, U+FFFE, U+FFFF or such a control code, the U+001B of a
    /// language escape apart. The first is substituted and the others are left out, of the XMP packet
    /// always and of the Info entry under a PDF/A claim; version 3.0 will refuse them.</para>
    /// </remarks>
    public string? Producer { get; set; }

    internal PdfDictionary BuildDictionary(PdfConformance conformance)
    {
        // ISO 19005-2, 6.6.3 asks a writer to keep these entries consistent with the XMP, which cannot
        // carry every character. ISO 32000-1, 14.3.3 has no such rule and ISO 32000-2, 14.3.4 asks equivalence of
        // the two dates only, so without a PDF/A claim the text is written as given. These entries are
        // UTF-16BE, where a language escape stays what it is.
        var xmlTextOnly = conformance is PdfConformance.PdfA2a or PdfConformance.PdfA2b or PdfConformance.PdfA2u;
        var d = new PdfDictionary();
        SetIfPresent(d, "Title", Text(Title));
        SetIfPresent(d, "Author", Text(Author));
        SetIfPresent(d, "Subject", Text(Subject));
        SetIfPresent(d, "Keywords", Text(Keywords));
        SetIfPresent(d, "Creator", Text(Creator));
        SetIfPresent(d, "Producer", Text(Producer));
        return d;

        string? Text(string? value) => xmlTextOnly && value is not null
            ? XmpMetadataWriter.XmlText(value, keepLanguageEscapes: true)
            : value;
    }

    private static void SetIfPresent(PdfDictionary d, string key, string? value)
    {
        if (value is not null)
            d.Set(new PdfName(key), PdfLiteralString.FromUnicode(value));
    }
}
