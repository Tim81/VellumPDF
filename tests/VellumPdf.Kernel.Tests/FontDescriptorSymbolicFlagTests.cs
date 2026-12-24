// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Reflection;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Fonts.Sfnt;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG2Support;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// #753: ISO 32000-2, 9.8.2, "If the font contains any glyphs outside this set [the Latin set], the Symbolic
/// flag shall be set and the Nonsymbolic flag shall be clear" (ISO 32000-1, 9.8.2, says the same). The
/// expected flag is computed here from the table in <see cref="Iso32000D2LatinSet"/>, not from the
/// writer's own set.
/// </summary>
public sealed class FontDescriptorSymbolicFlagTests
{
    private const int FixedPitch = 1;
    private const int Symbolic = 4;
    private const int Nonsymbolic = 32;
    private const int Italic = 64;

    private static long DescriptorFlags(byte[] font, params int[] codePoints)
    {
        var embedder = new TrueTypeFontEmbedder(font, "TT1");
        foreach (var cp in codePoints)
            embedder.GetGlyphId(cp);
        var flags = Assert.IsType<PdfInteger>(embedder.BuildFontDescriptor(new PdfIndirectReference(1)).Get(N("Flags")));
        return flags.Value;
    }

    [Fact]
    public void TableD2HoldsTwoHundredAndTwentyNineCharactersAndTheWriterSetIsThatTablePlusTwoDuplicateEncodings()
    {
        // The table of both editions, parsed from the held documents: 229 names with 229 scalars.
        Assert.Equal(229, Iso32000D2LatinSet.Entries.Length);
        Assert.Equal(229, Iso32000D2LatinSet.Entries.Select(e => e.Name).Distinct().Count());
        Assert.Equal(229, Iso32000D2LatinSet.Entries.Select(e => e.CodePoint).Distinct().Count());

        // The writer's set is those scalars and, by this library's choice, the soft hyphen and the
        // no-break space (see notes 5 and 6 of the table). Every scalar is compared,
        // so a member missing from or added to the writer's set fails here.
        var expected = Iso32000D2LatinSet.Entries.Select(e => e.CodePoint).Concat([0xA0, 0xAD]).ToHashSet();
        Assert.Equal(231, expected.Count);
        Assert.Equal(231, StandardLatinCharacterSet.Count);
        var members = Enumerable.Range(0, 0x110000).Where(StandardLatinCharacterSet.Contains).ToHashSet();
        Assert.True(expected.SetEquals(members), "writer set differs from the D.2 set at: "
            + string.Join(", ", expected.Except(members).Concat(members.Except(expected)).Order().Select(c => $"U+{c:X4}")));
    }

    [Fact]
    public void EveryCharacterOfTableD2AloneLeavesTheSubsetNonsymbolic()
    {
        var font = DejaVu;
        foreach (var (name, codePoint) in Iso32000D2LatinSet.Entries)
        {
            var embedder = new TrueTypeFontEmbedder(font, "TT1");
            // The fixture is only worth something if the font draws the character.
            Assert.True(embedder.Covers(codePoint), $"DejaVu Sans has no glyph for {name} (U+{codePoint:X4})");
            Assert.True(embedder.GetGlyphId(codePoint) != 0);
            var flags = Assert.IsType<PdfInteger>(embedder.BuildFontDescriptor(new PdfIndirectReference(1)).Get(N("Flags"))).Value;
            Assert.True(flags == Nonsymbolic, $"{name} (U+{codePoint:X4}) gave /Flags {flags}");
        }
    }

