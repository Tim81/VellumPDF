// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using VellumPdf.Canvas;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Fonts.Cff;
using VellumPdf.Fonts.Sfnt;
using VellumPdf.Reader;
using VellumPdf.TestSupport.Matrix;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The OS/2 <c>fsType</c> field (OpenType OS/2 table): how it is read, and that a font whose "No
/// subsetting" bit (0x0100, version 2 and later) is set is embedded with every glyph (#267).
/// </summary>
public sealed class FontEmbeddingPermissionTests
{
    private const string Text = "page";

    private static readonly byte[] DejaVu = EmbeddedFontFixtures.Load("DejaVuSans.ttf");
    private static readonly byte[] SourceSans = EmbeddedFontFixtures.Load("SourceSans3-ExtraLight.otf");
    private static readonly byte[] Liberation = EmbeddedFontFixtures.Load("LiberationSans-Regular.ttf");

    /// <summary>The font with the OS/2 version and fsType given. A version of 2 or later needs a
    /// table of at least 90 bytes, so a shorter one is padded to the 96 bytes of version 4.</summary>
    internal static byte[] WithOs2(byte[] font, int version, int fsType)
    {
        var os2 = EmbeddedFontFixtures.Table(font, "OS/2");
        if (version >= 2 && os2.Length < 96) Array.Resize(ref os2, 96);
        EmbeddedFontFixtures.PutI16(os2, 0, version);
        EmbeddedFontFixtures.PutI16(os2, 8, fsType);
        return EmbeddedFontFixtures.WithTables(font, new Dictionary<string, byte[]> { ["OS/2"] = os2 });
    }

    // ── Reading the field ───────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(1, 0x0000, false, false, false)]
    [InlineData(3, 0x0001, false, false, false)]
    [InlineData(0, 0x0002, true, false, false)]
    [InlineData(3, 0x0002, true, false, false)]
    [InlineData(3, 0x0003, false, false, false)]
    [InlineData(3, 0x0004, false, false, false)]
    [InlineData(3, 0x0006, false, false, false)]
    [InlineData(3, 0x0008, false, false, false)]
    [InlineData(3, 0x000A, false, false, false)]
    [InlineData(3, 0x000E, false, false, false)]
    [InlineData(3, 0x0012, true, false, false)]
    [InlineData(0, 0x0100, false, false, false)]
    [InlineData(1, 0x0100, false, false, false)]
    [InlineData(2, 0x0100, false, true, false)]
    [InlineData(3, 0x0100, false, true, false)]
    [InlineData(1, 0x0200, false, false, false)]
    [InlineData(2, 0x0200, false, false, true)]
    [InlineData(1, 0x0102, true, false, false)]
    [InlineData(2, 0x0102, true, true, false)]
    [InlineData(3, 0x0300, false, true, true)]
    [InlineData(5, 0x0102, true, true, false)]
    [InlineData(3, 0xF0F0, false, false, false)]
    public void TheRestrictionsAreReadFromFsTypeAndTheTableVersion(
        int version, int fsType, bool restricted, bool noSubsetting, bool bitmapOnly)
    {
        var os2 = Os2Table.Parse(SfntFont.Parse(WithOs2(DejaVu, version, fsType)));

        Assert.Equal(
            (restricted, noSubsetting, bitmapOnly),
            (os2.IsRestrictedLicense, os2.ForbidsSubsetting, os2.AllowsBitmapsOnly));
    }

    // ── A font without the bit keeps its bytes ──────────────────────────────────────────────

    // Recorded before the change. The digest covers what an embedder decides: each program,
    // /FontName, /Flags, /Length1 and each /BaseFont. It does not depend on the compressor, the
    // encryption keys or the object numbers. A claim writes PDF 1.7, where subset tags differ.
    private const string UnaffectedWithoutClaim =
        "035E8DAE71BBAF4DCD2A7DBF2E373107A4D63004C004B9D4850CB8D42D7842D3";
    private const string UnaffectedUnderClaim =
        "7680350046ACD13601041E69C5DBA72A91913C924421803E03D84571D67B1EF4";

