// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;
using VellumPdf.Fonts;
using VellumPdf.IO;

namespace VellumPdf.Forms;

/// <summary>
/// The caller's font for the text of a form (#671): written whole, as a simple TrueType font with
/// WinAnsiEncoding, so that the appearance streams keep their bytes and a viewer can draw any
/// character the field takes.
/// </summary>
internal sealed class FormFont
{
    // WinAnsiEncoding from 0x80 to 0x9F (ISO 32000-2, Annex D.2). The five codes it leaves
    // undefined, and 0x7F, are the bullet, as that annex says of the unused codes above 0x20.
    private const string HighCodes =
        "\u20AC\u2022\u201A\u0192\u201E\u2026\u2020\u2021\u02C6\u2030\u0160\u2039\u0152\u2022\u017D\u2022" +
        "\u2022\u2018\u2019\u201C\u201D\u2022\u2013\u2014\u02DC\u2122\u0161\u203A\u0153\u2022\u017E\u0178";

    private const int FirstChar = 32;
    private const int LastChar = 255;

    private readonly byte[] _program;
    private readonly TrueTypeFontEmbedder _embedder;

    internal FormFont(byte[] fontData)
    {
        // A copy: the caller's array can change before the save.
        _program = [.. fontData];
        _embedder = new TrueTypeFontEmbedder(_program, "Helv");

        if (_embedder.PostScriptName.Contains('\0', StringComparison.Ordinal))
            NameRules.RefuseNull(_embedder.PostScriptName, nameof(fontData));

        if (_embedder.UnitsPerEm == 0)
        {
            throw new ArgumentException(
                "The form font's head.unitsPerEm is 0, and every width of a font divides by it. Pass another font.",
                nameof(fontData));
        }

        if (!_embedder.HasTrueTypeOutlines)
        {
            throw new ArgumentException(
                "The form font has no TrueType outlines (a glyf and a loca table), and it is written as a simple " +
                "TrueType font. Pass a TrueType font; an OpenType font with CFF outlines cannot be used here.",
                nameof(fontData));
        }

        // A glyph the program does not hold whole would be shown as nothing under a claim that says it is defined
        // (ISO 14289-1, 7.21.4.1).
        try
        {
            _embedder.RequireSoundOutlines();
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException(
                $"The form font is damaged: {ex.Message} It is embedded whole, so the file could refer to glyphs that " +
                "it does not define, which a PDF/UA-1 or PDF/A claim does not allow (ISO 14289-1, 7.21.4.1; " +
                "ISO 19005-2, 6.2.11.4.1). Pass an undamaged font. The form font set before, if any, stays in place.",
                ex);
        }

        if (!_embedder.HasWindowsUnicodeCmap)
        {
            throw new ArgumentException(
                "The form font has no Windows Unicode cmap subtable (platform 3, encoding 1, format 4), which a " +
                "reader uses to find the glyphs of a simple TrueType font (ISO 32000-2, 9.6.5.4). Pass a font " +
                "that has one.",
                nameof(fontData));
        }
    }

    internal string Name => _embedder.PostScriptName.Length == 0 ? "Unknown" : _embedder.PostScriptName;

    internal uint FsType => _embedder.FsType;

    internal bool ForbidsEmbedding => _embedder.ForbidsEmbedding;

    // The character whose glyph a reader takes for the WinAnsiEncoding code of a drawn character.
    // Annex D.2 gives the codes of the no-break space and the soft hyphen the space and the hyphen.
    internal static char GlyphCharacter(char drawn) => drawn switch
    {
        '\u00A0' => ' ',
        '\u00AD' => '-',
        _ => drawn,
    };

    private static char CharacterOfCode(int code) => code switch
    {
        0x7F => '\u2022',
        >= 0x80 and <= 0x9F => HighCodes[code - 0x80],
        _ => (char)code,
    };

    private ushort Glyph(char drawn) =>
        _embedder.TryGetWindowsGlyph(GlyphCharacter(drawn), out var gid) ? gid : (ushort)0;

    /// <summary>Whether the font has a glyph for a character as an appearance draws it.</summary>
    internal bool Has(char drawn)
    {
        // An id at or past maxp.numGlyphs names no glyph of the program.
        var gid = Glyph(drawn);
        return gid != 0 && gid < _embedder.NumGlyphs;
    }

    /// <summary>The width of a drawn string at a size of one point.</summary>
    internal double Measure(string drawn)
    {
        var total = 0.0;
        foreach (var c in drawn)
            total += _embedder.GetAdvanceWidth(Glyph(c));
        return total / 1000.0;
    }

    /// <summary>Writes the font, its descriptor and its program, and returns the font's reference.</summary>
    internal PdfIndirectReference Write(PdfObjectRegistry registry)
    {
        var fontRef = registry.Reserve();

        var program = new PdfStream(_program);
        program.Dictionary.Set(new PdfName("Length1"), new PdfInteger(_program.Length));
        var programRef = registry.Reserve();
        registry.SetValue(programRef, program);

        var descriptor = _embedder.BuildFontDescriptor(programRef);
        // The program is whole, so the name takes no subset tag. A simple font with an encoding is
        // nonsymbolic (9.6.5.4), whatever glyphs the program holds beyond the standard Latin set.
        descriptor.Set(new PdfName("FontName"), new PdfName(Name));
        descriptor.Set(new PdfName("Flags"), (long)_embedder.NonsymbolicFlags);
        var descriptorRef = registry.Reserve();
        registry.SetValue(descriptorRef, descriptor);

        var widths = new PdfArray(Enumerable.Range(FirstChar, LastChar - FirstChar + 1)
            .Select(code => (PdfObject)new PdfInteger(_embedder.GetAdvanceWidth(Glyph(CharacterOfCode(code))))));

        registry.SetValue(fontRef, new PdfDictionary()
            .Set(PdfName.Type, PdfName.Font)
            .Set(PdfName.Subtype, new PdfName("TrueType"))
            .Set(PdfName.BaseFont, new PdfName(Name))
            .Set(new PdfName("Encoding"), new PdfName("WinAnsiEncoding"))
            .Set(new PdfName("FirstChar"), new PdfInteger(FirstChar))
            .Set(new PdfName("LastChar"), new PdfInteger(LastChar))
            .Set(new PdfName("Widths"), widths)
            .Set(new PdfName("FontDescriptor"), descriptorRef));
        return fontRef;
    }
}
