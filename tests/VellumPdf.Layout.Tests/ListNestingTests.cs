// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// List items nest to <see cref="ListItem.MaxNestingDepth"/> levels (#483), and a nested marker is
/// one the item's font encodes (#545). Every row reads the drawn text and its position back from
/// the content stream, so a level that is built and not drawn, or drawn at the wrong indent, fails.
/// </summary>
public sealed class ListNestingTests
{
    private const double Margin = 10;
    private const double Indent = 20;

    private static readonly TextStyle Nine = new() { FontRef = Standard14.Helvetica, FontSize = 9 };

    private static readonly string DejaVu = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");

    // A page wide enough that a chain of ListItem.MaxNestingDepth levels at 20 points an indent fits.
    private static Document NewDoc(double width = 2400, double height = 800) => new()
    {
        PageSize = new PdfRectangle(0, 0, width, height),
        Margins = new EdgeInsets(Margin),
    };

    private static byte[] Save(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static List<ContentStreamReadback.TextPlacement> Shown(byte[] pdf) =>
        ContentStreamReadback.TextPlacements(PdfTestUtil.DecompressAllFlatStreams(pdf));

    /// <summary>A chain of <paramref name="levels"/> items, each the only child of the one above.</summary>
    private static ListItem Chain(int levels, TextStyle? style = null)
    {
        ListItem? below = null;
        for (var level = levels - 1; level >= 0; level--)
        {
            var item = new ListItem($"L{level:00}", style);
            if (below is not null) item.AddChild(below);
            below = item;
        }

        return below!;
    }

    private static ListElement Single(ListItem top, ListStyle style = ListStyle.OrderedDecimal, double indent = Indent) =>
        new(style, [top]) { DefaultStyle = Nine, Indent = indent };

    private static IEnumerable<LayoutDiagnostic> Of(Document doc, LayoutDiagnosticCode code) =>
        doc.Diagnostics.Where(d => d.Code == code);

    private sealed class CallerRenderer : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => LayoutResult.Full(context.Area.WithHeight(1));

        public void Draw(DrawContext ctx)
        {
        }
    }

    // ── Depth ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(ListItem.MaxNestingDepth)]
    public void AChain_drawsEveryLevelOnce_inOrder_atItsMarkerAndTextIndent(int levels)
    {
        using var doc = NewDoc();
        doc.Add(Single(Chain(levels)));

        var shown = Shown(Save(doc));

        var labels = shown.Where(p => p.Text.StartsWith('L')).ToList();
        var markers = shown.Where(p => p.Text == "1.").ToList();
        Assert.Equal(Enumerable.Range(0, levels).Select(l => $"L{l:00}"), labels.Select(p => p.Text));
        Assert.Equal(levels, markers.Count);
        for (var level = 0; level < levels; level++)
        {
            // Level n + 1 starts its marker n indents in and its text one indent further.
            Assert.Equal(Margin + (level * Indent), markers[level].X, precision: 3);
            Assert.Equal(Margin + ((level + 1) * Indent), labels[level].X, precision: 3);
            Assert.Equal(markers[level].Y, labels[level].Y, precision: 3);
        }
    }

    [Fact]
    public void AChain_atTheBound_isCountedLevelByLevel()
    {
        using var doc = NewDoc();
        doc.Add(Single(Chain(ListItem.MaxNestingDepth)));

        var shown = Shown(Save(doc));

        // 100 lines of 10.8 points do not fit the 780 points of the page: the chain runs over two.
        var labels = shown.Where(p => p.Text.StartsWith('L')).ToList();
        Assert.Equal(ListItem.MaxNestingDepth, labels.Count);
        Assert.Contains(Enumerable.Range(1, labels.Count - 1), i => labels[i].Y > labels[i - 1].Y);
        Assert.Empty(doc.Diagnostics);
    }

    // ── The bound ────────────────────────────────────────────────────────────

    [Fact]
    public void AddChild_takesAnyChain_andAnyLoop_asItAlwaysDid()
    {
        var chain = Chain(ListItem.MaxNestingDepth + 50);
        var loop = new ListItem("loop");
        loop.AddChild(loop);

        Assert.Single(chain.Children!);
        Assert.Same(loop, Assert.Single(loop.Children!));
    }

    [Fact]
    public void OneLevelPastTheBound_isDrawnToTheBound_withOneReport_andStrictModeRefusesIt()
    {
        using var doc = NewDoc();
        doc.Add(Single(Chain(ListItem.MaxNestingDepth + 1)));

        var shown = Shown(Save(doc));

        Assert.Equal(
            Enumerable.Range(0, ListItem.MaxNestingDepth).Select(l => $"L{l:00}"),
            shown.Where(p => p.Text.StartsWith('L')).Select(p => p.Text));
        var report = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NestedListItemSkipped, report.Code);
        Assert.Equal(1, report.Count);
        Assert.Contains("levels a list lays out", report.Message, StringComparison.Ordinal);

