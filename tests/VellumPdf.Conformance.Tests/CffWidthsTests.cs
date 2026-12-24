// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using VellumPdf.Canvas;
using VellumPdf.Conformance.Rules.Fonts;
using VellumPdf.Conformance.Tests.Fonts;
using VellumPdf.Document;
using VellumPdf.Fonts.Cff;
using Xunit;

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// Unit tests for CffWidths. Verifies that the advance widths returned by
/// TryGetWidth are in PDF 1/1000 text-space units, not raw charstring-space units, and that a
/// non-default FontMatrix (e.g. a 2000-unit em with matrix[0] = 0.0005) is applied correctly.
/// </summary>
public sealed class CffWidthsTests
{
    // A synthetic CFF with two glyphs:
    //   GID 0 (.notdef): endchar only — uses defaultWidthX = 0.
    //   GID 1 (test):    raw advance 1000 charstring units (width operand 1000 + endchar).
    // The Top DICT carries FontMatrix [0.0005 0 0 0.0005 0 0] (2000-unit em).
    // Expected PDF width for GID 1: 1000 * 0.0005 * 1000 = 500.
    //
    // A standard 1000-unit em CFF (no FontMatrix in Top DICT) would return width = 1000 for GID 1.
    //
    // CFF layout (50 bytes total):
    //   [0]  CFF header: 01 00 04 01
    //   [4]  Name INDEX: 1 entry "Test"
    //   [13] Top DICT INDEX: 1 entry with FontMatrix op + CharStrings op
    //   [36] String INDEX: empty
    //   [38] Global Subr INDEX: empty
    //   [40] CharStrings INDEX: 2 glyphs
    private static readonly byte[] s_cff2000Em = BuildSynthCff(withFontMatrix: true);
    private static readonly byte[] s_cff1000Em = BuildSynthCff(withFontMatrix: false);

    [Fact]
    public void TryGetWidth_StandardEm_RawWidthPassedThrough()
    {
        // Without a FontMatrix, scale defaults to 1.0; raw width 1000 → PDF width 1000.
        var font = CffFont.Parse(s_cff1000Em);
        Assert.True(CffWidths.TryCreate(font, out var cw) && cw is not null);

        Assert.True(cw!.TryGetWidth(1, out var w));
        Assert.True(Math.Abs(w - 1000.0) <= 0.5,
            $"Standard-em width: expected ≈1000, got {w}");
    }

    [Fact]
    public void TryGetWidth_NonDefaultFontMatrix_ScalesWidthToPdfUnits()
    {
        // FontMatrix [0.0005 …] → scale 0.5; raw width 1000 → PDF width 500.
        var font = CffFont.Parse(s_cff2000Em);
        Assert.True(CffWidths.TryCreate(font, out var cw) && cw is not null);

        Assert.True(cw!.TryGetWidth(1, out var w));
        Assert.True(Math.Abs(w - 500.0) <= 0.5,
            $"2000-em scaled width: expected ≈500, got {w}");
    }

    [Fact]
    public void TryGetWidth_Notdef_ReturnsDefaultWidth()
    {
        // GID 0 (.notdef) has an empty-stack endchar; both nominalWidth and defaultWidth are 0,
        // so the result must be 0 regardless of the FontMatrix scale.
        var font = CffFont.Parse(s_cff2000Em);
        Assert.True(CffWidths.TryCreate(font, out var cw) && cw is not null);

        Assert.True(cw!.TryGetWidth(0, out var w));
        Assert.Equal(0.0, w);
    }