    [Theory]
    [InlineData(0x3A9, "GREEK CAPITAL LETTER OMEGA")]
    [InlineData(0x2603, "SNOWMAN")]
    [InlineData(0x1F600, "GRINNING FACE, outside the BMP")]
    [InlineData(0x1D538, "MATHEMATICAL DOUBLE-STRUCK CAPITAL A, outside the BMP")]
    [InlineData(0x3BC, "GREEK SMALL LETTER MU, which is not the character named mu in the table (U+00B5)")]
    [InlineData(0x1B9, "a Latin Extended-B letter, which the table does not hold")]
    [InlineData(0x2213, "MINUS-OR-PLUS SIGN, beside MINUS SIGN, which the table holds")]
    public void ACharacterOutsideTableD2MakesTheSubsetSymbolicAndNotNonsymbolic(int codePoint, string what)
    {
        var embedder = new TrueTypeFontEmbedder(DejaVu, "TT1");
        Assert.True(embedder.Covers(codePoint), what);

        // Latin text around it does not matter.
        Assert.Equal(Symbolic, DescriptorFlags(DejaVu, 'H', 'i', 0xE9, 0x20AC, codePoint));
        Assert.Equal(Symbolic, DescriptorFlags(DejaVu, codePoint));
    }

    [Fact]
    public void TheMicroSignOfTableD2IsNonsymbolicAndGreekMuIsNot()
    {
        Assert.Equal(Nonsymbolic, DescriptorFlags(DejaVu, 0xB5));
        Assert.Equal(Symbolic, DescriptorFlags(DejaVu, 0x3BC));
    }

    [Fact]
    public void ABitIsSetAndTheOtherClearWhateverTheCharacters()
    {
        foreach (var cps in new[] { new[] { 0x41 }, [0x41, 0x3A9], [0x3A9], [0x1F600], [0xA0, 0xAD] })
        {
            var flags = DescriptorFlags(DejaVu, cps);
            Assert.NotEqual((flags & Symbolic) != 0, (flags & Nonsymbolic) != 0);
        }
    }

    [Fact]
    public void ACharacterWithNoGlyphDrawsNotdefAndDoesNotMakeTheSubsetSymbolic()
    {
        // Glyph 0 is no glyph of any character set; asking for a character the font lacks leaves the
        // flag where the characters with glyphs put it. Liberation Sans has no CJK ideograph.
        var font = Standard14Substitutes.GetFontProgram(Standard14.Helvetica);
        var embedder = new TrueTypeFontEmbedder(font, "TT1");
        Assert.False(embedder.Covers(0x4E2D));
        Assert.Equal(0, embedder.GetGlyphId(0x4E2D));
        Assert.Equal(Nonsymbolic, DescriptorFlags(font, 'A', 0x4E2D));
        Assert.Equal(Nonsymbolic, DescriptorFlags(font, 0x4E2D));
    }

    [Fact]
    public void ASpaceStandInForAnAbsentNarrowNoBreakSpaceDoesNotMakeTheSubsetSymbolic()
    {
        // #562: a font with no glyph of its own for U+202F or U+2007 draws the glyph of U+00A0 or U+0020;
        // the Courier substitute, Liberation Mono, lacks U+202F and has U+2007 (asserted below).
        // The glyph shown is in the set, so the subset stays Nonsymbolic; a font that has its own glyph
        // for the character shows a glyph outside the set.
        var lacking = EveryProgram().Where(f =>
        {
            var e = new TrueTypeFontEmbedder(f, "T");
            return !e.Covers(0x202F) && e.Covers(0xA0);
        }).ToList();
        Assert.NotEmpty(lacking);
        var font = lacking[0];
        var embedder = new TrueTypeFontEmbedder(font, "TT1");
        Assert.NotEqual(0, embedder.GetGlyphId(0x202F));
        Assert.Equal(embedder.GetGlyphId(0xA0), embedder.GetGlyphId(0x202F));
        Assert.Equal(DescriptorFlags(font, 'A'), DescriptorFlags(font, 'A', 0x202F));
        Assert.Equal(Nonsymbolic, DescriptorFlags(font, 'A', 0x202F) & Nonsymbolic);

        // The same font has a glyph of its own for U+2007, which is outside the set.
        Assert.True(embedder.Covers(0x2007));
        Assert.Equal(Symbolic, DescriptorFlags(font, 'A', 0x2007) & Symbolic);

        Assert.True(new TrueTypeFontEmbedder(DejaVu, "T").Covers(0x202F));
        Assert.Equal(Symbolic, DescriptorFlags(DejaVu, 0x202F));
    }