        using var strict = NewDoc();
        strict.StrictDiagnostics = true;
        strict.Add(Single(Chain(ListItem.MaxNestingDepth + 1)));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(strict));
        Assert.Contains(nameof(LayoutDiagnosticCode.NestedListItemSkipped), ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AChainFarPastTheBound_costsOneReport_notOnePerItem()
    {
        using var doc = NewDoc();
        doc.Add(Single(Chain(ListItem.MaxNestingDepth + 400)));

        Save(doc);

        Assert.Equal(1, Assert.Single(doc.Diagnostics).Count);
    }

    [Fact]
    public void ASelfLoop_isDrawnAtLevelsOneAndTwo_itsRepeatAtLevelThreeIsReported_andStrictModeRefusesIt()
    {
        ListItem Build()
        {
            var a = new ListItem("alpha");
            a.AddChild(a);
            return a;
        }

        using var doc = NewDoc();
        doc.Add(Single(Build()));

        var shown = Shown(Save(doc));

        // The first two levels draw as they always did, so the item that is its own child is drawn
        // at both; its third appearance is the loop.
        Assert.Equal(["alpha", "alpha"], shown.Where(p => p.Text.Length > 1 && char.IsLetter(p.Text[0])).Select(p => p.Text));
        var report = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NestedListItemSkipped, report.Code);
        Assert.Equal(1, report.Count);
        Assert.Contains("its own ancestor", report.Message, StringComparison.Ordinal);

        using var strict = NewDoc();
        strict.StrictDiagnostics = true;
        strict.Add(Single(Build()));
        Assert.Throws<InvalidOperationException>(() => Save(strict));
    }

    [Fact]
    public void ATwoItemLoop_isDrawnToLevelTwo_itsRepeatAtLevelThreeIsReported_andStrictModeRefusesIt()
    {
        ListItem Build()
        {
            var a = new ListItem("alpha");
            var b = new ListItem("bravo");
            a.AddChild(b);
            b.AddChild(a);
            return a;
        }

        using var doc = NewDoc();
        doc.Add(Single(Build()));

        var shown = Shown(Save(doc));

        Assert.Equal(
            ["alpha", "bravo"],
            shown.Where(p => p.Text.Length > 1 && char.IsLetter(p.Text[0])).Select(p => p.Text));
        var report = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NestedListItemSkipped, report.Code);
        Assert.Equal(1, report.Count);

        using var strict = NewDoc();
        strict.StrictDiagnostics = true;
        strict.Add(Single(Build()));
        Assert.Throws<InvalidOperationException>(() => Save(strict));
    }

    [Fact]
    public void AnItemThatIsItsOwnChild_staysAnAncestorWhileTheWalkIsStillUnderIt()
    {
        // alpha is its own child and also holds xray, which holds alpha. Leaving the inner alpha
        // must not take the outer one off the path: xray's child is met again under alpha, at
        // level 3 below the second alpha and at level 3 below the second xray, and under xray
        // under the second alpha at level 4. All three are loops.
        var alpha = new ListItem("alpha");
        var xray = new ListItem("xray").AddChild(alpha);
        alpha.AddChild(alpha).AddChild(xray);
        using var doc = NewDoc();
        doc.Add(Single(alpha));

        var shown = Shown(Save(doc));

        Assert.Equal(
            ["alpha", "alpha", "xray", "xray"],
            shown.Where(p => p.Text.Length > 1 && char.IsLetter(p.Text[0])).Select(p => p.Text));
        var report = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NestedListItemSkipped, report.Code);
        Assert.Equal(3, report.Count);
    }

    [Fact]
    public void ALoopThatTheTwinWalks_endsToo()
    {
        var a = new ListItem("alpha");
        var b = new ListItem("bravo");
        var c = new ListItem("charlie");
        a.AddChild(b);
        b.AddChild(c);
        c.AddChild(a);
        using var doc = NewDoc();
        doc.Add(Single(a));
        doc.Add(new CallerRenderer());

        Save(doc);

        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.ListIndentClampSkipped && d.Count > 1);
    }

    [Fact]
    public void AnItemUnderTwoParents_isDrawnUnderEach()
    {
        var shared = new ListItem("shared").AddChild("below");
        var a = new ListItem("alpha").AddChild(shared);
        var b = new ListItem("bravo").AddChild(shared);
        using var doc = NewDoc();
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [a, b]) { DefaultStyle = Nine });

        var texts = Shown(Save(doc)).Select(p => p.Text).Where(t => t.Length > 1 && char.IsLetter(t[0])).ToList();

        Assert.Equal(["alpha", "shared", "below", "bravo", "shared", "below"], texts);
    }

    // ── Markers ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(ListStyle.OrderedDecimal, "1.", "2.")]
    [InlineData(ListStyle.OrderedAlpha, "a.", "b.")]
    [InlineData(ListStyle.OrderedRoman, "i.", "ii.")]
    public void AnOrderedList_marksEveryLevelWithItsOwnStyle_restartingUnderEachParent(ListStyle style, string first, string second)
    {
        // P1 holds C1 (holding G1 and G2) and C2 (holding G3); P2 follows.
        var c1 = new ListItem("C1").AddChild("G1").AddChild("G2");
        var c2 = new ListItem("C2").AddChild("G3");
        var p1 = new ListItem("P1").AddChild(c1).AddChild(c2);
        var p2 = new ListItem("P2");
        using var doc = NewDoc();
        doc.Add(new ListElement(style, [p1, p2]) { DefaultStyle = Nine });

        var shown = Shown(Save(doc));

        var order = new[] { "P1", "C1", "G1", "G2", "C2", "G3", "P2" };
        var texts = shown.Select(p => p.Text).ToList();
        var markers = new List<string>();
        foreach (var name in order)
        {
            var at = texts.IndexOf(name);
            Assert.True(at > 0, name);
            markers.Add(texts[at - 1]);
        }

        Assert.Equal([first, first, first, second, second, first, second], markers);
    }

    [Fact]
    public void AnUnorderedList_cyclesBulletWhiteBulletAndSquareByLevel_inAStandard14Font()
    {
        using var doc = NewDoc();
        doc.Add(Single(Chain(7), ListStyle.Unordered));

        var shown = Shown(Save(doc));

        // WinAnsiEncoding has the bullet (0x95) and the en dash (0x96), and neither the white
        // bullet nor the black small square, which give way to the en dash and the bullet.
        var markers = shown.Where(p => !p.Text.StartsWith('L')).Select(p => p.Text).ToList();
        Assert.Equal(["\u0095", "\u0096", "\u0095", "\u0095", "\u0096", "\u0095", "\u0095"], markers);
        Assert.Empty(doc.TextEncodingWarnings);
        Assert.Empty(doc.Diagnostics);
    }

    public static TheoryData<Standard14> TheStandard14FontsThatUseWinAnsi()
    {
        var data = new TheoryData<Standard14>();
        foreach (var font in Enum.GetValues<Standard14>())
            if (font is not (Standard14.Symbol or Standard14.ZapfDingbats)) data.Add(font);
        return data;
    }

    [Theory]
    [InlineData(Standard14.Symbol)]
    [InlineData(Standard14.ZapfDingbats)]
    public void ANestedMarker_inSymbolOrZapfDingbats_keepsTheCharacterTheLevelStartsWith_asItWasDrawnBefore(Standard14 font)
    {
        // These two fonts read a byte through their built-in encodings, in which the WinAnsi bytes of
        // the bullet and the en dash are not defined, so no marker stands in for another. Level 2
        // writes '?' and records a warning, as before the markers were chosen by font, and so does
        // each level that starts with a character WinAnsiEncoding lacks.
        using var doc = NewDoc();
        var style = new TextStyle { FontRef = font, FontSize = 9 };
        doc.Add(new ListElement(ListStyle.Unordered, [Chain(6, style)]) { DefaultStyle = style });

        var shown = Shown(Save(doc));

        var markers = shown.Where(p => !p.Text.StartsWith('L')).Select(p => p.Text).ToList();
        Assert.Equal(["", "?", "?", "", "?", "?"], markers);
        Assert.Equal(4, doc.TextEncodingWarnings.Count);
    }

    [Theory]
    [MemberData(nameof(TheStandard14FontsThatUseWinAnsi))]
    public void ANestedMarker_inAWinAnsiStandard14Font_isNeverAQuestionMark_atAnyLevel(Standard14 font)
    {
        using var doc = NewDoc();
        var style = new TextStyle { FontRef = font, FontSize = 9 };
        doc.Add(new ListElement(ListStyle.Unordered, [Chain(6, style)]) { DefaultStyle = style });

        var shown = Shown(Save(doc));

        Assert.Equal(12, shown.Count);
        Assert.DoesNotContain(shown, p => p.Text.Contains('?'));
        Assert.Empty(doc.TextEncodingWarnings);
        Assert.Empty(doc.Diagnostics);
    }

    [Fact]
    public void AnEmbeddedFontThatHasTheWhiteBullet_drawsItAsItself()
    {
        using var doc = NewDoc();
        var font = doc.LoadTrueTypeFont(DejaVu);
        var style = new TextStyle { FontRef = font, FontSize = 9 };
        doc.Add(new ListElement(ListStyle.Unordered, [Chain(3, style)]) { DefaultStyle = style });

        var content = PdfTestUtil.DecompressAllFlatStreams(Save(doc));

        // One glyph per marker, in the glyph id the font gives that character.
        foreach (var codePoint in new[] { 0x2022, 0x25E6, 0x25AA })
            Assert.Contains($"<{font.GetGlyphId(codePoint):X4}>", content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain($"<{font.GetGlyphId(0x2013):X4}>", content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AMarkerTheFontCannotEncode_givesWayToTheFirstOneItCan()
    {
        // Standard 14 fonts encode through WinAnsiEncoding.
        var helvetica = new TextStyle { FontRef = Standard14.Helvetica };
        Assert.Equal("\u2022", ListRenderer.UnorderedMarker(1, helvetica));
        Assert.Equal("\u2013", ListRenderer.UnorderedMarker(2, helvetica));
        Assert.Equal("\u2022", ListRenderer.UnorderedMarker(3, helvetica));
        Assert.Equal("\u2022", ListRenderer.UnorderedMarker(4, helvetica));
        Assert.Equal("\u2013", ListRenderer.UnorderedMarker(5, helvetica));

        // An embedded font encodes what it holds a glyph for.
        using var doc = NewDoc();
        var dejaVu = new TextStyle { FontRef = doc.LoadTrueTypeFont(DejaVu) };
        Assert.Equal("\u25E6", ListRenderer.UnorderedMarker(2, dejaVu));
        Assert.Equal("\u25AA", ListRenderer.UnorderedMarker(3, dejaVu));

        // A font with the bullet and the en dash and neither of the others uses those.
        var bare = new TextStyle { FontRef = doc.UseTrueTypeFont(SyntheticFont(0x2022, 0x2013)) };
        Assert.Equal("\u2022", ListRenderer.UnorderedMarker(1, bare));
        Assert.Equal("\u2013", ListRenderer.UnorderedMarker(2, bare));
        Assert.Equal("\u2022", ListRenderer.UnorderedMarker(3, bare));

        // A font with none of them keeps the level's own marker, as it would draw any character it
        // lacks.
        var empty = new TextStyle { FontRef = doc.UseTrueTypeFont(SyntheticFont()) };
        Assert.Equal("\u25E6", ListRenderer.UnorderedMarker(2, empty));
        Assert.Equal("\u25AA", ListRenderer.UnorderedMarker(3, empty));
    }

    // A TrueType font with the given characters mapped to glyphs 1, 2, 3 ... and .notdef at 0. It has
    // a cmap and metrics and no outlines, which is what the marker choice reads.
    private static byte[] SyntheticFont(params int[] codePoints)
    {
        var glyphs = codePoints.Length + 1;
        var head = new byte[54];
        U16(head, 18, 1000);
        var hhea = new byte[36];
        U16(hhea, 4, 800);
        U16(hhea, 6, 0xFCE8);
        U16(hhea, 34, (ushort)glyphs);
        var maxp = new byte[6];
        U16(maxp, 0, 0x0005);
        U16(maxp, 4, (ushort)glyphs);
        var hmtx = new byte[glyphs * 4];
        for (var i = 0; i < glyphs; i++) U16(hmtx, i * 4, 500);
        var os2 = new byte[96];
        U16(os2, 0, 4);
        U16(os2, 68, 800);
        U16(os2, 70, 0xFCE8);
        var post = new byte[32];
        U32(post, 0, 0x00020000);

        const int first = 0x20;
        var last = Math.Max(codePoints.DefaultIfEmpty(first).Max(), first);
        var count = last - first + 1;
        var subtable = new byte[10 + (count * 2)];
        U16(subtable, 0, 6);
        U16(subtable, 2, (ushort)subtable.Length);
        U16(subtable, 6, first);
        U16(subtable, 8, (ushort)count);
        for (var i = 0; i < codePoints.Length; i++) U16(subtable, 10 + ((codePoints[i] - first) * 2), (ushort)(i + 1));
        var cmap = new byte[12 + subtable.Length];
        U16(cmap, 2, 1);
        U16(cmap, 4, 3);
        U16(cmap, 6, 1);
        U32(cmap, 8, 12);
        subtable.CopyTo(cmap, 12);

        var text = Encoding.BigEndianUnicode.GetBytes("Test");
        var name = new byte[18 + text.Length];
        U16(name, 2, 1);
        U16(name, 4, 18);
        U16(name, 6, 3);
        U16(name, 8, 1);
        U16(name, 10, 0x0409);
        U16(name, 12, 6);
        U16(name, 14, (ushort)text.Length);
        text.CopyTo(name, 18);

        (string Tag, byte[] Data)[] tables =
            [("head", head), ("hhea", hhea), ("maxp", maxp), ("hmtx", hmtx), ("OS/2", os2), ("post", post), ("name", name), ("cmap", cmap)];
        var pos = 12 + (tables.Length * 16);
        var offsets = new int[tables.Length];
        for (var i = 0; i < tables.Length; i++)
        {
            offsets[i] = pos;
            pos += (tables[i].Data.Length + 3) & ~3;
        }

        var font = new byte[pos];
        U32(font, 0, 0x00010000);
        U16(font, 4, (ushort)tables.Length);
        for (var i = 0; i < tables.Length; i++)
        {
            var record = 12 + (i * 16);
            Encoding.ASCII.GetBytes(tables[i].Tag.PadRight(4)[..4]).CopyTo(font, record);
            U32(font, record + 8, (uint)offsets[i]);
            U32(font, record + 12, (uint)tables[i].Data.Length);
            tables[i].Data.CopyTo(font, offsets[i]);
        }

        return font;
    }

    private static void U16(byte[] b, int offset, ushort value)
    {
        b[offset] = (byte)(value >> 8);
        b[offset + 1] = (byte)value;
    }

    private static void U32(byte[] b, int offset, uint value)
    {
        b[offset] = (byte)(value >> 24);
        b[offset + 1] = (byte)(value >> 16);
        b[offset + 2] = (byte)(value >> 8);
        b[offset + 3] = (byte)value;
    }

    // ── Pages ────────────────────────────────────────────────────────────────

    // A page of 80 points of content holds seven lines of 9 point text.
    private const int LinesPerPage = 7;

    [Fact]
    public void ANestedList_splitAcrossPages_drawsEveryLabelOnce_andEveryPageStartsAtTheTop()
    {
        using var doc = NewDoc(width: 400, height: 100);
        var top = new ListItem("T0");
        var parents = Enumerable.Range(0, 4).Select(i => new ListItem($"P{i}")).ToList();
        foreach (var parent in parents)
        {
            top.AddChild(parent);
            var middle = new ListItem($"{parent.Text}-M");
            parent.AddChild(middle);
            middle.AddChild($"{parent.Text}-M-a").AddChild($"{parent.Text}-M-b");
        }

        doc.Add(Single(top, indent: 10));

        var labels = Shown(Save(doc)).Where(p => p.Text.Length > 1 && char.IsLetter(p.Text[0])).ToList();

        var expected = new List<string> { "T0" };
        foreach (var parent in parents)
            expected.AddRange([parent.Text, $"{parent.Text}-M", $"{parent.Text}-M-a", $"{parent.Text}-M-b"]);
        Assert.Equal(expected, labels.Select(p => p.Text));

        // Seventeen entries over pages of seven: a page starts where Y goes back up, and each
        // starts at the first line of the content area and holds a whole number of lines.
        var pageStarts = Enumerable.Range(0, labels.Count).Where(i => i == 0 || labels[i].Y > labels[i - 1].Y).ToList();
        Assert.Equal(3, pageStarts.Count);
        Assert.All(pageStarts, i => Assert.Equal(labels[0].Y, labels[i].Y, precision: 3));
        Assert.Equal([0, LinesPerPage, 2 * LinesPerPage], pageStarts);
    }

    // Five filler lines of 10.8 points leave 26 of the 80 points of a page.
    private static ListElement Filler(int lines)
    {
        var filler = new ListElement(ListStyle.Unordered) { DefaultStyle = Nine, Indent = 10 };
        for (var i = 0; i < lines; i++) filler.Add($"F{i}");
        return filler;
    }

    [Fact]
    public void KeepTogether_movesANestedListWhole_toTheNextPage_whenItFitsThere()
    {
        using var doc = NewDoc(width: 400, height: 100);
        doc.Add(Filler(5));
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [Chain(3)]) { DefaultStyle = Nine, Indent = 10, KeepTogether = true });

        var shown = Shown(Save(doc));

        var first = shown.Single(p => p.Text == "F0");
        var labels = shown.Where(p => p.Text.StartsWith('L')).ToList();
        Assert.Equal(["L00", "L01", "L02"], labels.Select(p => p.Text));
        Assert.Equal(first.Y, labels[0].Y, precision: 3);
        Assert.Empty(doc.Diagnostics);
    }

    [Fact]
    public void WithoutKeepTogether_theSameListSplitsWhereThePageEnds()
    {
        using var doc = NewDoc(width: 400, height: 100);
        doc.Add(Filler(5));
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [Chain(3)]) { DefaultStyle = Nine, Indent = 10 });

        var shown = Shown(Save(doc));

        var first = shown.Single(p => p.Text == "F0");
        var labels = shown.Where(p => p.Text.StartsWith('L')).ToList();
        // Two entries fit under the filler and the third starts the next page.
        Assert.True(labels[0].Y < first.Y);
        Assert.True(labels[1].Y < first.Y);
        Assert.Equal(first.Y, labels[2].Y, precision: 3);
    }

    [Fact]
    public void KeepWithNext_keepsANestedListWithTheParagraphThatFollowsIt()
    {
        using var doc = NewDoc(width: 400, height: 100);
        // Four filler lines leave 36.8 points: the list's 32.4 fit, and the paragraph's 10.8 more do not.
        doc.Add(Filler(4));
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [Chain(3)]) { DefaultStyle = Nine, Indent = 10, KeepWithNext = true });
        doc.Add(new Paragraph("after", Nine));

        var shown = Shown(Save(doc));

        var first = shown.Single(p => p.Text == "F0");
        var labels = shown.Where(p => p.Text.StartsWith('L')).ToList();
        var after = shown.Single(p => p.Text == "after");
        Assert.Equal(3, labels.Count);
        Assert.Equal(first.Y, labels[0].Y, precision: 3);
        Assert.Equal(labels[2].Y - Nine.EffectiveLeading, after.Y, precision: 3);
    }

    // ── A list laid out as its twin ──────────────────────────────────────────

    [Fact]
    public void ADocumentThatHoldsARendererOfTheCaller_laysTheListOutAsItWas_andReportsTheLevelsItDidNotDraw()
    {
        using var doc = NewDoc();
        doc.Add(Single(Chain(5)));
        doc.Add(new CallerRenderer());

        var shown = Shown(Save(doc));

        // Two levels, as before the levels below them were drawn, and three items left out.
        Assert.Equal(["L00", "L01"], shown.Where(p => p.Text.StartsWith('L')).Select(p => p.Text));
        var report = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.ListIndentClampSkipped, report.Code);
        Assert.Equal(3, report.Count);
        Assert.Contains("below the second level", report.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ThatReport_makesStrictModeRefuseTheSave()
    {
        using var doc = NewDoc();
        doc.StrictDiagnostics = true;
        doc.Add(Single(Chain(5)));
        doc.Add(new CallerRenderer());

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains(nameof(LayoutDiagnosticCode.ListIndentClampSkipped), ex.Message, StringComparison.Ordinal);
    }

    // The twin draws two levels and reads the rest from the same walk the new layout reads: an item
    // the walk reaches below the second level is counted in 207 as one the twin did not draw, and an
    // item the walk cuts is reported once as 209 with its reason, as in a list that is not a twin.
    [Fact]
    public void ATwin_reportsAFaultyItemBelowTheSecondLevel_as209_andNotAs207()
    {
        using var doc = NewDoc();
        var faulty = new ListItem("faulty", new TextStyle { FontRef = Standard14.Helvetica, FontSize = double.NaN });
        doc.Add(Single(new ListItem("L00").AddChild(new ListItem("L01").AddChild(faulty))));
        doc.Add(new CallerRenderer());

        Save(doc);

        var report = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NestedListItemSkipped, report.Code);
        Assert.Equal(1, report.Count);
        using var strict = NewDoc();
        strict.StrictDiagnostics = true;
        strict.Add(Single(new ListItem("L00").AddChild(new ListItem("L01").AddChild(new ListItem("faulty", faulty.Style)))));
        strict.Add(new CallerRenderer());
        var ex = Assert.Throws<InvalidOperationException>(() => Save(strict));
        Assert.Contains(nameof(LayoutDiagnosticCode.NestedListItemSkipped), ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ATwin_reportsTheRepeatOfALoopAs209_andTheItemsBeforeItAs207()
    {
        var a = new ListItem("alpha");
        var b = new ListItem("bravo");
        var c = new ListItem("charlie");
        a.AddChild(b);
        b.AddChild(c);
        c.AddChild(a);
        using var doc = NewDoc();
        doc.Add(Single(a));
        doc.Add(new CallerRenderer());

        Save(doc);

        Assert.Equal(1, Assert.Single(Of(doc, LayoutDiagnosticCode.ListIndentClampSkipped)).Count);
        var skipped = Assert.Single(Of(doc, LayoutDiagnosticCode.NestedListItemSkipped));
        Assert.Equal(1, skipped.Count);
        Assert.Contains("its own ancestor", skipped.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ATwin_reportsTheLevelsPastTheBoundAs209_andTheLevelsBeforeThemAs207()
    {
        using var doc = NewDoc();
        doc.Add(Single(Chain(ListItem.MaxNestingDepth + 3)));
        doc.Add(new CallerRenderer());

        Save(doc);

        // Levels 3 to 100 are the ones the new layout would draw.
        Assert.Equal(ListItem.MaxNestingDepth - 2, Assert.Single(Of(doc, LayoutDiagnosticCode.ListIndentClampSkipped)).Count);
        var skipped = Assert.Single(Of(doc, LayoutDiagnosticCode.NestedListItemSkipped));
        Assert.Equal(1, skipped.Count);
        Assert.Contains("levels a list lays out", skipped.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AListThatHoldsAnEntryNoPageHolds_isLaidOutAsItsTwin_andReportsItsItemsBelowTheSecondLevel()
    {
        using var doc = NewDoc(width: 400, height: 200);
        var huge = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 500 };
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [Chain(4), new ListItem([new TextRun("big", huge)]) { Style = Nine }]) { DefaultStyle = Nine, Indent = Indent });

        Save(doc);

        // The two items of levels 3 and 4 the new layout would draw, and the entry that fits no page.
        Assert.Equal(2, Assert.Single(Of(doc, LayoutDiagnosticCode.ListIndentClampSkipped)).Count);
        Assert.Equal(1, Assert.Single(Of(doc, LayoutDiagnosticCode.ListEntryPartDropped)).Count);
    }

    [Fact]
    public void AnIndentSoNegativeThatADeepLevelOverflows_skipsFromThatLevel_andSaves()
    {
        using var doc = NewDoc(width: 400, height: 400);
        doc.Add(Single(Chain(ListItem.MaxNestingDepth), indent: -2e306));

        var shown = Shown(Save(doc));

        // The position of level n is (n - 1) times the indent, which is finite up to level 89, and
        // the position of the text is n times the indent, which is finite up to level 89 too.
        Assert.Equal(89, shown.Count(p => p.Text.StartsWith('L')));
        Assert.Equal(1, Assert.Single(Of(doc, LayoutDiagnosticCode.NestedListItemSkipped)).Count);
    }

    [Fact]
    public void ATwoLevelListLaidOutAsItsTwin_reportsNothingForLevels()
    {
        using var doc = NewDoc();
        doc.Add(Single(Chain(2)));
        doc.Add(new CallerRenderer());

        Save(doc);

        Assert.Empty(doc.Diagnostics);
    }

    // ── Items the layout cannot lay out ──────────────────────────────────────

    private static ListItem Defective(ListItem fault, int depth)
    {
        // A chain of `depth` good items ending in the faulty one, with a good child under it.
        fault.AddChild("under the fault");
        ListItem current = fault;
        for (var level = depth - 1; level >= 0; level--)
            current = new ListItem($"L{level:00}").AddChild(current);
        return current;
    }

    [Fact]
    public void ANullTextBelowTheSecondLevel_isSkippedWithTheItemsUnderIt_andReportedOnce()
    {
        using var doc = NewDoc();
        doc.Add(Single(Defective(new ListItem(null!), depth: 2)));

        var shown = Shown(Save(doc));

        Assert.Equal(["L00", "L01"], shown.Where(p => p.Text.Length > 1 && char.IsLetter(p.Text[0])).Select(p => p.Text));
        Assert.Equal(1, Assert.Single(Of(doc, LayoutDiagnosticCode.NullGrandchildText)).Count);
        Assert.Empty(Of(doc, LayoutDiagnosticCode.NestedListItemSkipped));
    }

    [Fact]
    public void ANullTextAtTheSecondLevel_stillThrows()
    {
        using var doc = NewDoc();
        doc.Add(Single(Defective(new ListItem(null!), depth: 1)));

        var ex = Assert.Throws<ArgumentNullException>(() => Save(doc));

        Assert.Equal("text", ex.ParamName);
    }

    [Fact]
    public void ANullChildBelowTheSecondLevel_isSkipped_andItsItemIsDrawn()
    {
        var third = new ListItem("third").AddChild(null!).AddChild("fourth");
        using var doc = NewDoc();
        doc.Add(Single(new ListItem("first").AddChild(new ListItem("second").AddChild(third))));

        var shown = Shown(Save(doc));

        Assert.Equal(
            ["first", "second", "third", "fourth"],
            shown.Where(p => p.Text.Length > 1 && char.IsLetter(p.Text[0])).Select(p => p.Text));
        Assert.Equal(1, Assert.Single(Of(doc, LayoutDiagnosticCode.NullGrandchild)).Count);
    }

    public static TheoryData<string> Faults() => ["size", "colour", "font", "surrogate"];

    private static TextStyle FaultyStyle(string fault, Document doc) => fault switch
    {
        "size" => new TextStyle { FontRef = Standard14.Helvetica, FontSize = double.NaN },
        "colour" => new TextStyle { FontRef = Standard14.Helvetica, FontSize = 9, Color = new ColorRgb(double.NaN, 0, 0) },
        "font" => new TextStyle { FontRef = new FontReference((Standard14)99), FontSize = 9 },
        _ => new TextStyle { FontRef = doc.LoadTrueTypeFont(DejaVu), FontSize = 9 },
    };

    private static ListItem FaultyItem(string fault, Document doc) =>
        new(fault == "surrogate" ? "broken \uD800 text" : "faulty", FaultyStyle(fault, doc));

    [Theory]
    [MemberData(nameof(Faults))]
    public void AFaultBelowTheSecondLevel_skipsTheItemAndItsSubtree_reportsIt_andSaves(string fault)
    {
        using var doc = NewDoc();
        doc.Add(Single(Defective(FaultyItem(fault, doc), depth: 2)));

        var shown = Shown(Save(doc));

        Assert.Equal(["L00", "L01"], shown.Where(p => p.Text.StartsWith('L')).Select(p => p.Text));
        Assert.DoesNotContain(shown, p => p.Text == "under the fault");
        var report = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NestedListItemSkipped, report.Code);
        Assert.Equal(1, report.Count);
    }

    [Theory]
    [MemberData(nameof(Faults))]
    public void TheSameFaultAtTheSecondLevel_stillThrows(string fault)
    {
        using var doc = NewDoc();
        doc.Add(Single(Defective(FaultyItem(fault, doc), depth: 1)));

        var ex = Record.Exception(() => Save(doc));

        var expected = fault switch
        {
            "size" or "colour" => typeof(InvalidOperationException),
            "font" => typeof(IndexOutOfRangeException),
            _ => typeof(ArgumentException),
        };
        Assert.IsType(expected, ex);
    }

    [Theory]
    [MemberData(nameof(Faults))]
    public void AFaultBelowTheSecondLevel_makesStrictModeRefuseTheSave(string fault)
    {
        using var doc = NewDoc();
        doc.StrictDiagnostics = true;
        doc.Add(Single(Defective(FaultyItem(fault, doc), depth: 2)));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains(nameof(LayoutDiagnosticCode.NestedListItemSkipped), ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AMarkerThatStartsBeyondTheAreaIsSkipped_andTheLevelsBeforeItAreDrawn()
    {
        // 200 points less the two margins leave 180 points: the marker of level n starts at
        // 20 * (n - 1), so level 10 starts at the right edge and has no width.
        using var doc = NewDoc(width: 200, height: 800);
        doc.Add(Single(Chain(15)));

        var shown = Shown(Save(doc));

        Assert.Equal(
            Enumerable.Range(0, 9).Select(l => $"L{l:00}"),
            shown.Where(p => p.Text.StartsWith('L')).Select(p => p.Text));
        var report = Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.NestedListItemSkipped);
        Assert.Equal(1, report.Count);
    }

    [Fact]
    public void ABranchSkippedForAMarkerWithNoRoom_doesNotStopItsSiblings()
    {
        var narrow = new ListItem("branch");
        var deep = narrow;
        for (var level = 0; level < 12; level++)
        {
            var next = new ListItem($"d{level}");
            deep.AddChild(next);
            deep = next;
        }

        var root = new ListItem("root").AddChild(new ListItem("kid").AddChild(narrow).AddChild("sibling"));
        using var doc = NewDoc(width: 200, height: 800);
        doc.Add(Single(root));

        var texts = Shown(Save(doc)).Select(p => p.Text).ToList();

        Assert.Contains("sibling", texts);
        Assert.Contains("d3", texts);
        Assert.DoesNotContain("d11", texts);
    }

    [Fact]
    public void ItemsPastTheNumberAListDrawsBelowItsSecondLevel_areSkippedAndCounted()
    {
        const int over = 10;
        var top = new ListItem("top");
        var middle = new ListItem("middle");
        top.AddChild(middle);
        for (var i = 0; i < ListRenderer.MaxItemsBelowSecondLevel + over; i++) middle.AddChild(new ListItem("x"));
        using var doc = NewDoc(width: 300, height: 800);
        doc.Add(new ListElement(ListStyle.Unordered, [top]) { DefaultStyle = Nine });

        Save(doc);

        var report = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NestedListItemSkipped, report.Code);
        Assert.Equal(over, report.Count);
    }

    // ── The continuation bound ───────────────────────────────────────────────

    [Fact]
    public void TheSizeTheDocumentReadsOfAList_countsTheFirstTwoLevelsOnly()
    {
        var list = new ListElement(ListStyle.Unordered, [
            new ListItem("aaaa").AddChild(new ListItem("bb").AddChild("cccccc").AddChild("")),
            new ListItem("d")]);
        var renderer = new DocumentRenderer(new PdfDocument());

        var bound = renderer.ContinuationBoundOf(new ListRenderer(list));

        // 2 for the element, then each item of the first two levels adds its characters. What is
        // below them is a layer the list adds after the document has decided, with a bound of
        // its own, so it adds nothing here.
        Assert.Equal(2 + 4 + 2 + 1, bound);
    }

    [Fact]
    public void TheSizeTheDocumentReadsOfAList_doesNotChangeWithTheItemsBelowTheSecondLevel()
    {
        // The text of an item the layout skips (a marker with no room) is 50,000 characters, which
        // the bound read as a list past the limit before the layer was left out of it.
        var renderer = new DocumentRenderer(new PdfDocument());
        var plain = new ListElement(ListStyle.Unordered, [new ListItem("a").AddChild("b")]);
        var heavy = new ListElement(ListStyle.Unordered, [new ListItem("a").AddChild(new ListItem("b").AddChild(new string('w', 60_000)))]);

        Assert.Equal(renderer.ContinuationBoundOf(new ListRenderer(plain)), renderer.ContinuationBoundOf(new ListRenderer(heavy)));
    }

    [Fact]
    public void ANullTextAtLevel101_isReportedOnce_asANullText_andNotAsASkippedItem()
    {
        var top = Chain(ListItem.MaxNestingDepth);
        var last = top;
        while (last.Children is { } children) last = children[0];
        last.AddChild(new ListItem(null!));
        using var doc = NewDoc();
        doc.Add(Single(top));

        Save(doc);

        Assert.Equal(1, Assert.Single(Of(doc, LayoutDiagnosticCode.NullGrandchildText)).Count);
        Assert.Empty(Of(doc, LayoutDiagnosticCode.NestedListItemSkipped));
    }

    [Fact]
    public void AColourWhoseBlueChannelIsNotANumber_skipsTheItem_andReportsIt()
    {
        var faulty = new ListItem("faulty", new TextStyle { FontRef = Standard14.Helvetica, FontSize = 9, Color = new ColorRgb(0, 0, double.NaN) });
        using var doc = NewDoc();
        doc.Add(Single(new ListItem("L00").AddChild(new ListItem("L01").AddChild(faulty))));

        Save(doc);

        // The walk refuses the colour, so the reason is the style. A walk that let it through would
        // leave the build to find an entry that cannot be laid out, and the reason would be a page.
        var report = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NestedListItemSkipped, report.Code);
        Assert.Equal(1, report.Count);
        Assert.Contains("style cannot be laid out", report.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("fits no page", report.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ItemsAWalkSkips_doNotUseUpTheNumberItTakes()
    {
        // 60,000 children with a size that is not a number, then 90,000 good ones: the walk takes
        // all of the good ones, because the cap is on the items taken.
        var faulty = new TextStyle { FontRef = Standard14.Helvetica, FontSize = double.NaN };
        var parent = new ListItem("parent");
        for (var i = 0; i < 60_000; i++) parent.AddChild(new ListItem("f", faulty));
        for (var i = 0; i < 90_000; i++) parent.AddChild(new ListItem("g", Nine));
        var top = new ListItem("top").AddChild(new ListItem("S").AddChild(parent));
        var walk = new ListItemWalk(Indent, 1000, null);

        walk.Begin(top, Nine);
        while (walk.Next(out var node)) walk.Accept(node);

        // The parent itself is at level 3.
        Assert.Equal(90_001, walk.Drawn);
        Assert.Equal(60_000, walk.Skipped);
        Assert.False(walk.HitCap);
    }

    // ── A cut of a long word at its places (#594) ────────────────────────────

    [Theory]
    [InlineData(false, new[] { "aa/bb/ccccccccc", "c" })]
    [InlineData(true, new[] { "aa/bb/", "cccccccccc" })]
    public void AnItemBelowTheSecondLevel_isCutLikeAFirstLevelOne(bool atPlaces, string[] expected)
    {
        // 120 points of content, an indent of 10: the text of the third level has 90 points, and
        // the word is 96 wide in Courier 10.
        var courier = new TextStyle { FontRef = Standard14.Courier, FontSize = 10 };
        var third = new ListItem("aa/bb/cccccccccc", courier);
        var chain = new ListItem("one", courier).AddChild(new ListItem("two", courier).AddChild(third));
        using var doc = NewDoc(width: 160, height: 300);
        doc.Margins = new EdgeInsets(20);
        doc.BreakLongWordsAtPlaces = atPlaces;
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [chain]) { DefaultStyle = courier, Indent = 10 });

        var shown = Shown(Save(doc)).Select(p => p.Text).ToArray();

        Assert.Equal(expected, shown[^2..]);
    }

    // ── Anchors, links and tags ──────────────────────────────────────────────

    [Fact]
    public void ATaggedChain_givesEveryLevelOneLabelledItemUnderTheOneList()
    {
        using var doc = NewDoc();
        doc.Tagged = true;
        doc.Add(Single(Chain(4)));

        var pdf = Encoding.Latin1.GetString(Save(doc));

        Assert.Single(Regex.Matches(pdf, @"/S /L(?![A-Za-z])"));
        Assert.Equal(4, Regex.Matches(pdf, @"/S /LI(?![A-Za-z])").Count);
        Assert.Equal(4, Regex.Matches(pdf, @"/S /Lbl(?![A-Za-z])").Count);
        Assert.Equal(4, Regex.Matches(pdf, @"/S /LBody(?![A-Za-z])").Count);
    }

    [Fact]
    public void ALinkToAnAnchorOnAFourthLevelItem_resolvesToThatItem()
    {
        var leaf = new ListItem("target") { Anchor = "deep" };
        var chain = new ListItem("one").AddChild(new ListItem("two").AddChild(new ListItem("three").AddChild(leaf)));
        using var doc = NewDoc();
        doc.Add(Single(chain));
        doc.Add(new Paragraph([TextRun.PageReference("deep", Nine)]));

        var shown = Shown(Save(doc));

        // The reference prints the page the item is on.
        Assert.Contains(shown, p => p.Text == "1");
    }
}