    // TN 5177, 3.1 and 4.1 note 4: the width is one operand more than the first stack-clearing
    // operator takes. defaultWidthX is 500 and nominalWidthX 100, so a width operand of 7 is 107.
    [Theory]
    [InlineData("1 2 hstem", 500)]
    [InlineData("7 1 2 hstem", 107)]
    [InlineData("1 2 vstem", 500)]
    [InlineData("7 1 2 vstem", 107)]
    [InlineData("1 2 3 4 hstemhm", 500)]
    [InlineData("7 1 2 3 4 hstemhm", 107)]
    [InlineData("1 2 vstemhm", 500)]
    [InlineData("7 1 2 vstemhm", 107)]
    [InlineData("hintmask", 500)]
    [InlineData("7 hintmask", 107)]
    [InlineData("1 2 hintmask", 500)] // the vstem operator is left unwritten
    [InlineData("7 1 2 hintmask", 107)]
    [InlineData("1 2 cntrmask", 500)]
    [InlineData("7 1 2 cntrmask", 107)]
    [InlineData("1 2 rmoveto", 500)]
    [InlineData("7 1 2 rmoveto", 107)]
    [InlineData("1 hmoveto", 500)]
    [InlineData("7 1 hmoveto", 107)]
    [InlineData("1 vmoveto", 500)]
    [InlineData("7 1 vmoveto", 107)]
    [InlineData("endchar", 500)]
    [InlineData("7 endchar", 107)]
    [InlineData("1 2 3 4 endchar", 500)]
    [InlineData("7 1 2 3 4 endchar", 107)]
    [InlineData("7 1 endchar", 107)]
    [InlineData("7 1 2 endchar", 107)]
    // Arithmetic is counted: add, sub, mul, div and drop take one operand off, abs, neg and sqrt
    // none, and random adds one.
    [InlineData("7 1 2 add 3 rmoveto", 107)]
    [InlineData("1 2 add 3 rmoveto", 500)]
    [InlineData("7 1 2 add rmoveto", 500)]
    [InlineData("7 1 2 sub 3 rmoveto", 107)]
    [InlineData("7 1 2 mul 3 rmoveto", 107)]
    [InlineData("7 1 2 div 3 rmoveto", 107)]
    [InlineData("7 1 drop 1 2 rmoveto", 107)]
    [InlineData("7 1 abs 2 rmoveto", 107)]
    [InlineData("7 1 neg 2 rmoveto", 107)]
    [InlineData("7 1 sqrt 2 rmoveto", 107)]
    [InlineData("7 1 random rmoveto", 107)]
    [InlineData("1 random rmoveto", 500)]
    // A charstring that ends without an operator, or inside a number.
    [InlineData("7 1 2", 500)]
    [InlineData("7 cut", 500)]
    [InlineData("dotsection endchar", 500)]
    [InlineData("-7.5 endchar", 92.5)]
    public void TheWidthIsReadByTheNumberOfOperands(string charstring, double expected)
    {
        var widths = Widths(Cff(Charstring(charstring), Int(500), Int(100)));

        Assert.True(widths.TryGetWidth(0, out var width));
        Assert.Equal(expected, width);
    }

    [Theory]
    [InlineData("callsubr")]
    [InlineData("7 1 callsubr")]
    [InlineData("7 1 callgsubr")]
    [InlineData("7 1 add 1 2 rmoveto")] // the width operand is a sum
    [InlineData("7 neg endchar")]
    [InlineData("random 1 2 rmoveto")]
    [InlineData("add endchar")]
    [InlineData("7 1 dup rmoveto")]
    [InlineData("7 lone12")]
    [InlineData("7 1 2 rlineto endchar")]
    public void AWidthThatCannotBeToldIsNotJudged(string charstring)
    {
        var widths = Widths(Cff(Charstring(charstring), Int(500), Int(100)));

        Assert.False(widths.TryGetWidth(0, out _));
    }

    [Theory]
    [InlineData("endchar", 500.5)]
    [InlineData("7 endchar", 107.25)]
    public void ADefaultAndANominalWidthWrittenAsRealsAreRead(string charstring, double expected)
    {
        var widths = Widths(Cff(Charstring(charstring), Real("500.5"), Real("100.25")));

        Assert.True(widths.TryGetWidth(0, out var width));
        Assert.Equal(expected, width);
    }

    [Theory]
    [InlineData("5E2", "1E2", "7 endchar", 107)]
    [InlineData("5E2", "1E2", "endchar", 500)]
    [InlineData("-5E1", "1E2", "endchar", -50)]
    [InlineData("5E-1", "1E2", "endchar", 0.5)]
    [InlineData("500", "100.2500000000000000000000000000000000", "7 endchar", 107.25)]
    public void RealsWithASignAnExponentOrManyDigitsAreRead(
        string defaultWidth, string nominalWidth, string charstring, double expected)
    {
        var widths = Widths(Cff(Charstring(charstring), Real(defaultWidth), Real(nominalWidth)));

        Assert.True(widths.TryGetWidth(0, out var width));
        Assert.Equal(expected, width);
    }

