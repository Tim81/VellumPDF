// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules.Fonts;

/// <summary>
/// ISO 19005-2, 6.2.11.7.2 (levels U and A): every font maps the codes it is used with to Unicode,
/// by a <c>/ToUnicode</c> CMap or in one of the ways the clause excepts.
/// </summary>
/// <remarks>
/// <para><b>Excepted, so no <c>/ToUnicode</c> is asked for:</b> a simple font whose <c>/Encoding</c>
/// is the name <c>WinAnsiEncoding</c>, <c>MacRomanEncoding</c> or <c>MacExpertEncoding</c>; a
/// TrueType font whose descriptor does not mark it symbolic; a Type 1 or Type 3 code whose glyph
/// name is in the Adobe Glyph List (the <c>uniXXXX</c> forms are accepted as well); and a Type 0
/// font whose descendant's <c>CIDSystemInfo</c> is Adobe-GB1, Adobe-CNS1, Adobe-Japan1 or
/// Adobe-Korea1.</para>
/// <para>A Type 0 font with <c>Identity-H</c> or <c>Identity-V</c> and no <c>/ToUnicode</c> is
/// reported where content selects it. Everything else is judged for the codes that page content or
/// a normal appearance shows, in any rendering mode. Each font is reported once.</para>
/// <para><b>Not judged:</b> a Type 1 font without <c>/Encoding</c> (its built-in names are not read,
/// ZapfDingbats without a descriptor excepted), a TrueType font without descriptor flags, a code
/// with no glyph name or <c>.notdef</c>, the codes of a predefined CMap other than Identity, a
/// <c>/ToUnicode</c> CMap that is not read in full or is based on another, the codes of an embedded
/// CMap that is based on another, declares no codespace range or declares more than 256, and text in
/// form XObjects, Type 3 glyph procedures, and rollover and down appearances (#450).</para>
/// <para>ISO 19005-2 is not held: the rule follows the notes of a reading of the clause.</para>
/// </remarks>
internal sealed class ToUnicodeRule : IConformanceRule
{
    public string RuleId => "ISO19005-2:6.2.11.7.2-tounicode";

    public string Clause => "ISO 19005-2:2011, 6.2.11.7.2";

    private static readonly PdfName _toUnicode = new("ToUnicode");
    private static readonly PdfName _descendantFonts = new("DescendantFonts");
    private static readonly PdfName _cidSystemInfo = new("CIDSystemInfo");
    private static readonly PdfName _registry = new("Registry");
    private static readonly PdfName _ordering = new("Ordering");
    private static readonly PdfName _fontDescriptor = new("FontDescriptor");
    private static readonly PdfName _flags = new("Flags");

    private const string Required =
        "ISO 19005-2:2011, 6.2.11.7.2 requires a Unicode value for every code used under levels U and A.";

    public void Evaluate(PreflightContext context)
    {
        var reported = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);

        context.ForEachShownFont(font =>
        {
            if ((context.Resolve(font.Get(PdfName.Subtype)) as PdfName)?.Value != "Type0")
                return;

            var encoding = (context.Resolve(font.Get(PdfName.Encoding)) as PdfName)?.Value;
            if (encoding is not ("Identity-H" or "Identity-V"))
                return;

            // A valid /ToUnicode is a CMap *stream*; a missing, null, non-stream, or predefined
            // /Identity (a name, not a stream) value provides no real mapping and is rejected.
            if (context.ResolveStream(font.Get(_toUnicode)) is null && !HasExemptCollection(context, font))
            {
                var name = (font.Get(PdfName.BaseFont) as PdfName)?.Value;
                var which = name is null ? "A Type0 font" : $"The Type0 font /{name}";
                reported.Add(font);
                context.Report(
                    RuleId,
                    Clause,
                    PreflightSeverity.Error,
                    $"{which} uses Identity encoding and shall provide a /ToUnicode CMap "
                    + "for PDF/A-2u conformance.");
            }
        });

