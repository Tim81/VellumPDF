// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.TestSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Shared by the tests of the glyph-0 and unembedded-font reports (#592, #593): documents with
/// pinned identity, the in-tree fonts, and readers for the two things those tests assert against,
/// the content stream's text operators and the ToUnicode map's entries.
/// </summary>
internal static class FontReportSupport
{
    internal static readonly string FontsDir = Path.Combine(AppContext.BaseDirectory, "Fonts");

    internal static byte[] DejaVuBytes => File.ReadAllBytes(Path.Combine(FontsDir, "DejaVuSans.ttf"));
    internal static byte[] LiberationMonoBytes => File.ReadAllBytes(Path.Combine(FontsDir, "LiberationMono-Regular.ttf"));

    internal static Document NewDocument(PdfConformance conformance)
    {
        var doc = new Document
        {
            Conformance = conformance,
            Timestamp = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            DocumentId = new byte[16],
        };
        if (conformance is PdfConformance.PdfA2u or PdfConformance.PdfA2b or PdfConformance.PdfA2a)
            doc.SetPdfAOutputIntent(IccProfiles.Srgb, 3, "sRGB");
        if (conformance is PdfConformance.PdfUA1)
        {
            doc.Info.Title = "Font report";
            doc.Language = "en-US";
        }
        return doc;
    }

    /// <summary>
    /// A TrueType font named <paramref name="name"/> that maps each of <paramref name="codePoints"/>
    /// to glyphs 1, 2, 3 and so on, with .notdef at glyph 0. Every outline is empty (a zeroed
    /// <c>loca</c> and a four-byte <c>glyf</c>), which is enough for a save to embed it, so a
    /// character it lacks is drawn as glyph 0 and a test can choose which characters a font covers.
    /// </summary>
    internal static byte[] SyntheticOutlineFont(string name, params int[] codePoints)
    {
        static void U16(byte[] b, int o, ushort v) { b[o] = (byte)(v >> 8); b[o + 1] = (byte)v; }
        static void U32(byte[] b, int o, uint v) { U16(b, o, (ushort)(v >> 16)); U16(b, o + 2, (ushort)v); }

        var glyphs = codePoints.Length + 1;
        var head = new byte[54];
        U32(head, 0, 0x00010000);
        U32(head, 12, 0x5F0F3CF5);
        U16(head, 18, 1000);
        var hhea = new byte[36];
        U32(hhea, 0, 0x00010000);
        U16(hhea, 4, 800);
        U16(hhea, 6, 0xFCE8);
        U16(hhea, 34, (ushort)glyphs);
        var maxp = new byte[32];
        U32(maxp, 0, 0x00010000);
        U16(maxp, 4, (ushort)glyphs);
        var hmtx = new byte[glyphs * 4];
        for (var i = 0; i < glyphs; i++) U16(hmtx, i * 4, 500);
        var os2 = new byte[96];
        U16(os2, 0, 4);
        U16(os2, 68, 800);
        U16(os2, 70, 0xFCE8);
        var post = new byte[32];
        U32(post, 0, 0x00030000);

        const int first = 0x20;
        var last = Math.Max(codePoints.DefaultIfEmpty(first).Max(), first);
        var count = last - first + 1;
        var sub = new byte[10 + (count * 2)];
        U16(sub, 0, 6);
        U16(sub, 2, (ushort)sub.Length);
        U16(sub, 6, first);
        U16(sub, 8, (ushort)count);
        for (var i = 0; i < codePoints.Length; i++) U16(sub, 10 + ((codePoints[i] - first) * 2), (ushort)(i + 1));
        var cmap = new byte[12 + sub.Length];
        U16(cmap, 2, 1);
        U16(cmap, 4, 3);
        U16(cmap, 6, 1);
        U32(cmap, 8, 12);
        sub.CopyTo(cmap, 12);

        var text = Encoding.BigEndianUnicode.GetBytes(name);
        var nm = new byte[18 + text.Length];
        U16(nm, 2, 1);
        U16(nm, 4, 18);
        U16(nm, 6, 3);
        U16(nm, 8, 1);
        U16(nm, 10, 0x0409);
        U16(nm, 12, 6);
        U16(nm, 14, (ushort)text.Length);
        text.CopyTo(nm, 18);

        var tables = new (string Tag, byte[] Data)[]
        {
            ("OS/2", os2), ("cmap", cmap), ("glyf", new byte[4]), ("head", head), ("hhea", hhea),
            ("hmtx", hmtx), ("loca", new byte[(glyphs + 1) * 2]), ("maxp", maxp), ("name", nm), ("post", post),
        };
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
            var rec = 12 + (i * 16);
            Encoding.ASCII.GetBytes(tables[i].Tag.PadRight(4)[..4]).CopyTo(font, rec);
            U32(font, rec + 8, (uint)offsets[i]);
            U32(font, rec + 12, (uint)tables[i].Data.Length);
            tables[i].Data.CopyTo(font, offsets[i]);
        }