    [Fact]
    public void AWidthOutsideTheIntRangeIsNoWidth()
    {
        var widths = Widths(Cff(Charstring("endchar"), Real("1E40"), Int(0)));

        Assert.False(widths.TryGetWidth(0, out _));
    }

    // TN 5176, section 15: a Private DICT may have length 0. The Font DICT's matrix still counts.
    [Theory]
    [InlineData("1", "0.001", "500 endchar", 500)]
    [InlineData(null, "0.00048828125", "1024 endchar", 500)]
    public void AFontDictWithAnEmptyPrivateDictKeepsItsMatrix(
        string? top, string fontDict, string charstring, double expected)
    {
        var widths = Widths(Cff(
            Charstring(charstring), Int(0), Int(0), cidKeyed: true, top, fontDict, emptyPrivate: true));

        Assert.True(widths.TryGetWidth(0, out var width));
        Assert.Equal(expected, width, 6);
    }

    [Fact]
    public void EachFontDictScalesItsOwnGlyphs()
    {
        var widths = Widths(Cff(
            Charstring("endchar"), Int(1000), Int(0), cidKeyed: true, null, "0.001", secondFontDictMatrix: "0.0005"));

        Assert.True(widths.TryGetWidth(0, out var first));
        Assert.True(widths.TryGetWidth(1, out var second));
        Assert.Equal(1000, first, 6);
        Assert.Equal(500, second, 6);
    }

    // The FontMatrix of the Top DICT and of the Font DICT, absent or with this first element. The
    // default width is 1000 charstring units. A matrix below 0.1 scales an em. A name-keyed font takes
    // the Top DICT's, or 1000 units per em. CID-keyed: one written alone is taken with 0.001 unless it
    // scales an em; two are multiplied, but 0.001 is passed over beside one that scales an em.
    [Theory]
    [InlineData(false, null, null, 1000)]
    [InlineData(false, "1", null, 1000000)]
    [InlineData(false, "0.9", null, 900000)]
    [InlineData(false, "0.001", null, 1000)]
    [InlineData(false, "0.0005", null, 500)]
    [InlineData(true, null, null, 1000)]
    [InlineData(true, null, "1", 1000)]
    [InlineData(true, null, "0.9", 900)]
    [InlineData(true, null, "0.001", 1000)]
    [InlineData(true, null, "0.0005", 500)]
    [InlineData(true, "1", null, 1000)]
    [InlineData(true, "1", "1", 1000000)]
    [InlineData(true, "1", "0.9", 900000)]
    [InlineData(true, "1", "0.001", 1000)]
    [InlineData(true, "1", "0.0005", 500)]
    [InlineData(true, "0.9", null, 900)]
    [InlineData(true, "0.9", "1", 900000)]
    [InlineData(true, "0.9", "0.9", 810000)]
    [InlineData(true, "0.9", "0.001", 900)]
    [InlineData(true, "0.9", "0.0005", 450)]
    [InlineData(true, "0.001", null, 1000)]
    [InlineData(true, "0.001", "1", 1000)]
    [InlineData(true, "0.001", "0.9", 900)]
    [InlineData(true, "0.001", "0.001", 1000)]
    [InlineData(true, "0.001", "0.0005", 500)]
    [InlineData(true, "0.0005", null, 500)]
    [InlineData(true, "0.0005", "1", 500)]
    [InlineData(true, "0.0005", "0.9", 450)]
    [InlineData(true, "0.0005", "0.001", 500)]
    [InlineData(true, "0.0005", "0.0005", 0.25)]
    // 2048 units per em, 0.001 in single precision, a long real, and a first element of 0.
    [InlineData(true, null, "0.00048828125", 488.28125)]
    [InlineData(true, "0.00048828125", null, 488.28125)]
    [InlineData(true, "1", "0.00048828125", 488.28125)]
    [InlineData(true, "0.001", "0.001000000047", 1000)]
    [InlineData(true, "0.00048828125000000000000000000000000", null, 488.28125)]
    [InlineData(true, "0", "0.0005", 500)]
    [InlineData(true, "0.0005", "0", 500)]
    public void TheFontMatricesScaleTheWidth(bool cidKeyed, string? top, string? fontDict, double expected)
    {
        var widths = Widths(Cff(Charstring("endchar"), Int(1000), Int(0), cidKeyed, top, fontDict));

        Assert.True(widths.TryGetWidth(0, out var width));
        Assert.Equal(expected, width, 6);
    }

