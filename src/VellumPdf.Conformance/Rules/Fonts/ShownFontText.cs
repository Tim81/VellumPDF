// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules.Fonts;

/// <summary>
/// The strings that page content and normal annotation appearances show, each with what the
/// ToUnicode checks of ISO 19005-2, 6.2.11.7.2 need to know of its font.
/// </summary>
internal sealed class ShownFontText
{
    // A CMap with more codespace ranges than this is not split into codes.
    private const int MaxCodespaces = 256;

    private static readonly PdfName _toUnicode = new("ToUnicode");

    private readonly ParsedCMap? _encoding;
    private readonly int _fixedLength; // 0 where the codes are split by _encoding, or not at all

    private ShownFontText(
        PdfDictionary font, string subtype, string? encodingName, ToUnicodeMap? map, ParsedCMap? encoding,
        int fixedLength)
    {
        Font = font;
        Subtype = subtype;
        EncodingName = encodingName;
        Map = map;
        _encoding = encoding;
        _fixedLength = fixedLength;
    }

    public PdfDictionary Font { get; }

    public string Subtype { get; }

    /// <summary><c>/Encoding</c> where it is a name, else <see langword="null"/>.</summary>
    public string? EncodingName { get; }

    /// <summary>
    /// The <c>/ToUnicode</c> CMap, or <see langword="null"/> where there is no stream. A stream that
    /// does not decode gives <see cref="ToUnicodeMap.Unread"/>.
    /// </summary>
    public ToUnicodeMap? Map { get; }

    public bool IsComposite => Subtype == "Type0";

    /// <summary>How a finding names the font.</summary>
    public string Which
        => Font.Get(PdfName.BaseFont) is PdfName { Value.Length: > 0 } name
            ? $"The {Subtype} font /{name.Value}"
            : $"A {Subtype} font";

    /// <summary>A character code of this font, as a finding writes it.</summary>
    public string Code(long code) => IsComposite ? $"0x{code:X4}" : $"0x{code:X2}";

    /// <summary>
    /// The character codes of <paramref name="bytes"/>: one byte each for a simple font, two for
    /// Identity-H and Identity-V, and as the codespace ranges say for an embedded CMap. Each comes
    /// with its length in bytes. Empty for another predefined CMap, whose codespace ranges are not
    /// held, and for an embedded CMap that is based on another.
    /// </summary>
    public IEnumerable<(long Code, int Length)> Codes(byte[] bytes)
    {
        if (_encoding is not null)
        {
            foreach (var (code, length) in _encoding.DecodeWithLengths(bytes))
                yield return ((uint)code, length);
            yield break;
        }

        if (_fixedLength == 0)
            yield break;

        for (var i = 0; i + _fixedLength <= bytes.Length; i += _fixedLength)
            yield return (_fixedLength == 1 ? bytes[i] : (bytes[i] << 8) | bytes[i + 1], _fixedLength);
    }

    /// <summary>
    /// Runs <paramref name="judge"/> on each string that is not empty, on pages and then in
    /// appearances. A font named by no <c>Tf</c> operator of the stream is not given.
    /// </summary>
    public static void ForEach(PreflightContext context, Action<ShownFontText, byte[]> judge)
    {
        var cache = new Dictionary<object, ShownFontText?>(ReferenceEqualityComparer.Instance);

        foreach (var page in context.EnumeratePages())
        {
            if (context.ResolveInherited(page, PdfName.Resources) is PdfDictionary resources
                && context.Resolve(resources.Get(PdfName.Font)) is PdfDictionary fonts)
                Check(fonts, ContentStreamUsage.Analyze(context, page));
        }

        context.ForEachAppearance(Check);

        void Check(PdfDictionary fonts, ContentUsage usage)
        {
            var byName = new Dictionary<string, ShownFontText?>(StringComparer.Ordinal);
            foreach (var show in usage.TextShows)
            {
                if (show.FontResourceName is not { Length: > 0 } name || show.Bytes.Length == 0)
                    continue;
                if (!byName.TryGetValue(name, out var font))
                {
                    var entry = fonts.Get(new PdfName(name));
                    font = entry is null ? null : context.ForFont(cache, entry, () => Read(context, entry));
                    byName.Add(name, font);
                }

                if (font is not null)
                    judge(font, show.Bytes);
            }
        }
    }

    private static ShownFontText? Read(PreflightContext context, PdfObject entry)
    {
        if (context.Resolve(entry) is not PdfDictionary font
            || context.Resolve(font.Get(PdfName.Subtype)) is not PdfName { Value: var subtype })
            return null;

        var encodingValue = context.Resolve(font.Get(PdfName.Encoding));
        var encodingName = (encodingValue as PdfName)?.Value;

        ParsedCMap? encoding = null;
        var fixedLength = 1;
        if (subtype == "Type0")
        {
            fixedLength = encodingName is "Identity-H" or "Identity-V" ? 2 : 0;
            if (encodingName is null
                && ContentStreamUsage.OrNull(() => context.EncodingCMapOf(font.Get(PdfName.Encoding)))
                    is { BasedOnAnother: false } parsed
                && parsed.CodespaceCount <= MaxCodespaces)
                encoding = parsed;
        }
        else if (subtype is not ("Type1" or "MMType1" or "TrueType" or "Type3"))
        {
            return null;
        }

        var map = context.ToUnicodeOf(font.Get(_toUnicode)) is { } read ? read.Map ?? ToUnicodeMap.Unread : null;

        return new ShownFontText(font, subtype, encodingName, map, encoding, fixedLength);
    }
}