    private static IEnumerable<byte[]> EveryProgram() =>
        new[] { Standard14.Helvetica, Standard14.HelveticaBold, Standard14.TimesRoman, Standard14.CourierBold }
            .Select(Standard14Substitutes.GetFontProgram);

    [Fact]
    public void ACharacterMeasuredButNeverDrawnStillCountsBecauseItIsInTheSubset()
    {
        // MeasureString registers the characters it measures, and the save writes every registered glyph.
        var embedder = new TrueTypeFontEmbedder(DejaVu, "TT1");
        _ = embedder.MeasureString("A\u03A9", 12);
        var flags = Assert.IsType<PdfInteger>(embedder.BuildFontDescriptor(new PdfIndirectReference(1)).Get(N("Flags"))).Value;
        Assert.Equal(Symbolic, flags);

        var peeked = new TrueTypeFontEmbedder(DejaVu, "TT1");
        _ = peeked.MeasureStringWithoutRegistering("A\u03A9", 12);
        Assert.Equal(Nonsymbolic, Assert.IsType<PdfInteger>(
            peeked.BuildFontDescriptor(new PdfIndirectReference(1)).Get(N("Flags"))).Value);
    }

    [Theory]
    [InlineData(Standard14.Courier, FixedPitch)]
    [InlineData(Standard14.CourierOblique, FixedPitch | Italic)]
    [InlineData(Standard14.Helvetica, 0)]
    [InlineData(Standard14.TimesItalic, Italic)]
    public void FixedPitchAndItalicAreKeptBesideTheSymbolicBit(Standard14 face, int pitchAndItalic)
    {
        var font = Standard14Substitutes.GetFontProgram(face);
        Assert.True(new TrueTypeFontEmbedder(font, "T").Covers(0x3A9));
        Assert.Equal(Symbolic | pitchAndItalic, DescriptorFlags(font, 'A', 0x3A9));
        Assert.Equal(Nonsymbolic | pitchAndItalic, DescriptorFlags(font, 'A'));
    }

    // ── What a saved file holds ────────────────────────────────────────────────────────────────

    public static TheoryData<PdfConformance> EveryClaim() => new(Claims);

    [Theory]
    [MemberData(nameof(EveryClaim))]
    public void ASavedSubsetWithGreekAndASnowmanIsSymbolicUnderEveryClaim(PdfConformance claim)
    {
        using var pdf = new Pdf(Save(KernelDocument(claim, (DejaVu, "Hello, w\u00F6rld \u20AC \u03A9 \u2603"))));
        var flags = Assert.IsType<PdfInteger>(Assert.Single(EmbeddedFonts(pdf)).Descriptor.Get(N("Flags"))).Value;
        Assert.Equal(Symbolic, flags);
    }

    [Theory]
    [MemberData(nameof(EveryClaim))]
    public void ASavedOpenTypeCffSubsetWithAnEmojiIsSymbolicUnderEveryClaim(PdfConformance claim)
    {
        using var pdf = new Pdf(Save(KernelDocument(claim, (SourceSans, "Hello \u00E9 \U0001F4A9"))));
        var flags = Assert.IsType<PdfInteger>(Assert.Single(EmbeddedFonts(pdf)).Descriptor.Get(N("Flags"))).Value;
        Assert.Equal(Symbolic, flags);
    }

    [Theory]
    [MemberData(nameof(EveryClaim))]
    public void ASavedLatinOnlySubsetKeepsFlagsThirtyTwo(PdfConformance claim)
    {
        using var pdf = new Pdf(Save(KernelDocument(claim, (DejaVu, "Hello, w\u00F6rld \u20AC\u00A0\u2013 \u2018q\u2019 \uFB01"))));
        var flags = Assert.IsType<PdfInteger>(Assert.Single(EmbeddedFonts(pdf)).Descriptor.Get(N("Flags"))).Value;
        Assert.Equal(32, flags);
    }

    public static TheoryData<PdfConformance> OracleClaims() => new(ClaimsWithAnOracle);