    [Theory]
    [InlineData(".", "500")] // the matrix
    [InlineData(null, ".")] // defaultWidthX
    public void AnUnreadableRealGivesNoWidth(string? matrix, string defaultWidth)
    {
        var widths = Widths(Cff(
            Charstring("endchar"), Real(defaultWidth), Int(0), cidKeyed: false, topMatrix: matrix));

        Assert.False(widths.TryGetWidth(0, out _));
    }

    // TN 5177, Appendix B: the argument stack holds 48.
    [Theory]
    [InlineData(48, " endchar", true)]
    [InlineData(49, " endchar", false)]
    [InlineData(48, "", true)]
    [InlineData(49, "", false)]
    public void MoreOperandsThanTheStackHoldsAreNotJudged(int operands, string ending, bool judged)
    {
        var charstring = string.Join(' ', Enumerable.Repeat("7", operands)) + ending;
        var widths = Widths(Cff(Charstring(charstring), Int(500), Int(100)));

        Assert.Equal(judged, widths.TryGetWidth(0, out _));
    }

    // Source Sans 3 has defaultWidthX 0 and nominalWidthX 467. U+0302 is glyph 2306, a mark of no
    // advance, and its charstring starts with the two operands of a stem hint and no width.
    [Fact]
    public void EveryWidthReadFromSourceSansIsTheAdvanceInHmtx()
    {
        var font = CmapFormat12Tests.LoadAsset("SourceSans3-ExtraLight.otf");
        var widths = Widths(Table(font, "CFF ").ToArray());
        var hmtx = Table(font, "hmtx").ToArray();
        var metrics = BinaryPrimitives.ReadUInt16BigEndian(Table(font, "hhea")[34..]);
        int Advance(int gid) => BinaryPrimitives.ReadUInt16BigEndian(hmtx.AsSpan(4 * Math.Min(gid, metrics - 1)));

        Assert.True(widths.TryGetWidth(2306, out var circumflex));
        Assert.Equal(0.0, circumflex);
        Assert.Equal(0, Advance(2306));

        var judged = 0;
        var wrong = new List<int>();
        for (var gid = 0; gid < widths.GlyphCount; gid++)
        {
            if (!widths.TryGetWidth(gid, out var width))
                continue;
            judged++;
            if (width != Advance(gid))
                wrong.Add(gid);
        }

        Assert.Equal(786, judged);
        Assert.Empty(wrong);
    }

    // The library writes /W from hmtx. With the advance of U+0302 changed there, /W and the CFF
    // program disagree; unchanged, they agree.
    [Theory]
    [InlineData(null, false)]
    [InlineData(500, true)]
    public void AWidthFindingStandsOnlyForAWrongW(int? hmtxAdvance, bool finding)
    {
        var program = CmapFormat12Tests.LoadAsset("SourceSans3-ExtraLight.otf");
        if (hmtxAdvance is { } advance)
            BinaryPrimitives.WriteUInt16BigEndian(Table(program, "hmtx")[(4 * 2306)..], (ushort)advance);

        using var doc = new PdfDocument { Conformance = VellumPdf.Document.PdfConformance.PdfA2u, Language = "en-US" };
        doc.Info.Title = "CFF default width";
        var page = doc.AddPage();
        var font = doc.UseTrueTypeFont(program);
        doc.RegisterEmbeddedFontUsage(page, font);
        var canvas = new PdfCanvas(page);
        canvas.BeginText().SetFontByName(font.ResourceName, 12).SetTextMatrix(1, 0, 0, 1, 72, 700);
        var ids = new ushort[1];
        font.GetGlyphIds("\u0302", ids);
        Assert.Equal(2306, ids[0]);
        canvas.ShowGlyphs(ids).EndText();
        canvas.Finish();
        using var ms = new MemoryStream();
        doc.Save(ms);

        var rules = PdfPreflight.Validate(ms.ToArray(), VellumPdf.Conformance.PdfConformance.PdfA2U).Assertions.Select(a => a.RuleId);

        Assert.Equal(finding, rules.Contains("ISO19005-2:6.2.11.5-glyph-width"));
    }