        var needs = new Dictionary<ShownFontText, Func<long, string?>?>();
        ShownFontText.ForEach(context, (font, bytes) =>
        {
            if (reported.Contains(font.Font))
                return;
            if (!needs.TryGetValue(font, out var need))
                needs.Add(font, need = context.Guarded(() => Need(context, font)));
            if (need is null)
                return;

            var finding = Finding(font, bytes, need);
            if (finding is null)
                return;

            reported.Add(font.Font);
            context.Report(RuleId, Clause, PreflightSeverity.Error, finding);
        });
    }

    // What is wrong with one string, or null.
    private static string? Finding(ShownFontText font, byte[] bytes, Func<long, string?> need)
    {
        if (font.Map is null && font.IsComposite)
            return $"{font.Which} shows text and has no /ToUnicode CMap. {Required} Add a /ToUnicode CMap "
                + "to the font.";

        if (font.Map is { ReadInFull: false })
            return null;

        foreach (var (code, length) in font.Codes(bytes))
        {
            if (font.Map?.Maps(ToUnicodeMap.Key(length, code)) == true || need(code) is not { } reason)
                continue;

            return $"{font.Which} shows code {font.Code(code)}, which no /ToUnicode entry maps{reason}. "
                + $"{Required} Map the code in a /ToUnicode CMap of the font.";
        }

        return null;
    }

    // Which codes of a font need an entry: null where none does, else a function that gives for a
    // code null, or what a finding adds about it.
    private static Func<long, string?>? Need(PreflightContext context, ShownFontText font)
    {
        if (font.IsComposite)
            return HasExemptCollection(context, font.Font) ? null : _ => "";

        if (font.EncodingName is "WinAnsiEncoding" or "MacRomanEncoding" or "MacExpertEncoding")
            return null;

        if (font.Subtype == "TrueType")
            return IsSymbolic(context, font.Font)
                ? _ => ", and the font is a symbolic TrueType font"
                : null;

        var names = SimpleFontEncoding.Resolve(context, context.Resolve(font.Font.Get(PdfName.Encoding)))
            ?? SimpleFontEncoding.BuiltInZapfDingbats(context, font.Font);
        if (names is null)
            return null;

        return code =>
        {
            if (names[code] is not { } name || name == ".notdef"
                || AdobeGlyphList.Contains(name) || AdobeGlyphList.TryGetCodepoint(name, out _))
                return null;

            // The built-in names of ZapfDingbats are not told apart here, so none is quoted.
            return font.Font.Get(PdfName.Encoding) is null
                ? ", and the built-in names of ZapfDingbats are not in the Adobe Glyph List"
                : $", and its glyph name /{name} is not in the Adobe Glyph List";
        };
    }

    private static bool IsSymbolic(PreflightContext context, PdfDictionary font)
        => context.Resolve(font.Get(_fontDescriptor)) is PdfDictionary descriptor
            && context.Resolve(descriptor.Get(_flags)) is PdfInteger flags
            && (flags.Value & 4) != 0;

    // 6.2.11.7.2 exempts a Type 0 font whose descendant uses one of these collections.
    private static bool HasExemptCollection(PreflightContext context, PdfDictionary font)
        => ContentStreamUsage.OrNull(() =>
            context.Resolve(font.Get(_descendantFonts)) is PdfArray { Count: > 0 } descendants
            && context.Resolve(descendants[0]) is PdfDictionary cidFont
            && context.Resolve(cidFont.Get(_cidSystemInfo)) is PdfDictionary info
            && Text(context, info.Get(_registry)) == "Adobe"
            && Text(context, info.Get(_ordering)) is "GB1" or "CNS1" or "Japan1" or "Korea1");

    private static string? Text(PreflightContext context, PdfObject? value)
        => context.Resolve(value) switch
        {
            PdfLiteralString literal => System.Text.Encoding.Latin1.GetString(literal.Bytes.Span),
            PdfHexString hex => System.Text.Encoding.Latin1.GetString(hex.Bytes.Span),
            _ => null,
        };
}