    [Theory]
    [MemberData(nameof(OracleClaims))]
    public void VeraPdfAcceptsASymbolicSubset(PdfConformance claim)
    {
        var bytes = Save(KernelDocument(claim, (DejaVu, "Hello, w\u00F6rld \u20AC \u03A9 \u2603")));

        // The change is in the file before the oracle's verdict means anything: /Flags is 4, not 32.
        using (var pdf = new Pdf(bytes))
            Assert.Equal(Symbolic, Assert.IsType<PdfInteger>(Assert.Single(EmbeddedFonts(pdf)).Descriptor.Get(N("Flags"))).Value);
        Assert.Empty(VeraPdfFailures(Flavour(claim), bytes));
    }

    [Fact]
    public void TheTextOfASymbolicSubsetStaysReadableThroughItsToUnicodeMap()
    {
        // The flag only chooses an implicit base encoding for a simple font; a Type 0 font maps codes
        // through Identity-H and ToUnicode, which the fix does not touch.
        using var pdf = new Pdf(Save(KernelDocument(PdfConformance.PdfA2u, (DejaVu, "A\u03A9"))));
        var font = Assert.Single(EmbeddedFonts(pdf));
        var map = ParseToUnicode(font.ToUnicodeBytes);
        Assert.Contains(map.Entries, e => e.Value.Contains("\u03A9"));
    }

    [Theory]
    [InlineData(0x3BC, "GREEK SMALL LETTER MU, on the glyph mu that U+00B5 has")]
    [InlineData(0x2010, "HYPHEN, on the glyph hyphen that U+002D has")]
    [InlineData(0x2011, "NON-BREAKING HYPHEN, on the glyph hyphen that U+002D has")]
    public void ACharacterOutsideTheSetThatShowsAGlyphOfTheSetKeepsTheSubsetNonsymbolic(int codePoint, string what)
    {
        // 9.8.2 speaks of glyphs: Source Sans 3 maps these characters to glyphs that characters of the set
        // map to as well, so the subset holds no glyph outside the set and main's bytes (32) stand.
        var embedder = new TrueTypeFontEmbedder(SourceSans, "TT1");
        var gid = embedder.GetGlyphId(codePoint);
        Assert.True(gid != 0, what);
        Assert.Contains(StandardLatinCharacterSet.Scalars, s => embedder.GetGlyphId(s) == gid);
        Assert.Equal(Nonsymbolic, DescriptorFlags(SourceSans, 'H', 'e', codePoint));
    }

    [Fact]
    public void TheSameCharacterOnAGlyphOfItsOwnMakesTheSubsetSymbolic()
    {
        // DejaVu Sans draws U+2010 and U+03BC with glyphs no character of the set maps to.
        foreach (var cp in new[] { 0x2010, 0x3BC })
        {
            var embedder = new TrueTypeFontEmbedder(DejaVu, "TT1");
            var gid = embedder.GetGlyphId(cp);
            Assert.True(gid != 0);
            Assert.DoesNotContain(StandardLatinCharacterSet.Scalars, s => embedder.GetGlyphId(s) == gid);
            Assert.Equal(Symbolic, DescriptorFlags(DejaVu, cp));
        }
    }

    [Fact]
    public void ACompositeGlyphsComponentsAreNotCharactersAndDoNotMakeTheSubsetSymbolic()
    {
        // Liberation Sans builds U+00C1 from the glyphs of A and acute.uc; the subset keeps acute.uc, which
        // no character of the set maps to. It is part of the glyph of the character that was asked for.
        var font = Standard14Substitutes.GetFontProgram(Standard14.Helvetica);
        Assert.Equal(Nonsymbolic, DescriptorFlags(font, 0xC1, 0xC9, 0xD1));
    }