        return font;
    }

    internal static byte[] Save(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>The text-showing lines of the page content, one per operator.</summary>
    internal static List<string> ShowLines(byte[] pdf) =>
        [.. Lines(pdf).Where(l => l.EndsWith(" Tj", StringComparison.Ordinal))];

    /// <summary>The font-selection lines of the page content, one per operator.</summary>
    internal static List<string> TfLines(byte[] pdf) =>
        [.. Lines(pdf).Where(l => l.EndsWith(" Tf", StringComparison.Ordinal))];

    /// <summary>The <c>beginbfchar</c> headers and the entries of every ToUnicode map, in file
    /// order.</summary>
    internal static List<string> BfcharLines(byte[] pdf) =>
        [.. Lines(pdf).Where(l => Regex.IsMatch(l, @"^(\d+ beginbfchar|<[0-9A-F]{4}> <[0-9A-F]{4,8}>)$") && l != "<0000> <FFFF>")];

    private static IEnumerable<string> Lines(byte[] pdf) =>
        PdfTestUtil.DecompressAllFlatStreams(pdf).Split('\n').Select(l => l.TrimEnd('\r'));

    /// <summary>The failed rules of a veraPDF report as <c>clause-testNumber</c>, in report
    /// order.</summary>
    internal static List<string> FailedRules(string report) =>
        [.. Regex.Matches(report, "<rule specification=\"[^\"]+\" clause=\"([^\"]+)\" testNumber=\"(\\d+)\" status=\"failed\"")
            .Select(m => $"{m.Groups[1].Value}-{m.Groups[2].Value}")];

    /// <summary>Runs veraPDF on <paramref name="pdf"/> and returns its report.</summary>
    internal static string VeraPdf(string flavour, byte[] pdf)
    {
        using var dir = new TempDir();
        var path = dir.Path("subject.pdf");
        File.WriteAllBytes(path, pdf);
        ExternalTool.TryRun("verapdf", ["--flavour", flavour, path],
            out var exit, out var report, out var stderr, out var timedOut, timeoutMs: 120_000);
        Assert.False(timedOut, $"veraPDF timed out.\nstderr:\n{stderr}");
        Assert.True(exit is 0 or 1, $"veraPDF exited {exit}: {VeraPdfExitCode.Describe(exit)}\n{report}\n{stderr}");
        return report;
    }

    internal sealed class TempDir : IDisposable
    {
        // Not CreateTempSubdirectory (mode 0700): the Docker veraPDF on CI runs as another user.
        private readonly string _root = Directory.CreateDirectory(
            System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vellum-fontreport-" + Guid.NewGuid().ToString("N"))).FullName;

        public string Path(string name) => System.IO.Path.Combine(_root, name);

        public void Dispose()
        {
            try { Directory.Delete(_root, recursive: true); }
            catch (IOException) { /* best-effort cleanup */ }
            catch (UnauthorizedAccessException) { /* best-effort cleanup */ }
        }
    }

    /// <summary>Draws glyph ids it is given with <c>ShowGlyphs</c>, as a renderer that does not go
    /// through a style does.</summary>
    internal sealed class GlyphIdRenderer(Fonts.EmbeddedFontHandle font, ushort[] ids) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => LayoutResult.Full(context.Area.WithHeight(20));

        public void Draw(DrawContext ctx)
        {
            var name = ctx.UseEmbeddedFont(font);
            ctx.Canvas.BeginText().SetFontByName(name, 12).SetTextMatrix(1, 0, 0, 1, 72, 600);
            ctx.Canvas.ShowGlyphs(ids);
            ctx.Canvas.EndText();
        }
    }
}
