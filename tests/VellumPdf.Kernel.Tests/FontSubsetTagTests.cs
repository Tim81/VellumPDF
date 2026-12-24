// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Fonts.Sfnt;
using VellumPdf.IO;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG2Support;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// #754: ISO 32000-1, 9.6.4, "different subsets in the same PDF file shall have different tags", governs a
/// file written as PDF 1.7 (every PDF/A-2 claim); ISO 32000-2, 9.9.2, asks it only of different subsets of
/// the same font. A file with no claim is written as PDF 2.0 and keeps the glyph-set tag (the pins in
/// <see cref="FontFlagAndTagByteIdentityTests"/>).
/// </summary>
public sealed class FontSubsetTagTests
{
    private static readonly Standard14[] Faces =
        [Standard14.Helvetica, Standard14.HelveticaBold, Standard14.TimesRoman, Standard14.CourierBold];

    private static (byte[] Font, string Text)[] Lines(params Standard14[] faces) =>
        [.. faces.Select(f => (Standard14Substitutes.GetFontProgram(f), "Hello"))];

    private static List<string> BaseFonts(byte[] saved)
    {
        using var pdf = new Pdf(saved);
        return [.. EmbeddedFonts(pdf).Select(f => BaseFont(f.Type0))];
    }

    private static List<string> Tags(PdfConformance claim, params Standard14[] faces) =>
        [.. BaseFonts(Save(KernelDocument(claim, Lines(faces)))).Select(n => n[..6])];

    public static TheoryData<PdfConformance> Pdf17Claims() =>
        new(Claims.Where(c => c != PdfConformance.None));

    [Theory]
    [MemberData(nameof(Pdf17Claims))]
    public void TheFourFacesGetFourTagsInAFileWrittenAsPdf17(PdfConformance claim)
    {
        var tags = Tags(claim, Faces);
        Assert.Equal(4, tags.Count);
        Assert.Equal(4, tags.Distinct().Count());
        Assert.All(tags, t => Assert.Matches("^[A-Z]{6}$", t));
    }

    [Fact]
    public void TheFirstFontKeepsTheTagTheGlyphSetGivesAndALaterClashIsRenamed()
    {
        // With no claim every face has the one tag the glyph ids give; under PDF/A-2b the first keeps it.
        var plain = Tags(PdfConformance.None, Faces);
        Assert.Single(plain.Distinct());
        var a2b = Tags(PdfConformance.PdfA2b, Faces);
        Assert.Equal(plain[0], a2b[0]);
        Assert.DoesNotContain(plain[0], a2b.Skip(1));
    }

    public static TheoryData<PdfConformance> OracleClaims() => new(ClaimsWithAnOracle);

    [Theory]
    [MemberData(nameof(OracleClaims))]
    public void VeraPdfAcceptsAFileWhoseFontsWereRenamed(PdfConformance claim)
    {
        var bytes = Save(KernelDocument(claim, Lines(Faces)));

        // The change is in the file before the oracle's verdict means anything: four tags, not one.
        var tags = BaseFonts(bytes).Select(n => n[..6]).ToList();
        Assert.Equal(4, tags.Distinct().Count());
        Assert.Empty(VeraPdfFailures(Flavour(claim), bytes));
    }

    [Fact]
    public void TheNameAfterThePlusSignIsUntouched()
    {
        var names = BaseFonts(Save(KernelDocument(PdfConformance.PdfA2b, Lines(Faces))));
        Assert.Equal(["LiberationSans", "LiberationSans-Bold", "LiberationSerif", "LiberationMono-Bold"],
            names.Select(n => n[7..]));
    }

    [Fact]
    public void AFileWithNoClaimKeepsOneTagForTwoFaces()
    {
        // ISO 32000-2, 9.9.2: only different subsets of the SAME font need different tags, and the
        // file is PDF 2.0. The bytes are pinned in FontFlagAndTagByteIdentityTests.
        var tags = Tags(PdfConformance.None, Standard14.Helvetica, Standard14.HelveticaBold);
        Assert.Equal(2, tags.Count);
        Assert.Equal(tags[0], tags[1]);
    }

    [Theory]
    [MemberData(nameof(Pdf17Claims))]
    public void TheSameFontsAndGlyphsGiveTheSameTagsOnEverySave(PdfConformance claim)
    {
        var first = BaseFonts(Save(KernelDocument(claim, Lines(Faces))));
        var second = BaseFonts(Save(KernelDocument(claim, Lines(Faces))));
        Assert.Equal(first, second);
    }

    [Fact]
    public void TheClaimDoesNotChangeTheTags()
    {
        var a2b = Tags(PdfConformance.PdfA2b, Faces);
        Assert.Equal(a2b, Tags(PdfConformance.PdfA2u, Faces));
        Assert.Equal(a2b, Tags(PdfConformance.PdfA2a, Faces));
        Assert.Equal(a2b, Tags(PdfConformance.PdfUA1, Faces));
    }