    [Fact]
    public void AProgramEmbeddedWholeHoldsEveryGlyphItsCmapReachesAndIsJudgedByThem()
    {
        // A CFF that does not parse is embedded whole, as a CID-keyed one is; the file then holds every
        // glyph of the program, so a font with Greek in its cmap is Symbolic although only "Hello" was asked
        // for. The same text with the intact program is Nonsymbolic.
        var intact = new TrueTypeFontEmbedder(SourceSans, "TT1");
        foreach (var c in "Hello") intact.GetGlyphId(c);
        intact.BuildFontFileStream();
        Assert.Equal(Nonsymbolic, Assert.IsType<PdfInteger>(intact.BuildFontDescriptor(new PdfIndirectReference(1)).Get(N("Flags"))).Value);

        var broken = new TrueTypeFontEmbedder(
            EmbeddedFontFixtures.WithTables(SourceSans, add: new Dictionary<string, byte[]> { ["CFF "] = [1, 2, 3] }), "TT1");
        foreach (var c in "Hello") broken.GetGlyphId(c);
        broken.BuildFontFileStream();
        Assert.False(broken.ReservesSubsetTag, "the program was not embedded whole");
        Assert.Equal(Symbolic, Assert.IsType<PdfInteger>(broken.BuildFontDescriptor(new PdfIndirectReference(1)).Get(N("Flags"))).Value);
    }

    [Theory]
    [InlineData("glyf")]
    [InlineData("CFF")]
    public void AGlyphNoCmapEntryReachesInAProgramThatForbidsSubsettingMakesItSymbolic(string outlines)
    {
        // #855. A cmap that reaches set characters only, in a font whose fsType forbids subsetting: the file
        // holds every glyph, those no character reaches included. Loaded and saved as a caller would.
        var program = outlines == "CFF" ? SourceSans : DejaVu;
        var source = new TrueTypeFontEmbedder(program, "TT1");
        var cut = StandardLatinCharacterSet.Scalars.ToDictionary(c => c, c => source.PeekGlyphId(c));
        var font = FontEmbeddingPermissionTests.WithOs2(WithCmap(program, cut), 3, 0x0100);

        Assert.Equal(Symbolic, SavedFlags(font));
    }

    [Theory]
    [InlineData(3, Nonsymbolic)]
    [InlineData(4, Symbolic)]
    public void AComponentOfASetGlyphDoesNotMakeAWholeProgramSymbolic(int numGlyphs, long expected)
    {
        // Glyph 1, which 'A' maps to, is a composite of glyph 2, which no character reaches. A fourth glyph is
        // neither, and counts although it has no outline.
        var cmap = new Dictionary<int, ushort> { ['A'] = 1 };
        var font = FontEmbeddingPermissionTests.WithOs2(CompositeA(numGlyphs, composite: 1, cmap), 3, 0x0100);

        Assert.Equal(expected, SavedFlags(font));
    }

    [Fact]
    public void AComponentThatACharacterOutsideTheSetReachesMakesAWholeProgramSymbolic()
    {
        // As above, but U+03A9 maps to glyph 2 as well, so it is a character of its own. 'A' alone is drawn.
        var cmap = new Dictionary<int, ushort> { ['A'] = 1, [0x3A9] = 2 };
        var font = FontEmbeddingPermissionTests.WithOs2(CompositeA(3, composite: 1, cmap), 3, 0x0100);

        Assert.Equal(Symbolic, SavedFlags(font));
    }

    [Fact]
    public void AComponentOfGlyphZeroDoesNotMakeAWholeProgramSymbolic()
    {
        // Glyph 0 is the composite of glyph 2. Every character of the set maps to glyph 1, so no character
        // maps to glyph 0 for want of a glyph.
        var cmap = StandardLatinCharacterSet.Scalars.ToDictionary(c => c, _ => (ushort)1);
        var font = FontEmbeddingPermissionTests.WithOs2(CompositeA(3, composite: 0, cmap), 3, 0x0100);

        Assert.Equal(Nonsymbolic, SavedFlags(font));
    }