    private static (byte[] Font, string Name)[] Unaffected() =>
    [
        (DejaVu, "as shipped"),
        (WithOs2(DejaVu, 0, 0x0100), "v0 0x0100"),
        (WithOs2(DejaVu, 1, 0x0100), "v1 0x0100"),
        (WithOs2(DejaVu, 3, 0x0000), "v3 0"),
        (WithOs2(DejaVu, 3, 0x0002), "v3 2"),
        (WithOs2(DejaVu, 3, 0x0008), "v3 8"),
        (WithOs2(DejaVu, 3, 0x000C), "v3 0xC"),
        (WithOs2(DejaVu, 3, 0x0200), "v3 0x200"),
        (SourceSans, "CFF as shipped"),
        (WithOs2(SourceSans, 1, 0x0100), "CFF v1 0x0100"),
        (Liberation, "Liberation"),
    ];

    private static PdfDocument Build(PdfConformance claim, IEnumerable<byte[]> fonts)
    {
        var doc = new PdfDocument { Conformance = claim, Language = "en-US" };
        doc.Info.Title = "fsType";
        var page = doc.AddPage();
        var canvas = new PdfCanvas(page).BeginArtifactMarkedContent().BeginText();
        var y = 700.0;
        foreach (var font in fonts)
        {
            var handle = doc.UseTrueTypeFont(font);
            doc.RegisterEmbeddedFontUsage(page, handle);
            var glyphs = new ushort[Text.Length];
            var count = handle.GetGlyphIds(Text, glyphs);
            canvas.SetFontByName(handle.ResourceName, 12).SetTextMatrix(1, 0, 0, 1, 72, y)
                .ShowGlyphs(glyphs.AsSpan(0, count));
            y -= 20;
        }

        canvas.EndText().EndMarkedContent().Finish();
        return doc;
    }

    private sealed record Embedded(string FontName, long Flags, long? Length1, byte[] Program);

