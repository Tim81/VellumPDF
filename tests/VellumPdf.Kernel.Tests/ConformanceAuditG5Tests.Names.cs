// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Signing;
using VellumPdf.TestSupport;
using LayoutDocument = VellumPdf.Layout.Document;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The names the library writes from caller or font input (#740): the null character, the 127-byte
/// limit and the UTF-8 rule of a PDF/A claim, and two names that are one dictionary key. The expected
/// verdicts are computed here from the bytes a name is written as, with no call into the library's
/// own name rules, so the library and the test do not share a mistake.
/// </summary>
public sealed partial class ConformanceAuditG5Tests
{
    private static readonly PdfConformance[] NameClaims =
        [PdfConformance.None, PdfConformance.PdfA2b, PdfConformance.PdfA2u, PdfConformance.PdfA2a];

    public enum ResourceKind
    {
        Image,
        Icc,
    }

    private static byte[] SaveKeepingDocument(PdfDocument doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    // The bytes a name is written as: PdfName and the canvas both write Latin-1, one byte per UTF-16 unit.
    // A unit above U+00FF becomes the encoder's best fit ('A' for U+0100) or '?'. The encoder is the
    // definition here; the verdicts below are computed from these bytes, not from the library's rules.
    private static byte[] WrittenName(string name) => Encoding.Latin1.GetBytes(name);

    private static bool IsUtf8(byte[] bytes)
    {
        try
        {
            _ = new UTF8Encoding(false, throwOnInvalidBytes: true).GetCharCount(bytes);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    // A font name: no null (ISO 32000-2, 7.3.5); under a claim at most 127 bytes with the 7-byte subset
    // tag (ISO 19005-2, 6.1.13), every character written as itself (ISO 32000-1, 9.6.3) and valid
    // UTF-8 (6.1.8).
    private static bool FontNameRefused(string name, bool pdfA)
    {
        if (name.Contains('\0'))
            return true;
        if (!pdfA)
            return false;
        var written = WrittenName(name);
        var changed = Enumerable.Range(0, name.Length).Any(i => written[i] != name[i]);
        return 7 + written.Length > 127 || changed || !IsUtf8(written);
    }

    private static bool ResourceNameRefused(string name, bool pdfA) =>
        name.Contains('\0') || (pdfA && WrittenName(name).Length > 127);

    // veraPDF 1.30.4 fails 6.1.8-1 on a font name whose UTF-8 text holds a character from U+0080 to
    // U+00FF (lead byte C2 or C3), though the bytes are valid UTF-8 and the library writes them. Those
    // rows are not sent to veraPDF. A name here holds one char per byte.
    private static bool VeraPdfFailsU0080ToU00FF(string name) => name.Any(c => c is 'Â' or 'Ã');

    private static IEnumerable<(string Label, string Name)> NameGrid(int taggedPrefix)
    {
        var room = 127 - taggedPrefix;
        string P(int n) => new('P', n);
        yield return ("126 bytes", P(room - 1));
        yield return ("127 bytes", P(room));
        yield return ("128 bytes", P(room + 1));
        yield return ("2-byte UTF-8 ending at 127", P(room - 2) + "Ã©");
        yield return ("2-byte UTF-8 straddling 127", P(room - 1) + "Ã©");
        yield return ("2-byte UTF-8 with lead CE", "XÎ©");
        yield return ("3-byte UTF-8 as three bytes", "Xæ\u0097¥");
        yield return ("4-byte UTF-8 as four bytes", "Xð\u009F\u0098\u0080");
        yield return ("U+0080", "A\u0080");
        yield return ("U+00FF", "Aÿ");
        yield return ("U+0100", "AĀ");
        yield return ("CJK", "日本");
        yield return ("CJK character ending at 127", P(room - 1) + "日");
        yield return ("CJK character straddling 127", P(room) + "日");
        yield return ("surrogate pair ending at 127", P(room - 2) + "\U0001F600");
        yield return ("surrogate pair straddling 127", P(room - 1) + "\U0001F600");
        yield return ("lone surrogate", "I\uD800");
        yield return ("U+0000 first", "\0A");
        yield return ("U+0000 middle", "A\0B");
        yield return ("U+0000 last", "A\0");
    }

    private static byte[] FontWithName(string postScriptName) =>
        EmbeddedFontFixtures.WithTables(DejaVu, add: new Dictionary<string, byte[]> { ["name"] = PostScriptNameTable(postScriptName) });

    private static PdfDocument NewNameDocument(PdfConformance claim) =>
        new() { Conformance = claim, Timestamp = Pinned, DocumentId = PinnedId };

    private static byte[] BaseFontBytes(byte[] pdf) =>
        AllDictionaries(Scan.Parse(pdf)).Select(d => d["BaseFont"]).OfType<Scan.PName>().First().Bytes;

    // The escaped token a name is written as: #XX for a byte outside the regular characters.
    private static string RawToken(byte[] written) =>
        string.Concat(written.Select(b => b is < 0x21 or > 0x7E or (byte)'#' ? "#" + b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture) : ((char)b).ToString()));

    [Theory]
    [MemberData(nameof(NameClaimData))]
    public void Iso19005_2_6_1_8_And_6_1_13_TheFontNameGridIsRefusedOrWrittenAsTheRuleSays(PdfConformance claim)
    {
        var pdfA = claim != PdfConformance.None;
        var accepted = 0;
        foreach (var (label, ps) in NameGrid(7))
        {
            var font = FontWithName(ps);
            using var doc = NewNameDocument(claim);
            if (ps.Contains('\0'))
            {
                // Refused when the font is registered, under every claim.
                var nullRefusal = Assert.Throws<ArgumentException>(() => DrawHelloIn(doc, font));
                Assert.Equal("fontData", nullRefusal.ParamName);

                // the refused call registered nothing, so the document draws as one that never saw it.
                DrawHelloIn(doc, DejaVu);
                using var freshAfterNull = NewNameDocument(claim);
                DrawHelloIn(freshAfterNull, DejaVu);
                Assert.Equal(SaveKeepingDocument(freshAfterNull), SaveKeepingDocument(doc));
                continue;
            }

            DrawHelloIn(doc, font);
            if (FontNameRefused(ps, pdfA))
            {
                var refusal = Assert.Throws<ArgumentException>(() => SaveKeepingDocument(doc));
                Assert.Equal("handle", refusal.ParamName);

                // nothing was written and the document is usable. With the claim cleared it saves as a
                // fresh document with no claim does.
                doc.Conformance = PdfConformance.None;
                using var fresh = NewNameDocument(PdfConformance.None);
                DrawHelloIn(fresh, font);
                Assert.Equal(SaveKeepingDocument(fresh), SaveKeepingDocument(doc));
                continue;
            }

            var bytes = SaveKeepingDocument(doc);
            // The name is the font's own, behind a six-letter tag and a plus sign: no byte rewritten.
            Assert.Equal(WrittenName(ps), BaseFontBytes(bytes)[7..]);
            accepted++;
            Assert.True(label.Length > 0);
        }

        Assert.True(accepted >= (pdfA ? 5 : 12), $"only {accepted} font rows were accepted");
    }

    public static TheoryData<PdfConformance> NameClaimData() => new(NameClaims);

    [Fact]
    public void Iso19005_2_6_1_8_And_6_1_13_TheAcceptedFontNamesOfTheGridPassVeraPdf()
    {
        var checkedRows = 0;
        foreach (var (label, ps) in NameGrid(7))
        {
            if (FontNameRefused(ps, pdfA: true) || VeraPdfFailsU0080ToU00FF(ps))
                continue;
            using var doc = NewNameDocument(PdfConformance.PdfA2b);
            DrawHelloIn(doc, FontWithName(ps));
            var bytes = SaveKeepingDocument(doc);
            Assert.Equal(WrittenName(ps), BaseFontBytes(bytes)[7..]);
            var (compliant, failed) = VeraPdf("2b", bytes);
            Assert.True(compliant, $"font {label}: {string.Join(",", failed)}");
            checkedRows++;
        }

        Assert.True(checkedRows >= 4, $"only {checkedRows} font rows reached veraPDF");
    }

    private static void RegisterResource(PdfDocument doc, PdfPage page, ResourceKind kind, string name)
    {
        if (kind == ResourceKind.Image)
            doc.RegisterImageXObject(page, Images.PngImageLoader.Load(TinyPng()), name);
        else
            doc.RegisterIccBasedColorSpace(page, IccProfiles.Srgb, 3, name);
    }

    private static void DrawResource(PdfPage page, ResourceKind kind, string name)
    {
        var canvas = new PdfCanvas(page).SaveState();
        if (kind == ResourceKind.Image)
            canvas.Concat(10, 0, 0, 10, 0, 0).DoXObject(name);
        else
            canvas.SetFillColorSpace(name);
        canvas.RestoreState().Finish();
    }

    private static PdfDocument NewResourceDocument(PdfConformance claim, ResourceKind kind, string name)
    {
        var doc = NewNameDocument(claim);
        var page = doc.AddPage();
        RegisterResource(doc, page, kind, name);
        DrawResource(page, kind, name);
        return doc;
    }

    [Theory]
    [MemberData(nameof(ResourceClaimData))]
    public void Iso19005_2_6_1_13_TheResourceNameGridIsRefusedOrWrittenAsTheRuleSays(PdfConformance claim, ResourceKind kind)
    {
        var pdfA = claim != PdfConformance.None;
        var accepted = 0;
        foreach (var (label, name) in NameGrid(0))
        {
            var written = WrittenName(name);
            if (name.Contains('\0'))
            {
                // Refused at the registration, under every claim and for each kind of resource.
                using var doc = NewNameDocument(claim);
                var page = doc.AddPage();
                var refusal = Assert.Throws<ArgumentException>(() => RegisterResource(doc, page, kind, name));
                Assert.Equal("resourceName", refusal.ParamName);

                // the refused call added nothing.
                RegisterResource(doc, page, kind, "Ok");
                DrawResource(page, kind, "Ok");
                using var fresh = NewResourceDocument(claim, kind, "Ok");
                Assert.Equal(SaveKeepingDocument(fresh), SaveKeepingDocument(doc));
                continue;
            }

            if (ResourceNameRefused(name, pdfA))
            {
                // The registration accepts it; the save refuses it, under a claim only.
                using var doc = NewResourceDocument(claim, kind, name);
                var refusal = Assert.Throws<ArgumentException>(() => SaveKeepingDocument(doc));
                Assert.Equal("resourceName", refusal.ParamName);
                doc.Conformance = PdfConformance.None;
                using var fresh = NewResourceDocument(PdfConformance.None, kind, name);
                Assert.Equal(SaveKeepingDocument(fresh), SaveKeepingDocument(doc));
                continue;
            }

            using var ok = NewResourceDocument(claim, kind, name);
            var bytes = SaveKeepingDocument(ok);
            // The resource key and its use in the content stream are the same name, of the length the rule gives.
            var raw = RawToken(written);
            Assert.True(2 == Scan.Parse(bytes).Tokens.Count(t => t.Kind == 'N' && t.Raw == raw), $"{kind} {label}");
            accepted++;
        }

        Assert.True(accepted >= 8, $"only {accepted} {kind} rows were accepted");
    }

    public static TheoryData<PdfConformance, ResourceKind> ResourceClaimData()
    {
        var data = new TheoryData<PdfConformance, ResourceKind>();
        foreach (var claim in NameClaims)
        {
            data.Add(claim, ResourceKind.Image);
            data.Add(claim, ResourceKind.Icc);
        }

        return data;
    }

    [Theory]
    [InlineData(ResourceKind.Image)]
    [InlineData(ResourceKind.Icc)]
    public void Iso19005_2_6_1_13_TheAcceptedResourceNamesOfTheGridPassVeraPdf(ResourceKind kind)
    {
        var checkedRows = 0;
        foreach (var (label, name) in NameGrid(0))
        {
            if (ResourceNameRefused(name, pdfA: true))
                continue;
            using var doc = NewResourceDocument(PdfConformance.PdfA2b, kind, name);
            var (compliant, failed) = VeraPdf("2b", SaveKeepingDocument(doc));
            Assert.True(compliant, $"{kind} {label}: {string.Join(",", failed)}");
            checkedRows++;
        }

        Assert.True(checkedRows >= 8, $"only {checkedRows} {kind} rows reached veraPDF");
    }

    // ── The canvas members: each refuses a null character, and the refused call leaves no trace ──

    [Fact]
    public void Iso32000_2_7_3_5_EveryCanvasMemberThatTakesAResourceNameRefusesTheNullCharacterAndWritesNothing()
    {
        var members = new (string Name, string Param, Action<PdfCanvas> Call)[]
        {
            ("SetFillColorSpace", "resourceName", c => c.SetFillColorSpace("C\0")),
            ("SetStrokeColorSpace", "resourceName", c => c.SetStrokeColorSpace("C\0")),
            ("SetFontByName", "resourceName", c => c.SetFontByName("F\0", 12)),
            ("DoXObject", "resourceName", c => c.DoXObject("I\0")),
            ("BeginMarkedContent", "tag", c => c.BeginMarkedContent("T\0")),
        };
        foreach (var (name, param, call) in members)
        {
            using var doc = NewNameDocument(PdfConformance.None);
            var page = doc.AddPage();
            var control = doc.AddPage();
            var canvas = new PdfCanvas(page).SaveState();
            var refusal = Assert.Throws<ArgumentException>(() => call(canvas));
            Assert.True(param == refusal.ParamName, $"{name} reported {refusal.ParamName}");

            canvas.RestoreState().Finish();
            new PdfCanvas(control).SaveState().RestoreState().Finish();
            Assert.Equal(control.ContentBytes, page.ContentBytes);
        }
    }

    [Fact]
    public void Iso32000_2_7_3_5_AMarkedContentTagThatRefusedDoesNotUseUpAnMcid()
    {
        using var doc = NewNameDocument(PdfConformance.None);
        var page = doc.AddPage();
        var canvas = new PdfCanvas(page);
        Assert.Throws<ArgumentException>(() => canvas.BeginMarkedContent("T\0"));
        Assert.Equal(0, canvas.BeginMarkedContent("P"));
    }

    [Fact]
    public void ARefusedMarkedContentTagIsNotJudgedByThePdfASave()
    {
        using var doc = NewNameDocument(PdfConformance.PdfA2b);
        var canvas = new PdfCanvas(doc.AddPage());
        Assert.Throws<ArgumentException>(() => canvas.BeginMarkedContent(new string('T', 128) + "\0"));
        canvas.BeginMarkedContent("P");
        canvas.EndMarkedContent().Finish();

        Assert.NotEmpty(SaveKeepingDocument(doc));
    }

    // ── A Standard-14 font resource: the name is judged where it enters ──

    private static PdfDocument BuildStandard14Document(bool tryNullName, bool tryCollision)
    {
        var doc = NewNameDocument(PdfConformance.None);
        var page = doc.AddPage();
        if (tryNullName)
        {
            var refusal = Assert.Throws<ArgumentException>(() => new PdfFontResource(Standard14.Helvetica, "F\0x"));
            Assert.Equal("resourceName", refusal.ParamName);
        }

        var canvas = new PdfCanvas(page);
        var first = new PdfFontResource(Standard14.Helvetica, "F漢");
        canvas.BeginText().SetFont(first, 12);
        if (tryCollision)
        {
            var refusal = Assert.Throws<ArgumentException>(
                () => canvas.SetFont(new PdfFontResource(Standard14.Courier, "F字"), 12));
            Assert.Equal("font", refusal.ParamName);
        }

        canvas.SetTextMatrix(1, 0, 0, 1, 72, 720).ShowText("Hi").EndText().Finish();
        return doc;
    }

    [Fact]
    public void Iso32000_2_7_3_5_AStandard14FontNameWithTheNullCharacterIsRefusedAndTheDocumentSavesAsIfItWereNotAsked()
    {
        using var clean = BuildStandard14Document(tryNullName: false, tryCollision: false);
        using var asked = BuildStandard14Document(tryNullName: true, tryCollision: false);
        Assert.Equal(SaveKeepingDocument(clean), SaveKeepingDocument(asked));
    }

    [Fact]
    public void Iso32000_2_7_3_7_TwoStandard14FontNamesThatDifferOnlyAboveU00FFAreRefusedAtTheSecondUse()
    {
        // Both would be written /F? in the page's font dictionary, and 7.3.7 allows a key once.
        using var clean = BuildStandard14Document(tryNullName: false, tryCollision: false);
        using var asked = BuildStandard14Document(tryNullName: false, tryCollision: true);
        Assert.Equal(SaveKeepingDocument(clean), SaveKeepingDocument(asked));

        // The same name used twice is one name.
        using var doc = NewNameDocument(PdfConformance.None);
        var canvas = new PdfCanvas(doc.AddPage());
        var font = new PdfFontResource(Standard14.Helvetica, "F漢");
        canvas.BeginText().SetFont(font, 12).SetFont(new PdfFontResource(Standard14.Helvetica, "F漢"), 10).EndText().Finish();
    }

    // ── 7.3.7: two names that are one key ──

    [Theory]
    [InlineData("I漢", "I字")]
    [InlineData("IA", "I\u0100")]
    public void Iso32000_2_7_3_7_TwoResourceNamesWrittenAsTheSameBytesAreRefusedAtTheSecondRegistration(string first, string second)
    {
        foreach (var kind in new[] { ResourceKind.Image, ResourceKind.Icc })
        {
            using var doc = NewNameDocument(PdfConformance.None);
            var page = doc.AddPage();
            RegisterResource(doc, page, kind, first);
            DrawResource(page, kind, first);
            var refusal = Assert.Throws<ArgumentException>(() => RegisterResource(doc, page, kind, second));
            Assert.Equal("resourceName", refusal.ParamName);

            // the refused call added nothing, so the document saves as one with the first name only.
            using var fresh = NewResourceDocument(PdfConformance.None, kind, first);
            Assert.Equal(SaveKeepingDocument(fresh), SaveKeepingDocument(doc));
        }
    }

    [Fact]
    public void Iso32000_2_7_3_7_ASurrogatePairAndALoneSurrogateAreWrittenAsTheSameBytesAsOtherNames()
    {
        // Built here: xunit's theory data cannot carry a surrogate. Each unit of a pair is written as '?'.
        var pair = "I" + char.ConvertFromUtf32(0x1F600);
        var lone = "I" + (char)0xD800;
        foreach (var (first, second) in new[] { (pair, "I\u6F22\u5B57"), ("I\u6F22\u5B57", pair), (lone, "I\u6F22"), ("I\u6F22", lone) })
        {
            using var doc = NewNameDocument(PdfConformance.None);
            var page = doc.AddPage();
            RegisterResource(doc, page, ResourceKind.Image, first);
            var refusal = Assert.Throws<ArgumentException>(() => RegisterResource(doc, page, ResourceKind.Image, second));
            Assert.Equal("resourceName", refusal.ParamName);
        }
    }

    [Fact]
    public void Iso32000_2_7_3_7_TheSameResourceNameTwiceAndTwoDifferentNamesAreNotACollision()
    {
        using var doc = NewNameDocument(PdfConformance.None);
        var page = doc.AddPage();
        RegisterResource(doc, page, ResourceKind.Image, "I漢");
        RegisterResource(doc, page, ResourceKind.Image, "I漢");
        RegisterResource(doc, page, ResourceKind.Image, "Other");
        RegisterResource(doc, page, ResourceKind.Icc, "I漢");
        Assert.NotEmpty(SaveKeepingDocument(doc));
    }

    private const string PageClashTail =
        " A character above U+00FF is written as one Latin-1 byte, and a dictionary holds one entry per key (ISO 32000-2, 7.3.7).";

    private const string FinishAdvice =
        " Name the PdfFontResource differently. This call changed nothing.";

    private static Scan.PDict ResourceBehind(byte[] pdf, string category, string written)
    {
        var parsed = Scan.Parse(pdf);
        var page = AllDictionaries(parsed).Single(d => d["Type"] is Scan.PName { Raw: "Page" });
        var resources = (Scan.PDict)parsed.Resolve(page["Resources"])!;
        var entries = (Scan.PDict)parsed.Resolve(resources[category])!;
        return (Scan.PDict)parsed.Resolve(entries[written])!;
    }

    private sealed class ShowsOwnFontName(string fontName) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => LayoutResult.Full(context.Area);

        public void Draw(DrawContext context) =>
            context.Canvas.BeginText().SetFont(new PdfFontResource(Standard14.Helvetica, fontName), 12)
                .ShowText("x").EndText();
    }

    [Fact]
    public void Iso32000_2_7_3_7_ALayoutSaveNamesThePageAndSaysThatTheDocumentIsSpent()
    {
        using var doc = new LayoutDocument();
        doc.Add(new Paragraph("Hello", new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVu), FontSize = 11 }));
        doc.Add(new ShowsOwnFontName(LooksLikeTT1));

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(Stream.Null));

        Assert.Equal(
            "Finish cannot add this canvas to page 1: the font resource name '\u0164T1' is written as the same bytes as "
            + "'TT1', which the page already holds." + PageClashTail + FinishAdvice
            + " This Document cannot be saved again, so build a new one with the corrected value.",
            refusal.Message);
    }

    [Fact]
    public void Iso32000_2_7_3_7_APageThatNoDocumentWritesIsJudgedByFinishToo()
    {
        var page = new PdfPage(PageSize.A4);
        CanvasShowing(page, "F\u6F22", "one").Finish();
        var second = CanvasShowing(page, "F\u5B57", "two");

        var refusal = Assert.Throws<InvalidOperationException>(second.Finish);

        Assert.Equal(
            "Finish cannot add this canvas to the page: the font resource name 'F\u5B57' is written as the same bytes as "
            + "'F\u6F22', which the page already holds." + PageClashTail + FinishAdvice
            + " Draw the content on a new PdfCanvas.",
            refusal.Message);
    }

    private static PdfCanvas CanvasShowing(PdfPage page, string fontName, string text, Standard14 face = Standard14.Helvetica)
    {
        var canvas = new PdfCanvas(page);
        canvas.BeginText().SetFont(new PdfFontResource(face, fontName), 12)
            .SetTextMatrix(1, 0, 0, 1, 72, 720).ShowText(text).EndText();
        return canvas;
    }

    private static int NameTokens(byte[] pdf, string written) =>
        Scan.Parse(pdf).Tokens.Count(t => t.Kind == 'N' && t.Raw == written);

    [Theory]
    [MemberData(nameof(NameClaimData))]
    public void Iso32000_2_7_3_7_FontNamesOfTwoCanvasesOnOnePageAreRefusedAtTheSecondFinish(PdfConformance claim)
    {
        using var doc = NewNameDocument(claim);
        var page = doc.AddPage();
        CanvasShowing(page, "F\u6F22", "one").Finish();
        var second = CanvasShowing(page, "F\u5B57", "two");
        var before = page.ContentBytes!.ToArray();

        var refusal = Assert.Throws<InvalidOperationException>(second.Finish);

        Assert.Equal(
            "Finish cannot add this canvas to page 1: the font resource name 'F\u5B57' is written as the same bytes as "
            + "'F\u6F22', which the page already holds." + PageClashTail + FinishAdvice
            + " The document can still be saved: draw the content on a new PdfCanvas.",
            refusal.Message);
        Assert.Equal(before, page.ContentBytes!.ToArray());
    }

    [Fact]
    public void Iso32000_2_7_3_7_ARefusedFinishLeavesThePageWithOneFontKeyAndTheDocumentSaves()
    {
        using var doc = NewNameDocument(PdfConformance.None);
        var page = doc.AddPage();
        var first = CanvasShowing(page, "F\u6F22", "one");
        first.SetFillAlpha(0.5);
        first.Finish();
        var second = CanvasShowing(page, "F\u5B57", "two");
        second.SetFillAlpha(0.2);
        Assert.Throws<InvalidOperationException>(second.Finish);

        var pdf = SaveKeepingDocument(doc);
        // The resource key and the use in the content.
        Assert.Equal(2, NameTokens(pdf, "F?"));
        Assert.Equal("0.5", ((Scan.PNum)ResourceBehind(pdf, "ExtGState", "GS1")["ca"]!).Raw);
    }

    [Fact]
    public void Iso32000_2_7_3_7_ARefusedFinishClaimsNoneOfItsNames()
    {
        using var doc = NewNameDocument(PdfConformance.None);
        var page = doc.AddPage();
        CanvasShowing(page, "F\u6F22", "one").Finish();
        var refused = CanvasShowing(page, "G\u6F22", "two");
        refused.SetFont(new PdfFontResource(Standard14.Courier, "F\u5B57"), 10);
        Assert.Throws<InvalidOperationException>(refused.Finish);

        // "G" and U+5B57 is written like the refused canvas's first name, which the page never took.
        CanvasShowing(page, "G\u5B57", "three").Finish();
    }

    [Fact]
    public void Iso32000_2_7_3_7_ACanvasThatIsNeverFinishedClaimsNoFontName()
    {
        using var doc = NewNameDocument(PdfConformance.None);
        var page = doc.AddPage();
        CanvasShowing(page, "F\u6F22", "abandoned");

        CanvasShowing(page, "F\u5B57", "kept").Finish();

        Assert.Equal(2, NameTokens(SaveKeepingDocument(doc), "F?"));
    }

    [Fact]
    public void Iso32000_2_7_3_7_OneFontNameOnTwoCanvasesOfAPageIsStillOneEntry()
    {
        using var doc = NewNameDocument(PdfConformance.None);
        var page = doc.AddPage();
        CanvasShowing(page, "F\u6F22", "one").Finish();
        // The same name for another face is a valid file, and is written as before.
        CanvasShowing(page, "F\u6F22", "two", Standard14.Courier).Finish();

        var pdf = SaveKeepingDocument(doc);
        Assert.Equal(2, NameTokens(pdf, "F?"));
        Assert.Equal("Courier", ((Scan.PName)ResourceBehind(pdf, "Font", "F?")["BaseFont"]!).Raw);
    }

    [Fact]
    public void Iso32000_2_7_3_7_FontNamesOfTwoPagesAreNotCompared()
    {
        using var doc = NewNameDocument(PdfConformance.None);
        CanvasShowing(doc.AddPage(), "F\u6F22", "one").Finish();
        CanvasShowing(doc.AddPage(), "F\u5B57", "two").Finish();

        Assert.NotEmpty(SaveKeepingDocument(doc));
    }

    // U+0164 is written as 'T', so this name and the first embedded font's "TT1" are one key.
    private const string LooksLikeTT1 = "\u0164T1";

    [Fact]
    public void Iso32000_2_7_3_7_AnEmbeddedFontBesideAFontResourceWrittenAsItsNameIsRefused()
    {
        Assert.Equal("TT1", Encoding.Latin1.GetString(WrittenName(LooksLikeTT1)));
        using var doc = NewNameDocument(PdfConformance.None);
        var page = doc.AddPage();
        CanvasShowing(page, LooksLikeTT1, "one").Finish();
        var handle = doc.UseTrueTypeFont(DejaVu);

        var refusal = Assert.Throws<ArgumentException>(() => doc.RegisterEmbeddedFontUsage(page, handle));

        Assert.Equal("handle", refusal.ParamName);
        Assert.Equal(
            new ArgumentException(
                "The embedded font cannot be added to page 1: its resource name 'TT1' is written as the same bytes as "
                + "'\u0164T1', which the page already holds." + PageClashTail
                + " Name the PdfFontResource that holds '\u0164T1' differently. Nothing was registered. This document "
                + "can still be saved: draw this font on another page, or build a new document.",
                "handle").Message,
            refusal.Message);
        // The resource key and the use in the content.
        Assert.Equal(2, NameTokens(SaveKeepingDocument(doc), "TT1"));
    }

    [Fact]
    public void Iso32000_2_7_3_7_AFontResourceWrittenAsARegisteredEmbeddedFontIsRefusedAtFinish()
    {
        using var doc = NewNameDocument(PdfConformance.None);
        var page = doc.AddPage();
        doc.RegisterEmbeddedFontUsage(page, doc.UseTrueTypeFont(DejaVu));
        var canvas = CanvasShowing(page, LooksLikeTT1, "one");

        Assert.Throws<InvalidOperationException>(canvas.Finish);
    }

    [Fact]
    public void Iso32000_2_7_3_7_AFontResourceNamedExactlyAsAnEmbeddedFontIsStillAccepted()
    {
        using var doc = NewNameDocument(PdfConformance.None);
        var page = doc.AddPage();
        CanvasShowing(page, "TT1", "one").Finish();
        doc.RegisterEmbeddedFontUsage(page, doc.UseTrueTypeFont(DejaVu));

        // The embedded font takes the Standard-14 font's place behind the name.
        Assert.Equal("Type0", ((Scan.PName)ResourceBehind(SaveKeepingDocument(doc), "Font", "TT1")["Subtype"]!).Raw);
    }

    [Fact]
    public void Iso32000_2_7_3_7_APageOfAnotherDocumentIsNotJudged()
    {
        using var other = NewNameDocument(PdfConformance.None);
        var foreignPage = other.AddPage();
        CanvasShowing(foreignPage, LooksLikeTT1, "one").Finish();
        using var doc = NewNameDocument(PdfConformance.None);
        doc.AddPage();

        doc.RegisterEmbeddedFontUsage(foreignPage, doc.UseTrueTypeFont(DejaVu));

        Assert.NotEmpty(SaveKeepingDocument(doc));
    }

    // ── What a refusal message holds ──

    [Fact]
    public void Iso19005_2_6_1_13_ARefusalMessageNamesTheOffenderCutAfter40Characters()
    {
        var longName = new string('N', 5000);
        using var nullDoc = NewNameDocument(PdfConformance.None);
        var nullPage = nullDoc.AddPage();
        var nullRefusal = Assert.Throws<ArgumentException>(() => RegisterResource(nullDoc, nullPage, ResourceKind.Image, longName + "\0"));
        Assert.True(nullRefusal.Message.Length < 400, $"message is {nullRefusal.Message.Length} characters");
        Assert.Contains(new string('N', 40) + "...", nullRefusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('N', 41), nullRefusal.Message, StringComparison.Ordinal);

        using var longDoc = NewResourceDocument(PdfConformance.PdfA2b, ResourceKind.Image, longName);
        var longRefusal = Assert.Throws<ArgumentException>(() => SaveKeepingDocument(longDoc));
        Assert.True(longRefusal.Message.Length < 400, $"message is {longRefusal.Message.Length} characters");
        Assert.DoesNotContain(new string('N', 41), longRefusal.Message, StringComparison.Ordinal);

        using var clashDoc = NewNameDocument(PdfConformance.None);
        var clashPage = clashDoc.AddPage();
        RegisterResource(clashDoc, clashPage, ResourceKind.Image, longName + "漢");
        var clashRefusal = Assert.Throws<ArgumentException>(() => RegisterResource(clashDoc, clashPage, ResourceKind.Image, longName + "字"));
        Assert.True(clashRefusal.Message.Length < 400, $"message is {clashRefusal.Message.Length} characters");
        Assert.DoesNotContain(new string('N', 41), clashRefusal.Message, StringComparison.Ordinal);
    }

    // ── The cost of the collision check ──

    [Fact]
    public void Iso32000_2_7_3_7_RegisteringNamesCostsTimeAndMemoryInProportionToTheirNumber()
    {
        var image = Images.PngImageLoader.Load(TinyPng());
        using var doc = NewNameDocument(PdfConformance.None);
        var page = doc.AddPage();
        doc.RegisterImageXObject(page, image, "Warm");

        // A scan of the names already registered would allocate about 1.6 MB per registration at this
        // count. The bound is allocation, not time (#400).
        const int count = 100_000;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < count; i++)
            doc.RegisterImageXObject(page, image, "Im" + i);
        var perRegistration = (GC.GetAllocatedBytesForCurrentThread() - before) / count;
        Assert.True(perRegistration < 1024, $"{perRegistration} bytes allocated per registration");
    }

    [Fact]
    public void Iso32000_2_7_3_7_AVeryLongNameOnThePageIsNotEncodedAgainByLaterRegistrations()
    {
        var image = Images.PngImageLoader.Load(TinyPng());
        using var doc = NewNameDocument(PdfConformance.None);
        var page = doc.AddPage();
        doc.RegisterImageXObject(page, image, new string('L', 10_000_000));

        // Encoding the 10 MB name again for each of these would allocate about 10 GB.
        const int count = 1000;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < count; i++)
            doc.RegisterImageXObject(page, image, "Im" + i);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated < 64L * 1024 * 1024, $"{allocated} bytes allocated for {count} registrations");
    }

    // ── A marked-content tag and a table header scope are names too ──

    private static PdfDocument BuildTaggedDocument(PdfConformance claim, string tag, string? scope)
    {
        var doc = NewNameDocument(claim);
        doc.Tagged = true;
        var page = doc.AddPage();
        var canvas = new PdfCanvas(page);
        var mcid = canvas.BeginMarkedContent(tag);
        canvas.EndMarkedContent().Finish();
        doc.RegisterStructElem(new PdfStructElem("TH") { Page = page, Mcid = mcid, TableHeaderScope = scope });
        return doc;
    }

    [Theory]
    [MemberData(nameof(PdfAClaimData))]
    public void Iso19005_2_6_1_13_AMarkedContentTagAndAScopeOver127BytesAreRefusedBySaveUnderAClaim(PdfConformance claim)
    {
        using var longTag = BuildTaggedDocument(claim, new string('T', 128), "Row");
        var tagRefusal = Assert.Throws<ArgumentException>(() => SaveKeepingDocument(longTag));
        Assert.Equal("tag", tagRefusal.ParamName);
        longTag.Conformance = PdfConformance.None;
        using var freshTag = BuildTaggedDocument(PdfConformance.None, new string('T', 128), "Row");
        Assert.Equal(SaveKeepingDocument(freshTag), SaveKeepingDocument(longTag));

        using var longScope = BuildTaggedDocument(claim, "P", new string('R', 128));
        var scopeRefusal = Assert.Throws<ArgumentException>(() => SaveKeepingDocument(longScope));
        Assert.Equal("value", scopeRefusal.ParamName);
        longScope.Conformance = PdfConformance.None;
        using var freshScope = BuildTaggedDocument(PdfConformance.None, "P", new string('R', 128));
        Assert.Equal(SaveKeepingDocument(freshScope), SaveKeepingDocument(longScope));

        using var edge = BuildTaggedDocument(claim, new string('T', 127), new string('R', 127));
        Assert.NotEmpty(SaveKeepingDocument(edge));
    }

    [Fact]
    public void Iso19005_2_6_1_13_AMarkedContentTagAndAScopeOf127BytesAreWrittenInFullAndNo6113RuleFails()
    {
        using var doc = BuildTaggedDocument(PdfConformance.PdfA2b, new string('T', 127), new string('R', 127));
        var bytes = SaveKeepingDocument(doc);
        // The construct: the tag in the content stream and the scope in the attribute dictionary, 127 bytes each.
        Assert.Equal(1, Scan.Parse(bytes).Tokens.Count(t => t.Kind == 'N' && t.Raw == new string('T', 127)));
        Assert.Equal(1, Scan.Parse(bytes).Tokens.Count(t => t.Kind == 'N' && t.Raw == new string('R', 127)));
        var (_, failed) = VeraPdf("2b", bytes);
        Assert.DoesNotContain(failed, f => f.StartsWith("6.1.13", StringComparison.Ordinal));
    }

    [Fact]
    public void Iso32000_2_7_3_5_AScopeAndATagOf300BytesAreWrittenUnderNoClaim()
    {
        using var doc = BuildTaggedDocument(PdfConformance.None, new string('T', 300), new string('R', 300));
        var bytes = SaveKeepingDocument(doc);
        Assert.Equal(1, Scan.Parse(bytes).Tokens.Count(t => t.Kind == 'N' && t.Raw == new string('T', 300)));
        Assert.Equal(1, Scan.Parse(bytes).Tokens.Count(t => t.Kind == 'N' && t.Raw == new string('R', 300)));
    }

    [Fact]
    public void Iso32000_2_7_3_5_ATableHeaderScopeWithTheNullCharacterIsRefusedByTheSetterAndKeepsItsValue()
    {
        var elem = new PdfStructElem("TH") { TableHeaderScope = "Row" };
        var refusal = Assert.Throws<ArgumentException>(() => elem.TableHeaderScope = "Ro\0w");
        Assert.Equal("value", refusal.ParamName);
        Assert.Equal("Row", elem.TableHeaderScope);
        elem.TableHeaderScope = null;
        Assert.Null(elem.TableHeaderScope);
    }

    // ── An embedded font whose name holds the null character: refused where it is registered ──

    [Fact]
    public void Iso32000_2_7_3_5_AFontWithTheNullCharacterInItsNameIsRefusedByEveryLayoutEntryPointAndTheDocumentStaysUsable()
    {
        var nullFont = FontWithName("A\0B");
        using var dir = new TempDir();
        var path = dir.Path("null-name.ttf");
        File.WriteAllBytes(path, nullFont);

        static LayoutDocument NewLayoutDocument() =>
            new() { Timestamp = Pinned, DocumentId = PinnedId, Language = "en-US" };

        static void AddHello(LayoutDocument doc)
        {
            var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVu), FontSize = 11 };
            doc.Add(new Paragraph("Hello", style));
        }

        using var fresh = NewLayoutDocument();
        AddHello(fresh);
        var expected = Save(fresh);

        var entries = new Action<LayoutDocument>[]
        {
            d => d.UseTrueTypeFont(nullFont),
            d => d.LoadTrueTypeFont(path),
            d => d.LoadTrueTypeFontAsync(path, TestContext.Current.CancellationToken).GetAwaiter().GetResult(),
        };
        foreach (var entry in entries)
        {
            var doc = NewLayoutDocument();
            var refusal = Assert.Throws<ArgumentException>(() => entry(doc));
            Assert.Equal("fontData", refusal.ParamName);
            AddHello(doc);
            Assert.Equal(expected, Save(doc));
        }
    }

    [Fact]
    public void Iso19005_2_6_1_13_ALayoutSaveThatRefusesAFontNameCannotBeRepeated()
    {
        var doc = new LayoutDocument { Conformance = PdfConformance.PdfA2b, Timestamp = Pinned, DocumentId = PinnedId };
        var handle = doc.UseTrueTypeFont(FontWithName(new string('P', 121)));
        doc.Add(new Paragraph("Hello", new TextStyle { FontRef = handle, FontSize = 11 }));
        using var ms = new MemoryStream();
        var refusal = Assert.Throws<ArgumentException>(() => doc.Save(ms));
        Assert.Equal("handle", refusal.ParamName);
        Assert.Equal(0, ms.Length);

        // The layout had started, so the document cannot be saved again, as the Save documentation says.
        Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));
        doc.Dispose();
    }

    // ── Every save path judges the names before it writes ──

    [Fact]
    public async Task Iso19005_2_6_1_13_SaveAsyncAndPrepareForSigningRefuseAFontNameBeforeWritingAndLeaveTheDocumentUsable()
    {
        var font = FontWithName(new string('P', 121));
        using var doc = NewNameDocument(PdfConformance.PdfA2b);
        DrawHelloIn(doc, font);

        using var stream = new MemoryStream();
        var asyncRefusal = await Assert.ThrowsAsync<ArgumentException>(
            () => doc.SaveAsync(stream, TestContext.Current.CancellationToken));
        Assert.Equal("handle", asyncRefusal.ParamName);
        Assert.Equal(0, stream.Length);

        var options = new SignaturePlaceholderOptions { SigningTime = Pinned };
        var signingRefusal = Assert.Throws<ArgumentException>(() => doc.PrepareForSigning(options));
        Assert.Equal("handle", signingRefusal.ParamName);

        // With the claim cleared the document prepares for signing as a fresh one does.
        doc.Conformance = PdfConformance.None;
        using var fresh = NewNameDocument(PdfConformance.None);
        DrawHelloIn(fresh, font);
        Assert.Equal(fresh.PrepareForSigning(options), doc.PrepareForSigning(options));
    }

    [Fact]
    public void Iso19005_2_6_1_13_APdfAResourceNameOver127BytesIsRefusedByPrepareForSigning()
    {
        var name = new string('I', 128);
        using var doc = NewResourceDocument(PdfConformance.PdfA2b, ResourceKind.Image, name);
        var options = new SignaturePlaceholderOptions { SigningTime = Pinned };
        var refusal = Assert.Throws<ArgumentException>(() => doc.PrepareForSigning(options));
        Assert.Equal("resourceName", refusal.ParamName);
        doc.Conformance = PdfConformance.None;
        using var fresh = NewResourceDocument(PdfConformance.None, ResourceKind.Image, name);
        Assert.Equal(fresh.PrepareForSigning(options), doc.PrepareForSigning(options));
    }

    // ── An input with two faults keeps the exception type it had before the name rules ──

    [Theory]
    [InlineData(ResourceKind.Image)]
    [InlineData(ResourceKind.Icc)]
    public void ANullPageIsRefusedBeforeAResourceNameWithTheNullCharacter(ResourceKind kind)
    {
        using var doc = NewNameDocument(PdfConformance.None);

        Assert.Throws<ArgumentNullException>(() => RegisterResource(doc, null!, kind, "I\0"));
    }

    [Fact]
    public void AnUnknownDestinationIsRefusedBeforeALongResourceName()
    {
        using var doc = NewResourceDocument(PdfConformance.PdfA2b, ResourceKind.Image, new string('I', 128));
        var page = doc.AddPage();
        doc.RegisterLinkAnnotation(page, new VellumPdf.Annotations.PdfLinkAnnotation
        {
            Rect = new PdfRectangle(10, 10, 60, 30),
            DestName = "nowhere",
        });

        Assert.Throws<InvalidOperationException>(() => SaveKeepingDocument(doc));
        var options = new SignaturePlaceholderOptions { SigningTime = Pinned };
        Assert.Throws<InvalidOperationException>(() => doc.PrepareForSigning(options));
    }

    // ── What the save-time check reads ──

    [Fact]
    public void Iso19005_2_6_1_13_ContentSetDirectlyDropsTheCanvassTag()
    {
        using var doc = NewNameDocument(PdfConformance.PdfA2b);
        var page = doc.AddPage();
        var canvas = new PdfCanvas(page);
        canvas.BeginMarkedContent(new string('T', 128));
        canvas.EndMarkedContent().Finish();
        page.ContentBytes = "q Q\n"u8.ToArray();

        Assert.NotEmpty(SaveKeepingDocument(doc));
    }

    [Fact]
    public void Iso19005_2_6_1_13_AScopeIsJudgedAsItIsWrittenWithoutItsSurroundingSpaces()
    {
        using var doc = BuildTaggedDocument(PdfConformance.PdfA2b, "P", "  " + new string('R', 127) + "  ");

        var bytes = SaveKeepingDocument(doc);
        Assert.Equal(1, Scan.Parse(bytes).Tokens.Count(t => t.Kind == 'N' && t.Raw == new string('R', 127)));
    }

    [Fact]
    public void Iso19005_2_6_1_13_AResourceNameOnTheSecondPageIsJudged()
    {
        using var doc = NewResourceDocument(PdfConformance.PdfA2b, ResourceKind.Image, "Ok");
        var second = doc.AddPage();
        RegisterResource(doc, second, ResourceKind.Image, new string('I', 128));
        DrawResource(second, ResourceKind.Image, new string('I', 128));

        var refusal = Assert.Throws<ArgumentException>(() => SaveKeepingDocument(doc));
        Assert.Equal("resourceName", refusal.ParamName);
    }

    // A glyf program and a CFF program the subsetter reduces carry the six-letter tag; a CFF program it
    // cannot reduce is written whole and has none, so a name of 121 to 127 bytes is valid there as written.
    [Theory]
    [InlineData(false, 120, true)]
    [InlineData(false, 121, false)]
    [InlineData(true, 120, true)]
    [InlineData(true, 121, true)]
    [InlineData(true, 127, true)]
    [InlineData(true, 128, false)]
    public void Iso19005_2_6_1_13_AFontNameIsJudgedByTheTagThatIsWritten(bool wholeCff, int nameBytes, bool accepted)
    {
        var tables = new Dictionary<string, byte[]> { ["name"] = PostScriptNameTable(new string('P', nameBytes)) };
        if (wholeCff)
            tables["CFF "] = [1, 0, 4, 1];
        var program = EmbeddedFontFixtures.WithTables(
            wholeCff ? EmbeddedFontFixtures.Load("SourceSans3-ExtraLight.otf") : DejaVu, add: tables);
        using var doc = NewNameDocument(PdfConformance.PdfA2b);
        DrawHelloIn(doc, program);
        if (!accepted)
        {
            Assert.Equal("handle", Assert.Throws<ArgumentException>(() => SaveKeepingDocument(doc)).ParamName);
            return;
        }

        var baseFont = BaseFontBytes(SaveKeepingDocument(doc));
        // The construct: the tag is in the file for the glyf program and absent for the whole CFF one.
        Assert.Equal(wholeCff ? nameBytes : nameBytes + 7, baseFont.Length);
        Assert.Equal(!wholeCff, baseFont.Contains((byte)'+'));
    }
}