    [Fact]
    public void ALinearizedFileGetsTheSameDistinctTags()
    {
        var doc = KernelDocument(PdfConformance.PdfA2b, Lines(Faces));
        doc.Linearize = true;
        var tags = BaseFonts(Save(doc)).Select(n => n[..6]).ToList();
        Assert.Equal(4, tags.Distinct().Count());
        Assert.Equal(Tags(PdfConformance.PdfA2b, Faces), tags);
    }

    [Fact]
    public void TheTagsOfTheDescriptorTheCidFontAndTheType0FontAgree()
    {
        using var pdf = new Pdf(Save(KernelDocument(PdfConformance.PdfA2b, Lines(Faces))));
        foreach (var f in EmbeddedFonts(pdf))
        {
            var type0 = BaseFont(f.Type0);
            Assert.Equal(type0, BaseFont(f.CidFont));
            Assert.Equal(type0, Assert.IsType<PdfName>(f.Descriptor.Get(N("FontName"))).Value);
        }
    }

    [Fact]
    public void ARenamedTagDependsOnTheFontProgramNotOnlyTheGlyphIds()
    {
        // Two programs, the same glyph ids, the same taken set: the derived tags differ from the glyph-set
        // tag and from each other, which is what the font hash in the input gives.
        var sans = new TrueTypeFontEmbedder(Standard14Substitutes.GetFontProgram(Standard14.Helvetica), "TT1");
        var bold = new TrueTypeFontEmbedder(Standard14Substitutes.GetFontProgram(Standard14.HelveticaBold), "TT2");
        foreach (var e in new[] { sans, bold })
            foreach (var c in "Hello")
                e.GetGlyphId(c);
        var glyphSetTag = sans.ChooseSubsetTag([], "A");
        Assert.Equal(glyphSetTag, bold.ChooseSubsetTag([], "B"));

        var taken = new HashSet<string> { glyphSetTag };
        var renamedSans = sans.ChooseSubsetTag(taken, "hash-of-sans");
        var renamedBold = bold.ChooseSubsetTag(taken, "hash-of-bold");
        Assert.NotEqual(glyphSetTag, renamedSans);
        Assert.NotEqual(glyphSetTag, renamedBold);
        Assert.NotEqual(renamedSans, renamedBold);
        Assert.Matches("^[A-Z]{6}$", renamedSans);

        // The same input again gives the same tag; a taken derived tag makes the counter run on.
        Assert.Equal(renamedSans, sans.ChooseSubsetTag(taken, "hash-of-sans"));
        var next = sans.ChooseSubsetTag([glyphSetTag, renamedSans], "hash-of-sans");
        Assert.DoesNotContain(next, new[] { glyphSetTag, renamedSans });
    }

    [Fact]
    public void ARenamedCffSubsetIsNamedLikeItsProgram()
    {
        // 9.7.4.1 / Table 117: the BaseFont of a CFF CIDFont is the program's own font name. The program's name
        // is rebuilt by the subsetter, so it must take the tag the document chose, not its own hash.
        var embedder = new TrueTypeFontEmbedder(SourceSans, "TT1");
        foreach (var c in SourceSansText)
            embedder.GetGlyphId(c);
        var glyphSetTag = embedder.ChooseSubsetTag([], "x");
        var renamed = embedder.ChooseSubsetTag([glyphSetTag], "hash-of-source-sans");
        Assert.NotEqual(glyphSetTag, renamed);

        var program = SfntFont.Parse(Inflated(embedder.BuildFontFileStream())).GetTableBytes(new Tag("CFF ")).ToArray();
        var cidFont = embedder.BuildCidFontDictionary(new PdfIndirectReference(1));
        var baseFont = Assert.IsType<PdfName>(cidFont.Get(PdfName.BaseFont)).Value;
        Assert.StartsWith(renamed + "+", baseFont, StringComparison.Ordinal);
        Assert.Equal(baseFont, CffName(program));
    }

    private static byte[] SourceSansCopy => EmbeddedFontFixtures.WithTables(
        SourceSans, add: new Dictionary<string, byte[]> { ["zzzz"] = [1, 2, 3, 4] });

    private static PdfDocument TwoCffPrograms() =>
        KernelDocument(PdfConformance.PdfA2b, (SourceSans, "Hello \u00E9"), (SourceSansCopy, "Hello \u00E9"));

    private static void AssertEachCffProgramIsNamedLikeItsFont(byte[] saved)
    {
        using var pdf = new Pdf(saved);
        var fonts = EmbeddedFonts(pdf);
        Assert.Equal(2, fonts.Count);
        Assert.NotEqual(BaseFont(fonts[0].Type0)[..6], BaseFont(fonts[1].Type0)[..6]);
        foreach (var f in fonts)
        {
            var cff = SfntFont.Parse(f.ProgramBytes).GetTableBytes(new Tag("CFF ")).ToArray();
            Assert.Equal(BaseFont(f.CidFont), CffName(cff));
        }
    }

    [Fact]
    public void TwoCffProgramsThatShareGlyphIdsAreEachNamedLikeTheirProgramInASavedFile()
    {
        // The embedder tests cannot see the order of calls in the save loop: the tag has to be chosen
        // before the file stream is built, or the program keeps the glyph-set tag and /BaseFont does not.
        AssertEachCffProgramIsNamedLikeItsFont(Save(TwoCffPrograms()));
    }