    [Fact]
    public void ADamagedGlyphThatNothingDrawsDoesNotStopAWholeProgramFromBeingSaved()
    {
        // The flag's component walk reads the glyph of every set character, drawn or not. The cmap is format 4,
        // as a format 12 one alone would have every glyph checked when the font is loaded.
        var source = new TrueTypeFontEmbedder(DejaVu, "TT1");
        var cut = StandardLatinCharacterSet.Scalars.ToDictionary(c => c, c => source.PeekGlyphId(c));
        Assert.True(cut['C'] > cut['A'] + 1, "Breaking the glyph of 'C' would break the glyph of 'A' too.");
        var broken = FontEmbeddingPermissionTests.WithBrokenGlyph(WithBmpCmap(DejaVu, cut), cut['C']);

        Assert.Equal(Symbolic, SavedFlags(FontEmbeddingPermissionTests.WithOs2(broken, 3, 0x0100)));
    }

    [Fact]
    public void AGlyphNoCmapEntryReachesInAProgramThatDoesNotParseMakesItSymbolic()
    {
        // The other way into a program written whole, which a CID-keyed CFF shares.
        var source = new TrueTypeFontEmbedder(SourceSans, "TT1");
        var cut = StandardLatinCharacterSet.Scalars.ToDictionary(c => c, c => source.PeekGlyphId(c));
        var broken = EmbeddedFontFixtures.WithTables(SourceSans, add: new Dictionary<string, byte[]> { ["CFF "] = [1, 2, 3] });
        var embedder = new TrueTypeFontEmbedder(WithBmpCmap(broken, cut), "TT1");
        embedder.GetGlyphId('A');
        embedder.BuildFontFileStream();
        Assert.False(embedder.ReservesSubsetTag, "the program was not embedded whole");

        Assert.Equal(Symbolic, Assert.IsType<PdfInteger>(
            embedder.BuildFontDescriptor(new PdfIndirectReference(1)).Get(N("Flags"))).Value);
    }

    private static long SavedFlags(byte[] font)
    {
        using var pdf = new Pdf(EmbeddedFontFixtures.SaveKernel(font, "A"));
        return Assert.IsType<PdfInteger>(Assert.Single(EmbeddedFonts(pdf)).Descriptor.Get(N("Flags"))).Value;
    }

    // Liberation Sans cut to numGlyphs glyphs: the glyph named composite has the one component glyph 2, and
    // the others are empty.
    private static byte[] CompositeA(int numGlyphs, int composite, IReadOnlyDictionary<int, ushort> cmap)
    {
        var font = Standard14Substitutes.GetFontProgram(Standard14.Helvetica);

        byte[] glyph = [0xFF, 0xFF, 0, 0, 0, 0, 0, 0, 0, 0, 0x00, 0x00, 0x00, 0x02, 0, 0];
        var loca = new byte[(numGlyphs + 1) * 4];
        for (var gid = composite + 1; gid <= numGlyphs; gid++)
            BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(gid * 4), (uint)glyph.Length);

        var maxp = EmbeddedFontFixtures.Table(font, "maxp");
        EmbeddedFontFixtures.PutI16(maxp, 4, numGlyphs);
        var hhea = EmbeddedFontFixtures.Table(font, "hhea");
        EmbeddedFontFixtures.PutI16(hhea, 34, numGlyphs);

