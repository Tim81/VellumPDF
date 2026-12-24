// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Document;

/// <summary>Document information dictionary (ISO 32000-2 §14.3.3).</summary>
public sealed class PdfDocumentInfo
{
    /// <summary>The document's title (<c>/Title</c>).</summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD.</b> The value
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1; one byte a character where <c>Save</c> says so), which an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. A language escape (U+001B, a
    /// language code of two ASCII letters, an optional country code of two, U+001B; ISO 32000-1, 7.9.2.2)
    /// is kept in the Info entry and left out of the XMP packet whole. In a C# string the two letters of
    /// a code share one character, a byte each: English is <c>"\u001B\u656E\u001B"</c> and American English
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
    /// written there as given. A title of only a language escape or control codes, of which XML can carry
    /// nothing, is written there as an empty <c>dc:title</c>. See <see cref="PdfDocument.Conformance"/>.</para>
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for a value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="PdfDocument.Save(System.IO.Stream)"/>.</exception>
    public string? Title { get; set; }

    /// <summary>The name of the person who created the document (<c>/Author</c>).</summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD.</b> The value
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1; one byte a character where <c>Save</c> says so), which an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. A language escape (U+001B, a
    /// language code of two ASCII letters, an optional country code of two, U+001B; ISO 32000-1, 7.9.2.2)
    /// is kept in the Info entry and left out of the XMP packet whole. In a C# string the two letters of
    /// a code share one character, a byte each: English is <c>"\u001B\u656E\u001B"</c> and American English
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
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for a value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="PdfDocument.Save(System.IO.Stream)"/>.</exception>
    public string? Author { get; set; }

    /// <summary>The subject of the document (<c>/Subject</c>).</summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD.</b> The value
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1; one byte a character where <c>Save</c> says so), which an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. A language escape (U+001B, a
    /// language code of two ASCII letters, an optional country code of two, U+001B; ISO 32000-1, 7.9.2.2)
    /// is kept in the Info entry and left out of the XMP packet whole. In a C# string the two letters of
    /// a code share one character, a byte each: English is <c>"\u001B\u656E\u001B"</c> and American English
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
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for a value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="PdfDocument.Save(System.IO.Stream)"/>.</exception>
    public string? Subject { get; set; }

    /// <summary>Keywords associated with the document (<c>/Keywords</c>).</summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD.</b> The value
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1; one byte a character where <c>Save</c> says so), which an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. A language escape (U+001B, a
    /// language code of two ASCII letters, an optional country code of two, U+001B; ISO 32000-1, 7.9.2.2)
    /// is kept in the Info entry and left out of the XMP packet whole. In a C# string the two letters of
    /// a code share one character, a byte each: English is <c>"\u001B\u656E\u001B"</c> and American English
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
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for a value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="PdfDocument.Save(System.IO.Stream)"/>.</exception>
    public string? Keywords { get; set; }

    /// <summary>The application that created the original document (<c>/Creator</c>).</summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD.</b> The value
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1; one byte a character where <c>Save</c> says so), which an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. A language escape (U+001B, a
    /// language code of two ASCII letters, an optional country code of two, U+001B; ISO 32000-1, 7.9.2.2)
    /// is kept in the Info entry and left out of the XMP packet whole. In a C# string the two letters of
    /// a code share one character, a byte each: English is <c>"\u001B\u656E\u001B"</c> and American English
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
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for a value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="PdfDocument.Save(System.IO.Stream)"/>.</exception>
    public string? Creator { get; set; }

    /// <summary>The application that produced the PDF (<c>/Producer</c>).</summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD.</b> The value
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1; one byte a character where <c>Save</c> says so), which an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. A language escape (U+001B, a
    /// language code of two ASCII letters, an optional country code of two, U+001B; ISO 32000-1, 7.9.2.2)
    /// is kept in the Info entry and left out of the XMP packet whole. In a C# string the two letters of
    /// a code share one character, a byte each: English is <c>"\u001B\u656E\u001B"</c> and American English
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
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for a value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="PdfDocument.Save(System.IO.Stream)"/>.</exception>
    public string? Producer { get; set; }

    // The six entries with the text the save writes under the claim, null where the property is. The limit check and
    // the dictionary both take them from here, so that what is measured is what is written.
    internal IEnumerable<(string Name, string? Text)> WrittenTexts(PdfConformance conformance)
    {
        // ISO 19005-2, 6.6.3 asks a writer to keep these entries consistent with the XMP, which cannot
        // carry every character. ISO 32000-1, 14.3.3 has no such rule and ISO 32000-2, 14.3.4 asks equivalence of
        // the two dates only, so without a PDF/A claim the text is written as given. A language escape stays
        // here: its U+001B has no one-byte form, so such a value is written as UTF-16BE.
        var xmlTextOnly = PdfALimits.Applies(conformance);
        yield return ("Title", Text(Title));
        yield return ("Author", Text(Author));
        yield return ("Subject", Text(Subject));
        yield return ("Keywords", Text(Keywords));
        yield return ("Creator", Text(Creator));
        yield return ("Producer", Text(Producer));

        string? Text(string? value) => xmlTextOnly && value is not null
            ? XmpMetadataWriter.XmlText(value, keepLanguageEscapes: true)
            : value;
    }

    internal PdfDictionary BuildDictionary(PdfConformance conformance)
    {
        var limitApplies = PdfALimits.Applies(conformance);
        var d = new PdfDictionary();
        foreach (var (name, text) in WrittenTexts(conformance))
            SetIfPresent(d, name, text, limitApplies);
        return d;
    }

    private static void SetIfPresent(PdfDictionary d, string key, string? value, bool limitApplies)
    {
        if (value is not null)
            d.Set(new PdfName(key), PdfLiteralString.FromUnicodeWithin(value, limitApplies));
    }
}