    // The bytes of one table of an sfnt.
    private static Span<byte> Table(byte[] font, string tag)
    {
        for (var record = 12; ; record += 16)
        {
            if (Encoding.ASCII.GetString(font, record, 4) != tag)
                continue;
            var offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            return font.AsSpan(offset, length);
        }
    }

    private static CffWidths Widths(byte[] cff)
    {
        Assert.True(CffWidths.TryCreate(CffFont.Parse(cff), out var widths) && widths is not null);
        return widths!;
    }

    // TN 5176 and TN 5177: numbers in the three byte form, and the operators by name.
    private static byte[] Charstring(string text)
    {
        var bytes = new List<byte>();
        foreach (var token in text.Split(' '))
        {
            byte[] op = token switch
            {
                "hstem" => [1],
                "vstem" => [3],
                "vmoveto" => [4],
                "rlineto" => [5],
                "callsubr" => [10],
                "dotsection" => [12, 0],
                "abs" => [12, 9],
                "add" => [12, 10],
                "sub" => [12, 11],
                "div" => [12, 12],
                "neg" => [12, 14],
                "drop" => [12, 18],
                "random" => [12, 23],
                "mul" => [12, 24],
                "sqrt" => [12, 26],
                "dup" => [12, 27],
                "lone12" => [12],
                "cut" => [28],
                "endchar" => [14],
                "hstemhm" => [18],
                "hintmask" => [19, 0],
                "cntrmask" => [20, 0],
                "rmoveto" => [21],
                "hmoveto" => [22],
                "vstemhm" => [23],
                "callgsubr" => [29],
                _ => [],
            };
            if (op.Length > 0)
            {
                bytes.AddRange(op);
            }
            else if (token.Contains('.'))
            {
                var fixedPoint = (int)(double.Parse(token, CultureInfo.InvariantCulture) * 65536);
                bytes.Add(255);
                bytes.AddRange([(byte)(fixedPoint >> 24), (byte)(fixedPoint >> 16), (byte)(fixedPoint >> 8), (byte)fixedPoint]);
            }
            else
            {
                bytes.AddRange(Int(int.Parse(token, CultureInfo.InvariantCulture)));
            }
        }

        return [.. bytes];
    }

    private static byte[] Int(int v) => [28, (byte)(v >> 8), (byte)v];

    // TN 5176, Table 5: a real in nibbles, ended by 0xF.
    private static byte[] Real(string text)
    {
        var nibbles = new List<int>();
        for (var i = 0; i < text.Length; i++)
        {
            var negativeExponent = text[i] == 'E' && text[i + 1] == '-';
            nibbles.Add(text[i] switch
            {
                '.' => 0xA,
                'E' => negativeExponent ? 0xC : 0xB,
                '-' => 0xE,
                var digit => digit - '0',
            });
            if (negativeExponent)
                i++;
        }

        nibbles.Add(0xF);
        if (nibbles.Count % 2 == 1)
            nibbles.Add(0xF);
        return [30, .. nibbles.Chunk(2).Select(p => (byte)((p[0] << 4) | p[1]))];
    }

