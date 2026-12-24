// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;

namespace VellumPdf.Document;

/// <summary>
/// Builds a valid XMP metadata packet (ISO 16684-1 / XMP Spec Part 1).
///
/// <para>
/// The generated packet uses UTF-8, the standard RDF/XML serialisation, and is
/// wrapped in <c>&lt;?xpacket begin="﻿" id="W5M0MpCehiHzreSzNTczkc9d"?&gt;</c> /
/// <c>&lt;?xpacket end="r"?&gt;</c> as required by the XMP specification.
/// </para>
///
/// <para>
/// Namespaces emitted: <c>dc</c> (Dublin Core), <c>xmp</c> (XMP basic),
/// <c>pdf</c> (PDF schema), and — when a conformance level is specified —
/// <c>pdfaid</c> (PDF/A identification schema per ISO 19005-2).
/// </para>
/// </summary>
internal static class XmpMetadataWriter
{
    private const string XmpDateFormat = "yyyy-MM-ddTHH:mm:sszzz";

    /// <summary>
    /// Generates the XMP packet bytes (UTF-8, no BOM despite the <c>begin</c> marker
    /// which carries the BOM codepoint U+FEFF as a UTF-8 sequence so that byte-order
    /// can be detected).
    /// </summary>
    internal static byte[] BuildPacket(
        PdfDocumentInfo info,
        PdfConformance conformance,
        DateTimeOffset timestamp,
        string? language = null)
    {
        var sb = new StringBuilder(1024);

        // XMP packet header (ISO 16684-1, 7.3.2): begin holds the single character U+FEFF, which UTF-8
        // encodes as EF BB BF. The old literal "\xEF\xBB\xBF" was three characters and wrote C3 AF C2 BB C2 BF (#742).
        sb.Append("<?xpacket begin=\"\uFEFF\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n");
        sb.Append("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\">\n");
        sb.Append("<rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">\n");
        sb.Append("  <rdf:Description rdf:about=\"\"\n");
        sb.Append("    xmlns:dc=\"http://purl.org/dc/elements/1.1/\"\n");
        sb.Append("    xmlns:xmp=\"http://ns.adobe.com/xap/1.0/\"\n");
        sb.Append("    xmlns:pdf=\"http://ns.adobe.com/pdf/1.3/\"");

        if (conformance == PdfConformance.PdfUA1)
            sb.Append("\n    xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\"");
        else if (conformance != PdfConformance.None)
            sb.Append("\n    xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\"");

        sb.Append(">\n");

        // dc:title
        if (!string.IsNullOrEmpty(info.Title))
        {
            sb.Append("    <dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">");
            sb.Append(XmlEscape(info.Title));
            sb.Append("</rdf:li></rdf:Alt></dc:title>\n");
        }

        // dc:creator
        if (!string.IsNullOrEmpty(info.Author))
        {
            sb.Append("    <dc:creator><rdf:Seq><rdf:li>");
            sb.Append(XmlEscape(info.Author));
            sb.Append("</rdf:li></rdf:Seq></dc:creator>\n");
        }

        // dc:description (Subject)
        if (!string.IsNullOrEmpty(info.Subject))
        {
            sb.Append("    <dc:description><rdf:Alt><rdf:li xml:lang=\"x-default\">");
            sb.Append(XmlEscape(info.Subject));
            sb.Append("</rdf:li></rdf:Alt></dc:description>\n");
        }

        // dc:language
        var trimmedLanguage = language?.Trim();
        if (!string.IsNullOrEmpty(trimmedLanguage))
        {
            sb.Append("    <dc:language><rdf:Bag><rdf:li>");
            sb.Append(XmlEscape(trimmedLanguage));
            sb.Append("</rdf:li></rdf:Bag></dc:language>\n");
        }

        // xmp:CreatorTool
        if (!string.IsNullOrEmpty(info.Creator))
        {
            sb.Append("    <xmp:CreatorTool>");
            sb.Append(XmlEscape(info.Creator));
            sb.Append("</xmp:CreatorTool>\n");
        }

        // xmp:CreateDate and xmp:ModifyDate
        var dateStr = timestamp.ToString(XmpDateFormat, CultureInfo.InvariantCulture);
        sb.Append("    <xmp:CreateDate>");
        sb.Append(dateStr);
        sb.Append("</xmp:CreateDate>\n");
        sb.Append("    <xmp:ModifyDate>");
        sb.Append(dateStr);
        sb.Append("</xmp:ModifyDate>\n");

        // pdf:Producer
        var producer = info.Producer ?? "VellumPdf";
        sb.Append("    <pdf:Producer>");
        sb.Append(XmlEscape(producer));
        sb.Append("</pdf:Producer>\n");

        // pdf:Keywords — scalar text (XMP Spec §8.7), not a container: see
        // PropertyValueTypeRule's own ValueTypeKind.ScalarText mapping for this property.
        if (!string.IsNullOrEmpty(info.Keywords))
        {
            sb.Append("    <pdf:Keywords>");
            sb.Append(XmlEscape(info.Keywords));
            sb.Append("</pdf:Keywords>\n");
        }

        // Conformance identification schema — pdfuaid for PDF/UA-1, pdfaid for PDF/A levels.
        if (conformance == PdfConformance.PdfUA1)
        {
            sb.Append("    <pdfuaid:part>1</pdfuaid:part>\n");
        }
        else if (conformance != PdfConformance.None)
        {
            var (part, conf) = conformance switch
            {
                PdfConformance.PdfA2b => ("2", "B"),
                PdfConformance.PdfA2u => ("2", "U"),
                PdfConformance.PdfA2a => ("2", "A"),
                _ => ("2", "B"),
            };
            sb.Append("    <pdfaid:part>");
            sb.Append(part);
            sb.Append("</pdfaid:part>\n");
            sb.Append("    <pdfaid:conformance>");
            sb.Append(conf);
            sb.Append("</pdfaid:conformance>\n");
        }

        sb.Append("  </rdf:Description>\n");
        sb.Append("</rdf:RDF>\n");
        sb.Append("</x:xmpmeta>\n");

        // XMP packet trailer — "r" = read-only (no in-place editing).
        sb.Append("<?xpacket end=\"r\"?>");

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    /// <summary>
    /// <paramref name="s"/> as XML 1.0 (fifth edition, 2.2, production Char) can carry it: without the
    /// controls U+0000 to U+0008, U+000B, U+000C and U+000E to U+001F and without U+FFFE and U+FFFF,
    /// and with U+FFFD for a lone surrogate. A language escape is one unit: left out whole, or, with
    /// <paramref name="keepLanguageEscapes"/>, copied whole for a PDF text string.
    /// </summary>
    internal static string XmlText(string s, bool keepLanguageEscapes = false)
    {
        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c == '\u001B' && LanguageEscapeLength(s, i) is var length and > 0)
            {
                if (keepLanguageEscapes)
                    sb.Append(s, i, length);
                i += length - 1;
                continue;
            }

            // Surrogates are judged where they stand in the caller's string: dropping a control between
            // two lone halves must not join them into a character the caller never wrote.
            if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                sb.Append(c).Append(s[++i]);
            else if (char.IsSurrogate(c))
                sb.Append('\uFFFD');
            else if ((c >= 0x20 || c is '\t' or '\n' or '\r') && c is not ('\uFFFE' or '\uFFFF'))
                sb.Append(c);
        }

        return sb.ToString();
    }

    // The length in code units of the language escape that starts at i, or 0. ISO 32000-1, 7.9.2.2: "The
    // escape sequence shall consist of the following elements, in order: a) The Unicode value U+001B (that is,
    // the byte sequence 0 followed by 27). b) A 2- byte ISO 639 language code. [...] encoded as ASCII
    // characters. c) (Optional) A 2-byte ISO 3166 country code. [...] d) The Unicode value U+001B." In a
    // UTF-16 string a code of two bytes is one code unit that holds two ASCII letters: "en" is U+656E.
    private static int LanguageEscapeLength(string s, int i)
    {
        var end = i + 1;
        while (end < s.Length && end - i <= 2
            && char.IsAsciiLetter((char)(s[end] >> 8)) && char.IsAsciiLetter((char)(s[end] & 0xFF)))
        {
            end++;
        }

        return end > i + 1 && end < s.Length && s[end] == '\u001B' ? end - i + 1 : 0;
    }

    private static string XmlEscape(string s) =>
        // A raw carriage return, alone or before a line feed, reads back as one line feed (XML 1.0,
        // 2.11). A character reference is not touched by that, so the value reads back as written (#747).
        XmlText(s)
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("\r", "&#xD;");
}