    private static (List<Embedded> Programs, List<string> BaseFonts) Read(byte[] pdf, SaveSettings settings)
    {
        var encrypted = (settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0;
        using var reader = PdfReader.Open(
            pdf, new PdfReaderOptions { Password = encrypted ? SaveMatrix.OwnerPassword : null });
        var programs = new List<Embedded>();
        var baseFonts = new List<string>();
        for (var n = 1; n < reader.Size; n++)
        {
            if (reader.Resolve(n) is not PdfDictionary d || d.Get(PdfName.Type) is not PdfName type)
                continue;
            if (type.Value == "Font" && d.Get(PdfName.BaseFont) is PdfName baseFont)
                baseFonts.Add(baseFont.Value);
            if (type.Value != "FontDescriptor") continue;
            var fileRef = d.Get(new PdfName("FontFile2")) ?? d.Get(new PdfName("FontFile3"));
            // A form field's unembedded Standard 14 descriptor has no program.
            if (fileRef is not PdfIndirectReference reference) continue;
            var stream = reader.ResolveStream(reference)!;
            programs.Add(new Embedded(
                ((PdfName)d.Get(new PdfName("FontName"))!).Value,
                ((PdfInteger)d.Get(new PdfName("Flags"))!).Value,
                (stream.Dictionary.Get(new PdfName("Length1")) as PdfInteger)?.Value,
                reader.GetDecodedStreamData(stream)!));
        }

        return (programs, baseFonts);
    }

    private static string Digest(byte[] pdf, SaveSettings settings)
    {
        var (programs, baseFonts) = Read(pdf, settings);
        var lines = programs
            .Select(p => $"{p.FontName}|{p.Flags}|{p.Length1}|{Convert.ToHexString(SHA256.HashData(p.Program))}")
            .Concat(baseFonts)
            .Order(StringComparer.Ordinal);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))));
    }

    [Theory]
    [MemberData(nameof(SaveMatrix.KernelCells), MemberType = typeof(SaveMatrix))]
    public Task AFontWithoutTheBitKeepsItsBytes(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunKernel(
            c => Build(c, Unaffected().Select(f => f.Font)), claim, call, settings, outcome =>
            {
                if (outcome.Refusal is not null) return;
                var expected = claim == PdfConformance.None ? UnaffectedWithoutClaim : UnaffectedUnderClaim;
                var digest = Digest(outcome.Bytes, settings);
                Assert.True(expected == digest, $"The digest is {digest}.");
            });

    // ── A font with the bit is embedded with every glyph ────────────────────────────────────

    private static byte[][] NoSubsetting() =>
        [WithOs2(DejaVu, 3, 0x0100), WithOs2(DejaVu, 2, 0x0102), WithOs2(SourceSans, 3, 0x0100)];

    // A glyf program: every table of the source but cmap, byte for byte, head's
    // checkSumAdjustment aside. A CFF program: the source file.
    private static void AssertHoldsTheWholeFont(byte[] source, byte[] program)
    {
        if (SfntFont.Parse(source).IsCff)
        {
            Assert.Equal(source, program);
            return;
        }

        Assert.Equal(
            EmbeddedFontFixtures.Tags(source).Where(t => t != "cmap"), EmbeddedFontFixtures.Tags(program));
        foreach (var tag in EmbeddedFontFixtures.Tags(program))
        {
            var expected = EmbeddedFontFixtures.Table(source, tag);
            var actual = EmbeddedFontFixtures.Table(program, tag);
            if (tag == "head")
            {
                expected.AsSpan(8, 4).Clear();
                actual.AsSpan(8, 4).Clear();
            }

            Assert.True(expected.AsSpan().SequenceEqual(actual), $"The {tag} table differs.");
        }
    }

    private static void AssertEveryProgramIsWhole(byte[] pdf, SaveSettings settings, byte[][] sources)
    {
        var (programs, baseFonts) = Read(pdf, settings);
        Assert.Equal(sources.Length, programs.Count);
        foreach (var source in sources)
        {
            var cff = SfntFont.Parse(source).IsCff;
            // The fsType makes each patched program differ from the others.
            var match = Assert.Single(programs, p =>
                SfntFont.Parse(p.Program).IsCff == cff
                && EmbeddedFontFixtures.Table(p.Program, "OS/2").AsSpan()
                    .SequenceEqual(EmbeddedFontFixtures.Table(source, "OS/2")));
            AssertHoldsTheWholeFont(source, match.Program);
            Assert.Equal(cff ? null : match.Program.Length, match.Length1);
            Assert.DoesNotContain('+', match.FontName);
            // DejaVu Sans and Source Sans 3 hold glyphs outside the standard Latin set.
            Assert.Equal(4, match.Flags & (4 | 32));
        }

        // A Type0 and a CIDFont dictionary for each font.
        Assert.Equal(sources.Length * 2, baseFonts.Count);
        Assert.All(baseFonts, name => Assert.DoesNotContain('+', name));
    }

    [Theory]
    [MemberData(nameof(SaveMatrix.KernelCells), MemberType = typeof(SaveMatrix))]
    public Task AFontWithTheBitIsEmbeddedWhole(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunKernel(
            c => Build(c, NoSubsetting()), claim, call, settings, outcome =>
            {
                if (outcome.Refusal is not null) return;
                AssertEveryProgramIsWhole(outcome.Bytes, settings, NoSubsetting());
            });

    private static byte[] Save(PdfDocument doc)
    {
        using (doc)
        {
            using var ms = new MemoryStream();
            doc.Save(ms);
            return ms.ToArray();
        }
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public void Iso19005_2_VeraPdfAndQpdfAcceptAWholeProgramOfBothKinds(PdfConformance claim)
    {
        // Kernel text under 2a and UA-1 sits in an artifact here, so no structure is needed.
        var pdf = Save(Build(claim, NoSubsetting()));

        // The file holds the construct before any tool judges it.
        AssertEveryProgramIsWhole(pdf, SaveSettings.None, NoSubsetting());
        ConformanceAuditG1Support.QpdfChecks(pdf);
        if (claim != PdfConformance.None)
            Assert.Empty(ConformanceAuditG1Support.VeraPdfFailures(ConformanceAuditG2Support.Flavour(claim), pdf));
        var text = ConformanceAuditG1Support.PopplerText(pdf);
        Assert.Equal(NoSubsetting().Length, text.Split(Text).Length - 1);
    }

    [Fact]
    public void ADirectCallerOfTheEmbedderGetsTheWholeProgramAndNoTag()
    {
        foreach (var source in NoSubsetting())
        {
            var embedder = new TrueTypeFontEmbedder(source, "F1");
            embedder.GetGlyphId('p');

            // Before BuildFontFileStream: the name is known from the font alone.
            var name = (PdfName)embedder.BuildFontDescriptor(new PdfIndirectReference(1, 0))
                .Get(new PdfName("FontName"))!;
            Assert.DoesNotContain('+', name.Value);
        }
    }

    // ISO 32000-1, 9.6.4: "different subsets in the same PDF file shall have different tags". The
    // whole program takes no tag, and the other font keeps the one it had beside it before.
    [Fact]
    public void ASubsetBesideAWholeProgramKeepsItsDerivedTag()
    {
        var subset = WithOs2(DejaVu, 3, 0x0000);
        var alone = Read(Save(Build(PdfConformance.PdfA2u, [subset])), SaveSettings.None).Programs;
        var beside = Read(
            Save(Build(PdfConformance.PdfA2u, [WithOs2(DejaVu, 3, 0x0100), subset])), SaveSettings.None).Programs;

        var tagged = Assert.Single(beside, p => p.FontName.Contains('+'));
        Assert.NotEqual(Assert.Single(alone).FontName, tagged.FontName);

        // PrepareForSigning chooses the tags in a loop of its own.
        using var signing = Build(PdfConformance.PdfA2u, [WithOs2(DejaVu, 3, 0x0100), subset]);
        var prepared = Read(signing.PrepareForSigning(new SignaturePlaceholderOptions()), SaveSettings.None).Programs;
        Assert.Equal(tagged.FontName, Assert.Single(prepared, p => p.FontName.Contains('+')).FontName);
    }

    // The 127-byte limit of ISO 19005-2, 6.1.13, is judged on the name as written, without a tag.
    [Fact]
    public void ANameThatFitsOnlyWithoutATagSavesUnderPdfA()
    {
        var name = new Dictionary<string, byte[]>
        {
            ["name"] = ConformanceAuditG5Tests.PostScriptNameTable(new string('P', 125)),
        };
        foreach (var source in (byte[][])[DejaVu, SourceSans])
        {
            var renamed = EmbeddedFontFixtures.WithTables(source, name);
            Assert.Throws<ArgumentException>(() => Save(Build(PdfConformance.PdfA2b, [renamed])));
            Save(Build(PdfConformance.PdfA2b, [WithOs2(renamed, 3, 0x0100)]));
        }
    }

    // DejaVu Sans with every glyph emptied but those of the text, small enough for a loca of
    // two-byte offsets. The in-tree glyf fonts all have four-byte ones.
    private static byte[] WithShortLoca()
    {
        var glyf = EmbeddedFontFixtures.Table(DejaVu, "glyf");
        var loca = EmbeddedFontFixtures.Table(DejaVu, "loca");
        var keep = Text.Select(c => GlyphOf(DejaVu, c)).ToHashSet();
        var shortGlyf = new MemoryStream();
        var shortLoca = new byte[(loca.Length / 4) * 2];
        for (var gid = 0; gid < (loca.Length / 4) - 1; gid++)
        {
            if (keep.Contains(gid))
            {
                var start = (int)BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan(gid * 4));
                var end = (int)BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan((gid + 1) * 4));
                shortGlyf.Write(glyf, start, end - start);
                if ((shortGlyf.Length & 1) != 0) shortGlyf.WriteByte(0);
            }

            EmbeddedFontFixtures.PutI16(shortLoca, (gid + 1) * 2, (int)(shortGlyf.Length / 2));
        }

        var font = EmbeddedFontFixtures.WithTables(DejaVu, new Dictionary<string, byte[]>
        {
            ["glyf"] = shortGlyf.ToArray(),
            ["loca"] = shortLoca,
        });
        return EmbeddedFontFixtures.WithHead(font, head => EmbeddedFontFixtures.PutI16(head, 50, 0));
    }

    [Fact]
    public void AWholeGlyfProgramKeepsATwoByteLoca()
    {
        var source = WithOs2(WithShortLoca(), 3, 0x0100);
        Assert.Equal(0, EmbeddedFontFixtures.Table(source, "head")[51]);

        var pdf = Save(Build(PdfConformance.PdfA2u, [source]));

        AssertEveryProgramIsWhole(pdf, SaveSettings.None, [source]);
        Assert.Contains(Text, ConformanceAuditG1Support.PopplerText(pdf), StringComparison.Ordinal);
        Assert.Empty(ConformanceAuditG1Support.VeraPdfFailures(ConformanceAuditG2Support.Flavour(PdfConformance.PdfA2u), pdf));
    }

    // ── A font with an empty PostScript name ────────────────────────────────────────────────

    private static byte[] WithEmptyName(byte[] font, int fsType) => WithOs2(
        EmbeddedFontFixtures.WithTables(font, new Dictionary<string, byte[]>
        {
            ["name"] = ConformanceAuditG5Tests.PostScriptNameTable(string.Empty),
        }),
        3,
        fsType);

    // The subset tag is all a subset of such a font has for a name. A whole program takes no tag,
    // and is named as a font with no name record is.
    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2b)]
    public void AnEmptyNameSavesWithAndWithoutTheBit(PdfConformance claim)
    {
        // The tags are those of the glyphs of the text, recorded from the embedder before this change.
        foreach (var (source, tagged) in ((byte[], string)[])[(DejaVu, "KPGVIU+"), (SourceSans, "GPMFHN+")])
        {
            var (whole, wholeNames) = Read(
                Save(Build(claim, [WithEmptyName(source, 0x0100)])), SaveSettings.None);
            Assert.Equal("Unknown", Assert.Single(whole).FontName);
            Assert.Equal(["Unknown", "Unknown"], wholeNames);

            var (subset, subsetNames) = Read(
                Save(Build(claim, [WithEmptyName(source, 0x0000)])), SaveSettings.None);
            Assert.Equal(tagged, Assert.Single(subset).FontName);
            Assert.Equal([tagged, tagged], subsetNames);
        }
    }

    [Fact]
    public void Iso19005_2_TwoWholeFontsWithEmptyNamesStayTwoFonts()
    {
        byte[][] sources = [WithEmptyName(DejaVu, 0x0100), WithEmptyName(SourceSans, 0x0100)];

        var pdf = Save(Build(PdfConformance.PdfA2b, sources));

        AssertEveryProgramIsWhole(pdf, SaveSettings.None, sources);
        Assert.All(Read(pdf, SaveSettings.None).Programs, p => Assert.Equal("Unknown", p.FontName));
        ConformanceAuditG1Support.QpdfChecks(pdf);
        Assert.Empty(ConformanceAuditG1Support.VeraPdfFailures(ConformanceAuditG2Support.Flavour(PdfConformance.PdfA2b), pdf));
        Assert.Equal(sources.Length, ConformanceAuditG1Support.PopplerText(pdf).Split(Text).Length - 1);
    }

    // A CFF table that is not subset for its own reason took no tag before, so it was refused
    // before, and still is.
    [Theory]
    [InlineData(0x0000)]
    [InlineData(0x0100)]
    public void AnEmptyNameOnACffThatDoesNotParseIsStillRefused(int fsType)
    {
        var font = WithEmptyName(
            EmbeddedFontFixtures.WithTables(SourceSans, new Dictionary<string, byte[]> { ["CFF "] = [1, 2, 3] }),
            fsType);
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        doc.RegisterEmbeddedFontUsage(page, doc.UseTrueTypeFont(font));

        Assert.Throws<ArgumentException>(() => doc.Save(new MemoryStream()));
    }

    // indexToLocFormat is 0 or 1. Any other value is read as 1 and written as 1.
    [Theory]
    [InlineData(2)]
    [InlineData(256)]
    public void AWholeGlyfProgramWritesALocaFormatThatExists(int format)
    {
        var source = WithOs2(
            EmbeddedFontFixtures.WithHead(DejaVu, head => EmbeddedFontFixtures.PutI16(head, 50, format)), 3, 0x0100);

        var program = Assert.Single(
            Read(Save(Build(PdfConformance.None, [source])), SaveSettings.None).Programs).Program;

        var head = EmbeddedFontFixtures.Table(program, "head");
        Assert.Equal([0, 1], head[50..52]);
        Assert.Equal(EmbeddedFontFixtures.Table(source, "loca"), EmbeddedFontFixtures.Table(program, "loca"));
    }

    // As a subset does, a whole program of a variable font holds the default instance alone.
    [Fact]
    public void AWholeGlyfProgramLeavesOutTheVariationTables()
    {
        var source = WithOs2(
            EmbeddedFontFixtures.WithTables(DejaVu, new Dictionary<string, byte[]>
            {
                ["fvar"] = new byte[64],
                ["gvar"] = new byte[96],
            }),
            3,
            0x0100);

        var program = Assert.Single(
            Read(Save(Build(PdfConformance.None, [source])), SaveSettings.None).Programs).Program;

        Assert.Equal(
            EmbeddedFontFixtures.Tags(source).Where(t => t is not ("cmap" or "fvar" or "gvar")),
            EmbeddedFontFixtures.Tags(program));
    }

    // The program is the source file less its cmap, and building it makes a few copies of it. The
    // factor leaves room for those. Assembling the subset program too measured about 4.6 times the
    // file, an output stream that grows by doubling about 5.4, and both about 6.7.
    [Fact]
    public void AWholeGlyfProgramAllocatesAFewTimesTheFontAtMost()
    {
        var source = WithOs2(DejaVu, 3, 0x0100);
        var embedder = new TrueTypeFontEmbedder(source, "F1");
        embedder.GetGlyphId('p');

        var before = GC.GetAllocatedBytesForCurrentThread();
        embedder.BuildFontFileStream();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.InRange(allocated, source.Length, (long)(4.3 * source.Length));
    }

    // ── What the subsetter refuses is still refused ─────────────────────────────────────────

    private static int GlyphOf(byte[] font, char c) => new TrueTypeFontEmbedder(font, "F1").GetGlyphId(c);

    // loca[gid] past the end of glyf, so glyph gid ends before it starts.
    internal static byte[] WithBrokenGlyph(byte[] font, int gid)
    {
        var loca = EmbeddedFontFixtures.Table(font, "loca");
        var size = EmbeddedFontFixtures.Table(font, "head")[51] == 0 ? 2 : 4;
        loca.AsSpan(gid * size, size).Fill(0xFF);
        return EmbeddedFontFixtures.WithTables(font, new Dictionary<string, byte[]> { ["loca"] = loca });
    }

    // The glyph index of the first component of a composite glyph, in a font with a four-byte loca.
    private static int FirstComponent(byte[] font, int gid)
    {
        var glyf = EmbeddedFontFixtures.Table(font, "glyf");
        var start = (int)BinaryPrimitives.ReadUInt32BigEndian(EmbeddedFontFixtures.Table(font, "loca").AsSpan(gid * 4));
        Assert.True(BinaryPrimitives.ReadInt16BigEndian(glyf.AsSpan(start)) < 0, "The glyph is not composite.");
        return BinaryPrimitives.ReadUInt16BigEndian(glyf.AsSpan(start + 12));
    }

    // Offset gid of the CharStrings INDEX past the next one, so the charstring has a negative length.
    private static byte[] WithBrokenCharstring(byte[] font, int gid)
    {
        var cff = EmbeddedFontFixtures.Table(font, "CFF ");
        var index = CffFont.Parse(cff).CharStringsIndexOffset;
        var offSize = cff[index + 2];
        cff.AsSpan(index + 3 + (gid * offSize), offSize).Fill(0xFF);
        return EmbeddedFontFixtures.WithTables(font, new Dictionary<string, byte[]> { ["CFF "] = cff });
    }

    [Theory]
    [InlineData(0x0000)]
    [InlineData(0x0100)]
    public void ABrokenGlyphThatIsUsedIsRefused(int fsType)
    {
        var glyf = WithOs2(WithBrokenGlyph(DejaVu, GlyphOf(DejaVu, 'p')), 3, fsType);
        var cff = WithOs2(WithBrokenCharstring(SourceSans, GlyphOf(SourceSans, 'p')), 3, fsType);

        Assert.Throws<InvalidDataException>(() => Save(Build(PdfConformance.None, [glyf])));
        Assert.Throws<InvalidDataException>(() => Save(Build(PdfConformance.None, [cff])));

        // A component of a used composite glyph, which no character of the text asks for.
        var component = FirstComponent(DejaVu, GlyphOf(DejaVu, 'é'));
        var composite = new TrueTypeFontEmbedder(WithOs2(WithBrokenGlyph(DejaVu, component), 3, fsType), "F1");
        composite.GetGlyphId('é');

        Assert.Throws<InvalidDataException>(() => composite.BuildFontFileStream());
    }

    [Theory]
    [InlineData(0x0000)]
    [InlineData(0x0100)]
    public void ABrokenGlyphThatIsNotUsedIsStillAccepted(int fsType)
    {
        // The last glyph but one of DejaVu Sans is no character of the text and no component of one.
        var glyphs = MaxpTable.Parse(SfntFont.Parse(DejaVu)).NumGlyphs;
        var glyf = WithOs2(WithBrokenGlyph(DejaVu, glyphs - 2), 3, fsType);

        Save(Build(PdfConformance.None, [glyf]));
    }

    // ── A TeX Gyre font, whose fsType has bits 2 and 3 where this was written ───────────────

    [Fact]
    public void ATexGyreFontWithoutTheBitIsStillSubsetted()
    {
        string[] candidates =
        [
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft", "Windows", "Fonts", "texgyreheros-regular.otf"),
            "/usr/share/fonts/opentype/texgyre/texgyreheros-regular.otf",
            "/usr/share/texmf/fonts/opentype/public/tex-gyre/texgyreheros-regular.otf",
        ];
        var path = candidates.FirstOrDefault(File.Exists);
        Assert.SkipWhen(path is null, "TeX Gyre Heros is not installed.");
        var source = File.ReadAllBytes(path!);
        var os2 = Os2Table.Parse(SfntFont.Parse(source));
        Assert.False(os2.ForbidsSubsetting, $"This file's fsType is 0x{os2.FsType:X}.");

        var program = Assert.Single(Read(Save(Build(PdfConformance.PdfA2u, [source])), SaveSettings.None).Programs);

        Assert.Matches("^[A-Z]{6}\\+", program.FontName);
        Assert.True(program.Program.Length < source.Length);
    }
}