    [Fact]
    public void TwoCffProgramsThatShareGlyphIdsAreEachNamedLikeTheirProgramInASignablePdf()
    {
        AssertEachCffProgramIsNamedLikeItsFont(
            TwoCffPrograms().PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned }));
    }

    [Fact]
    public void PrepareForSigningGivesTheFourFacesTheTagsSaveWrites()
    {
        var saved = BaseFonts(Save(KernelDocument(PdfConformance.PdfA2b, Lines(Faces))));
        var signable = BaseFonts(
            KernelDocument(PdfConformance.PdfA2b, Lines(Faces))
                .PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned }));
        Assert.Equal(4, signable.Select(n => n[..6]).Distinct().Count());
        Assert.Equal(saved, signable);
    }

    // A CFF that does not parse is embedded whole, so its name carries no tag.
    private static byte[] WholeSourceSans => EmbeddedFontFixtures.WithTables(
        SourceSans, add: new Dictionary<string, byte[]> { ["CFF "] = [1, 2, 3] });

    private static byte[] Written(PdfDocument document, bool signable) => signable
        ? document.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned })
        : Save(document);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFontEmbeddedWholeIsNamedAndFlaggedAfterItsProgramIsBuilt(bool signable)
    {
        // The fallback to the whole program is found while the file stream is built. A descriptor built
        // before it carries a tag /BaseFont does not, and the subset's flags.
        using var pdf = new Pdf(Written(KernelDocument(PdfConformance.None, (WholeSourceSans, "Hello")), signable));
        var font = Assert.Single(EmbeddedFonts(pdf));
        var baseFont = BaseFont(font.CidFont);

        Assert.DoesNotContain("+", baseFont, StringComparison.Ordinal);
        Assert.Equal(baseFont, Assert.IsType<PdfName>(font.Descriptor.Get(N("FontName"))).Value);
        Assert.Equal(4, Assert.IsType<PdfInteger>(font.Descriptor.Get(N("Flags"))).Value); // Symbolic
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFontEmbeddedWholeTakesNoTagFromALaterSubsetWithTheSameGlyphIds(bool signable)
    {
        var alone = BaseFonts(Written(KernelDocument(PdfConformance.PdfA2b, (SourceSans, "Hello")), signable));
        var after = BaseFonts(Written(
            KernelDocument(PdfConformance.PdfA2b, (WholeSourceSans, "Hello"), (SourceSans, "Hello")), signable));

        Assert.Equal(2, after.Count);
        Assert.DoesNotContain("+", after[0], StringComparison.Ordinal);
        Assert.Equal(Assert.Single(alone), after[1]);
    }

    [Fact]
    public void TheTagLoopEndsInAnExceptionNamingTheFontOnceItsFirstThousandDerivedTagsAreTaken()
    {
        // Each call takes the first derived tag not yet taken, so after a thousand calls the counters
        // 0 to 999 are all in the set and the next attempt has nowhere to go.
        var embedder = new TrueTypeFontEmbedder(SourceSans, "TT1");
        foreach (var c in "Hello") embedder.GetGlyphId(c);
        var taken = new HashSet<string> { embedder.ChooseSubsetTag([], "x") };
        for (var i = 0; i < 1000; i++)
            Assert.True(taken.Add(embedder.ChooseSubsetTag(taken, "hash")));
        var ex = Assert.Throws<InvalidOperationException>(() => embedder.ChooseSubsetTag(taken, "hash"));
        Assert.Contains(embedder.PostScriptName, ex.Message, StringComparison.Ordinal);
    }

    // The program as a reader would decode it: the stream written out, then inflated.
    private static byte[] Inflated(PdfStream stream)
    {
        using var ms = new MemoryStream();
        stream.WriteTo(new PdfWriter(ms));
        var bytes = ms.ToArray();
        var text = Encoding.Latin1.GetString(bytes);
        var start = text.IndexOf("stream\n", StringComparison.Ordinal) + "stream\n".Length;
        var end = text.LastIndexOf("\nendstream", StringComparison.Ordinal);
        using var zlib = new System.IO.Compression.ZLibStream(new MemoryStream(bytes, start, end - start), System.IO.Compression.CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        return output.ToArray();
    }

    private const string SourceSansText = "Hello \u00E9";

    private static string CffName(byte[] cff)
    {
        var header = cff[2];
        var count = (cff[header] << 8) | cff[header + 1];
        var offSize = cff[header + 2];
        int Offset(int i)
        {
            var v = 0;
            for (var k = 0; k < offSize; k++)
                v = (v << 8) | cff[header + 3 + (offSize * i) + k];
            return v;
        }

        Assert.Equal(1, count);
        var dataStart = header + 3 + (offSize * (count + 1)) - 1;
        return Encoding.Latin1.GetString(cff, dataStart + Offset(0), Offset(1) - Offset(0));
    }
}
