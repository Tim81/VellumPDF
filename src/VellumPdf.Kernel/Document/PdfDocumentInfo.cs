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
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1; one byte a character where <c>Save</c> says so), which
    /// an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. The value is also written to the
    /// XMP packet, which leaves out U+FFFE, U+FFFF and the control codes XML 1.0 does not allow (U+0000
    /// to U+0008, U+000B, U+000C, U+000E to U+001F; fifth edition, 2.2); the Info entry keeps them. A
    /// value with none of those characters and no lone surrogate is written to the Info entry as
    /// passed.
    /// <para><b>Do not pass</b> a lone surrogate, U+FFFE, U+FFFF or such a control code. The first is
    /// substituted and the others are left out of the XMP packet only; version 3.0 will refuse
    /// them.</para>
    /// <para>A null or empty title leaves <c>dc:title</c> out of the XMP packet, which ISO 14289-1,
    /// 7.1 requires under <see cref="PdfConformance.PdfUA1"/>. A title of only white space is
    /// written there as given. See <see cref="PdfDocument.Conformance"/>.</para>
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
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1; one byte a character where <c>Save</c> says so), which
    /// an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. The value is also written to the
    /// XMP packet, which leaves out U+FFFE, U+FFFF and the control codes XML 1.0 does not allow (U+0000
    /// to U+0008, U+000B, U+000C, U+000E to U+001F; fifth edition, 2.2); the Info entry keeps them. A
    /// value with none of those characters and no lone surrogate is written to the Info entry as
    /// passed.
    /// <para><b>Do not pass</b> a lone surrogate, U+FFFE, U+FFFF or such a control code. The first is
    /// substituted and the others are left out of the XMP packet only; version 3.0 will refuse
    /// them.</para>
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
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1; one byte a character where <c>Save</c> says so), which
    /// an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. The value is also written to the
    /// XMP packet, which leaves out U+FFFE, U+FFFF and the control codes XML 1.0 does not allow (U+0000
    /// to U+0008, U+000B, U+000C, U+000E to U+001F; fifth edition, 2.2); the Info entry keeps them. A
    /// value with none of those characters and no lone surrogate is written to the Info entry as
    /// passed.
    /// <para><b>Do not pass</b> a lone surrogate, U+FFFE, U+FFFF or such a control code. The first is
    /// substituted and the others are left out of the XMP packet only; version 3.0 will refuse
    /// them.</para>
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
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1; one byte a character where <c>Save</c> says so), which
    /// an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. The value is also written to the
    /// XMP packet, which leaves out U+FFFE, U+FFFF and the control codes XML 1.0 does not allow (U+0000
    /// to U+0008, U+000B, U+000C, U+000E to U+001F; fifth edition, 2.2); the Info entry keeps them. A
    /// value with none of those characters and no lone surrogate is written to the Info entry as
    /// passed.
    /// <para><b>Do not pass</b> a lone surrogate, U+FFFE, U+FFFF or such a control code. The first is
    /// substituted and the others are left out of the XMP packet only; version 3.0 will refuse
    /// them.</para>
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
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1; one byte a character where <c>Save</c> says so), which
    /// an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. The value is also written to the
    /// XMP packet, which leaves out U+FFFE, U+FFFF and the control codes XML 1.0 does not allow (U+0000
    /// to U+0008, U+000B, U+000C, U+000E to U+001F; fifth edition, 2.2); the Info entry keeps them. A
    /// value with none of those characters and no lone surrogate is written to the Info entry as
    /// passed.
    /// <para><b>Do not pass</b> a lone surrogate, U+FFFE, U+FFFF or such a control code. The first is
    /// substituted and the others are left out of the XMP packet only; version 3.0 will refuse
    /// them.</para>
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
    /// is a text string written as UTF-16BE (ISO 32000-2, 7.9.2.2.1; one byte a character where <c>Save</c> says so), which
    /// an unpaired surrogate
    /// cannot be part of, so <c>Save</c> writes U+FFFD in its place. The value is also written to the
    /// XMP packet, which leaves out U+FFFE, U+FFFF and the control codes XML 1.0 does not allow (U+0000
    /// to U+0008, U+000B, U+000C, U+000E to U+001F; fifth edition, 2.2); the Info entry keeps them. A
    /// value with none of those characters and no lone surrogate is written to the Info entry as
    /// passed.
    /// <para><b>Do not pass</b> a lone surrogate, U+FFFE, U+FFFF or such a control code. The first is
    /// substituted and the others are left out of the XMP packet only; version 3.0 will refuse
    /// them.</para>
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for a value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="PdfDocument.Save(System.IO.Stream)"/>.</exception>
    public string? Producer { get; set; }

    internal PdfDictionary BuildDictionary(bool limitApplies = false)
    {
        var d = new PdfDictionary();
        SetIfPresent(d, "Title", Title, limitApplies);
        SetIfPresent(d, "Author", Author, limitApplies);
        SetIfPresent(d, "Subject", Subject, limitApplies);
        SetIfPresent(d, "Keywords", Keywords, limitApplies);
        SetIfPresent(d, "Creator", Creator, limitApplies);
        SetIfPresent(d, "Producer", Producer, limitApplies);
        return d;
    }

    private static void SetIfPresent(PdfDictionary d, string key, string? value, bool limitApplies)
    {
        if (value is not null)
            d.Set(new PdfName(key), PdfLiteralString.FromUnicodeWithin(value, limitApplies));
    }
}