    // A CFF of one glyph, or of two, with a Font DICT each where it is CID-keyed. Offsets are written in the five byte form, so the sizes do not move.
    internal static byte[] Cff(
        byte[] charstring, byte[] defaultWidth, byte[] nominalWidth,
        bool cidKeyed = false, string? topMatrix = null, string? fontDictMatrix = null,
        string? secondFontDictMatrix = null, bool emptyPrivate = false, bool twoGlyphs = false)
    {
        static byte[] Index(params byte[][] entries)
        {
            if (entries.Length == 0)
                return [0, 0];
            var o = new List<byte> { 0, (byte)entries.Length, 2 };
            var at = 1;
            o.AddRange([0, 1]);
            foreach (var e in entries)
            {
                at += e.Length;
                o.AddRange([(byte)(at >> 8), (byte)at]);
            }

            foreach (var e in entries)
                o.AddRange(e);
            return [.. o];
        }

        static byte[] Offset(int v) => [29, (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];
        static byte[] Matrix(string? a) => a is null
            ? []
            : [.. Real(a), .. Int(0), .. Int(0), .. Real(a), .. Int(0), .. Int(0), 12, 7];

        byte[] header = [1, 0, 4, 2];
        var name = Index("WidthTest"u8.ToArray());
        byte[] privateDict = emptyPrivate ? [] : [.. defaultWidth, 20, .. nominalWidth, 21];
        var two = twoGlyphs || secondFontDictMatrix is not null;
        var charStrings = two ? Index(charstring, charstring) : Index(charstring);
        byte[] fdSelect = !cidKeyed ? [] : two ? [0, 0, 1] : [0, 0]; // format 0

        byte[] FontDict(string? matrix, int privateAt) =>
            [.. Matrix(matrix), .. Offset(privateDict.Length), .. Offset(privateAt), 18];

        byte[] FontDicts(int privateAt) => !cidKeyed
            ? []
            : two
                ? Index(FontDict(fontDictMatrix, privateAt), FontDict(secondFontDictMatrix, privateAt))
                : Index(FontDict(fontDictMatrix, privateAt));

        byte[] Top(int charStringsAt, int privateAt, int fdArrayAt, int fdSelectAt) => cidKeyed
            ?
            [
                .. Int(0), .. Int(0), .. Int(0), 12, 30, // ROS
                .. Matrix(topMatrix), .. Offset(charStringsAt), 17,
                .. Offset(fdArrayAt), 12, 36, .. Offset(fdSelectAt), 12, 37,
            ]
            : [.. Matrix(topMatrix), .. Offset(charStringsAt), 17, .. Offset(privateDict.Length), .. Offset(privateAt), 18];

        var charStringsAt = header.Length + name.Length + Index(Top(0, 0, 0, 0)).Length + 2 + 2;
        var privateAt = charStringsAt + charStrings.Length;
        var fdSelectAt = privateAt + privateDict.Length;
        var fdArrayAt = fdSelectAt + fdSelect.Length;
        return
        [
            .. header, .. name, .. Index(Top(charStringsAt, privateAt, fdArrayAt, fdSelectAt)), .. Index(), .. Index(),
            .. charStrings, .. privateDict, .. fdSelect, .. FontDicts(privateAt),
        ];
    }

    // Builds a minimal but valid CFF binary with 2 glyphs and either a 2000-unit-em FontMatrix
    // (matrix[0]=0.0005, scale=0.5) or no FontMatrix (defaults to standard 1000-em, scale=1.0).
    private static byte[] BuildSynthCff(bool withFontMatrix)
    {
        // CharStrings:
        //   GID 0: [0E] (endchar — defaultWidthX = 0)
        //   GID 1: [FA 7C 0E] (integer 1000 + endchar — raw advance = 1000)
        // Integer 1000 in CFF two-byte encoding: (b0-247)*256 + b1 + 108 = 1000
        //   → b0=250 (FA), b1=(1000-108-768)=124 (7C). Check: (250-247)*256+124+108=768+124+108=1000 ✓
        byte[] csGid0 = [0x0E];
        byte[] csGid1 = [0xFA, 0x7C, 0x0E];

        // CFF real 0.0005 in nibble encoding:
        //   Lead byte: 0x1E (= 30 decimal, the CFF real-number marker per TN 5176 §4).
        //   Nibbles: 0, '.', 0, 0, 0, 5, end, end → bytes: 0x1E 0x0A 0x00 0x05 0xFF
        byte[] real0005 = [0x1E, 0x0A, 0x00, 0x05, 0xFF];
        byte intZero = 0x8B; // CFF integer 0 (139 → 139-139=0)

        // Build FontMatrix operands + op when requested.
        // [0.0005 0 0 0.0005 0 0] op 12 7 = 5+1+1+5+1+1+2 = 16 bytes
        byte[] fontMatrixBytes = withFontMatrix
            ? [.. real0005, intZero, intZero, .. real0005, intZero, intZero, 0x0C, 0x07]
            : [];

        // CharStrings INDEX is placed at the end of the header sections (computed below).
        // Layout: header(4) + NameIdx(9) + TopDictIdx + StringIdx(2) + GlobalSubrIdx(2) + CharStrIdx(10)
        // TopDictIdx = 5 (fixed header) + topDictBody bytes
        // topDictBody = fontMatrixBytes.Length + 1 (CharStrings int) + 1 (op 17)
        // But the CharStrings int size depends on the offset value — see below.
        // We know all section sizes except TopDictIdx, which depends on the CharStrings int size.
        // The CharStrings offset = 4+9 + topDictIdxSize + 2 + 2.
        // topDictIdxSize = 5 + topDictBody.Length.
        // topDictBody.Length = fontMatrixBytes.Length + intSize + 1.
        // intSize = 1 if value in [32,246] (i.e. decoded value in [-107,107]), else 2.
        // We know the value will be in the range [40,60], which is in [32,246], so intSize=1.
        // Therefore: topDictBody.Length = fontMatrixBytes.Length + 2.
        // topDictIdxSize = 5 + fontMatrixBytes.Length + 2 = 7 + fontMatrixBytes.Length.
        // CharStrings offset = 4+9 + 7+fontMatrixBytes.Length + 2 + 2
        //                    = 24 + fontMatrixBytes.Length.
        var charStrOffset = 24 + fontMatrixBytes.Length;

        // Verify the assumption that charStrOffset fits in a 1-byte CFF integer ([32,246] range
        // encodes values [-107, 107]; for values [108,363] range 247-250 is used — but offsets up
        // to ~100 are in the 1-byte range by value+139).
        // Actually: byte b encodes b-139. So b=b0 encodes b0-139. For value V, b0=V+139.
        // The 1-byte range is b0 in [32,246], i.e. V in [-107, 107].
        // charStrOffset = 24 + fontMatrixBytes.Length ≤ 24+16=40, which is in [-107,107] ✓.
        if (charStrOffset < -107 || charStrOffset > 107)
            throw new InvalidOperationException($"CharStrings offset {charStrOffset} out of 1-byte CFF int range.");

        byte charStrOffsetByte = (byte)(charStrOffset + 139);

        // Top DICT body: FontMatrix (optional) + CharStrings offset + op
        byte[] topDictBody = [.. fontMatrixBytes, charStrOffsetByte, 0x11]; // 0x11 = op 17 (CharStrings)

        // Name INDEX (4-byte name "Test"):
        //   00 01       count = 1
        //   01          offSize = 1
        //   01 05       offsets [1, 5] (name is 4 bytes, so end-offset = 1+4 = 5)
        //   54 65 73 74 "Test"
        byte[] nameIdx = [0x00, 0x01, 0x01, 0x01, 0x05, 0x54, 0x65, 0x73, 0x74];

        // Top DICT INDEX:
        //   00 01            count = 1
        //   01               offSize = 1
        //   01 xx            offsets [1, 1+topDictBody.Length]
        //   <topDictBody>
        var topDictEnd = (byte)(1 + topDictBody.Length);
        byte[] topDictIdx = [0x00, 0x01, 0x01, 0x01, topDictEnd, .. topDictBody];

        // String INDEX (empty): 00 00
        byte[] stringIdx = [0x00, 0x00];

        // Global Subr INDEX (empty): 00 00
        byte[] globalSubrIdx = [0x00, 0x00];

        // CharStrings INDEX with 2 glyphs:
        //   00 02       count = 2
        //   01          offSize = 1
        //   01 02 05    offsets [1, 2, 5] (glyph 0 = 1 byte, glyph 1 = 3 bytes)
        //   0E          GID 0 charstring
        //   FA 7C 0E    GID 1 charstring
        byte[] charStrIdx =
        [
            0x00, 0x02,
            0x01,
            0x01, 0x02, 0x05,
            .. csGid0,
            .. csGid1,
        ];

        // CFF header: major=1, minor=0, hdrSize=4, offSize=1
        byte[] header = [0x01, 0x00, 0x04, 0x01];

        return [.. header, .. nameIdx, .. topDictIdx, .. stringIdx, .. globalSubrIdx, .. charStrIdx];
    }
}