        var cut = EmbeddedFontFixtures.WithTables(font, new Dictionary<string, byte[]>
        {
            ["glyf"] = glyph,
            ["loca"] = loca,
            ["maxp"] = maxp,
            ["hhea"] = hhea,
        });
        cut = EmbeddedFontFixtures.WithHead(cut, head => EmbeddedFontFixtures.PutI16(head, 50, 1));
        return WithCmap(cut, cmap);
    }

    // The font with its cmap replaced by one format 4 subtable (platform 3, encoding 1), a segment per entry.
    private static byte[] WithBmpCmap(byte[] font, IReadOnlyDictionary<int, ushort> map)
    {
        var entries = map.Where(e => e.Value != 0).OrderBy(e => e.Key).ToList();
        var segments = entries.Count + 1; // the last is the one for U+FFFF that the format asks for
        var table = new byte[12 + 16 + segments * 8];
        void U16(int at, int v) => BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(at), (ushort)v);
        U16(2, 1); // numTables
        U16(4, 3);
        U16(6, 1);
        U16(10, 12); // subtable offset
        U16(12, 4); // format
        U16(14, 16 + segments * 8);
        U16(18, segments * 2);
        var ends = 26;
        var starts = ends + segments * 2 + 2; // past reservedPad
        var deltas = starts + segments * 2;
        for (var i = 0; i < segments; i++)
        {
            var (code, gid) = i < entries.Count ? (entries[i].Key, entries[i].Value) : (0xFFFF, (ushort)0);
            U16(ends + i * 2, code);
            U16(starts + i * 2, code);
            U16(deltas + i * 2, gid - code);
        }
        return EmbeddedFontFixtures.WithTables(font, add: new Dictionary<string, byte[]> { ["cmap"] = table });
    }

    [Fact]
    public void BuildingTheLatinGlyphSetAndScanningTheCmapAllocateNothingPerCmapEntry()
    {
        // DejaVu's whole cmap against one cut to the set. Every code point outside the set is pointed at the
        // space glyph, so neither scan ends early. One such entry stays in the cut cmap, so both build the set.
        const int omega = 0x3A9;
        var source = new TrueTypeFontEmbedder(DejaVu, "TT1");
        var space = source.PeekGlyphId(' ');
        var cut = StandardLatinCharacterSet.Scalars.ToDictionary(c => c, c => source.PeekGlyphId(c));
        cut[omega] = space;
        var full = new Dictionary<int, ushort>(cut);
        foreach (var (codePoint, _) in CmapTable.Parse(SfntFont.Parse(DejaVu)).Entries)
            full.TryAdd(codePoint, space);
        Assert.True(full.Count > cut.Count + 5000);

        var cutFont = WithCmap(DejaVu, cut);
        var fullFont = WithCmap(DejaVu, full);
        _ = DescriptorAllocation(cutFont);
        var small = DescriptorAllocation(cutFont);
        var large = DescriptorAllocation(fullFont);

        Assert.True(large - small < 1024, $"cut cmap: {small} bytes, full cmap: {large} bytes");
    }

    // The least of five runs: a GC that another test causes during a run adds to this thread's figure.
    private static long DescriptorAllocation(byte[] font)
    {
        var least = long.MaxValue;
        for (var i = 0; i < 5; i++)
        {
            var embedder = WholeProgram(font);
            var reference = new PdfIndirectReference(1);
            var before = GC.GetAllocatedBytesForCurrentThread();
            var descriptor = embedder.BuildFontDescriptor(reference);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            // Every entry of the fixture maps to the glyph of a set character, so the cmap scan runs to its end,
            // and the flag comes from the glyphs no entry reaches.
            Assert.Equal(Symbolic, Assert.IsType<PdfInteger>(descriptor.Get(N("Flags"))).Value);
        }

        return least;
    }

    // Sets directly the state the CID-keyed fallback leaves.
    private static TrueTypeFontEmbedder WholeProgram(byte[] font)
    {
        var embedder = new TrueTypeFontEmbedder(font, "TT1");
        var fellBack = typeof(TrueTypeFontEmbedder).GetField(
            "_cffFellBackToWholeFont", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(fellBack);
        fellBack.SetValue(embedder, true);
        return embedder;
    }

    // The font with its cmap replaced by one format 12 subtable (platform 3, encoding 10), a group per entry.
    private static byte[] WithCmap(byte[] font, IReadOnlyDictionary<int, ushort> map)
    {
        var entries = map.Where(e => e.Value != 0).OrderBy(e => e.Key).ToList();
        var table = new byte[12 + 16 + entries.Count * 12];
        void U16(int at, int v) => BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(at), (ushort)v);
        void U32(int at, int v) => BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(at), (uint)v);
        U16(2, 1); // numTables
        U16(4, 3);
        U16(6, 10);
        U32(8, 12); // subtable offset
        U16(12, 12); // format
        U32(16, 16 + entries.Count * 12);
        U32(24, entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            U32(28 + i * 12, entries[i].Key);
            U32(32 + i * 12, entries[i].Key);
            U32(36 + i * 12, entries[i].Value);
        }
        return EmbeddedFontFixtures.WithTables(font, add: new Dictionary<string, byte[]> { ["cmap"] = table });
    }
}
