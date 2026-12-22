// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using VellumPdf.Canvas;
using VellumPdf.Conformance.Rules;
using VellumPdf.Document;
using VellumPdf.Encryption;
using VellumPdf.Fonts;
using VellumPdf.Reader;
using VellumPdf.Signing;
using Claim = VellumPdf.Document.PdfConformance;

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// The property-list members of <see cref="PdfCanvas"/> on the save paths: what each path writes, what a PDF/A save
/// refuses (ISO 19005-2, 6.1.13), and what the content reads back as.
/// </summary>
public sealed class PdfCanvasPropertyListSaveTests
{
    private static readonly Claim[] Claims =
        [Claim.None, Claim.PdfA2b, Claim.PdfA2u, Claim.PdfA2a, Claim.PdfUA1];

    private static readonly string[] Paths =
        ["Save", "SaveAsync", "Linearize", "ObjectStreams", "PrepareForSigning", "Sign"];

    private static bool IsPdfA(Claim claim) =>
        claim is Claim.PdfA2b or Claim.PdfA2u or Claim.PdfA2a;

    private static PdfDocument NewDocument(Claim claim)
    {
        var doc = new PdfDocument { Conformance = claim, Language = "en" };
        doc.Info.Title = "Property lists";
        return doc;
    }

    private static byte[] Write(PdfDocument doc, string path)
    {
        var ms = new MemoryStream();
        switch (path)
        {
            case "Save":
                doc.Save(ms);
                break;
            case "SaveAsync":
                doc.SaveAsync(ms, TestContext.Current.CancellationToken).GetAwaiter().GetResult();
                break;
            case "Linearize":
                doc.Linearize = true;
                doc.Save(ms);
                break;
            case "ObjectStreams":
                doc.UseObjectStreams = true;
                doc.Save(ms);
                break;
            case "PrepareForSigning":
                return doc.PrepareForSigning(new SignaturePlaceholderOptions());
            default:
                using (var rsa = RSA.Create(2048))
                {
                    var request = new CertificateRequest(
                        "CN=Test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                    using var cert = request.CreateSelfSigned(
                        DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
                    doc.Sign(ms, new PdfSignatureSettings { Certificate = cert });
                }

                break;
        }

        return ms.ToArray();
    }

    private static byte[] PageContent(byte[] pdf, string? password = null)
    {
        using var reader = password is null
            ? PdfReader.Open(pdf)
            : PdfReader.Open(pdf, new PdfReaderOptions { Password = password });
        var context = new PreflightContext(reader, PdfConformance.PdfUA1, []);
        return ContentStreamUsage.GetPageContent(context, context.EnumeratePages().First())!;
    }

    // One page that uses the three members; returns the canvas's own bytes.
    private static byte[] DrawAll(PdfDocument doc)
    {
        var page = doc.AddPage(PageSize.A4);
        var canvas = new PdfCanvas(page);
        canvas.BeginArtifactMarkedContent(
            PdfArtifactType.Pagination, PdfArtifactSubtype.Header, new PdfRectangle(10, 800, 100, 820), PdfPageEdges.Top);
        canvas.EndMarkedContent();
        canvas.BeginMarkedContent("P", "en", "Lilith (\u65E5)");
        canvas.BeginSpanMarkedContent("fr", "x\\y\r");
        canvas.EndMarkedContent();
        canvas.EndMarkedContent();
        canvas.Finish();
        return page.ContentBytes!;
    }

    public static TheoryData<string, Claim> Matrix()
    {
        var data = new TheoryData<string, Claim>();
        foreach (var path in Paths)
        {
            foreach (var claim in Claims)
                data.Add(path, claim);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public void EverySavePathWritesTheCanvasBytes(string path, Claim claim)
    {
        using var doc = NewDocument(claim);
        var drawn = DrawAll(doc);

        var content = PageContent(Write(doc, path));

        Assert.Equal([.. drawn, (byte)'\n'], content);
    }

    [Theory]
    [InlineData("Save", Claim.None)]
    [InlineData("Save", Claim.PdfUA1)]
    [InlineData("SaveAsync", Claim.None)]
    [InlineData("SaveAsync", Claim.PdfUA1)]
    public void AnEncryptedSaveDoesNotEncryptTheInlineStringsASecondTime(string path, Claim claim)
    {
        using var doc = NewDocument(claim);
        var drawn = DrawAll(doc);
        doc.Encrypt(new PdfEncryptionSettings { UserPassword = "openme" });

        var content = PageContent(Write(doc, path), "openme");

        Assert.Equal([.. drawn, (byte)'\n'], content);
    }

    [Theory]
    [InlineData(Claim.PdfA2b)]
    [InlineData(Claim.PdfA2u)]
    [InlineData(Claim.PdfA2a)]
    public void AnEncryptedPdfASaveIsRefused(Claim claim)
    {
        using var doc = NewDocument(claim);
        DrawAll(doc);
        doc.Encrypt(new PdfEncryptionSettings { UserPassword = "openme" });

        Assert.Throws<InvalidOperationException>(() => Write(doc, "Save"));
        Assert.Throws<InvalidOperationException>(() => Write(doc, "SaveAsync"));
    }

    // ── The PDF/A-2 limits ──────────────────────────────────────────────────

    private static readonly string LongLang = "x" + string.Concat(Enumerable.Repeat("-abcdefgh", 3640)) + "-abcde";

    // The first value above the limit that 15 significant digits can tell from it.
    private const double Over = 3.40300000000001e38;

    // A value, the parameter a PDF/A save names when it refuses it (null: it saves under every claim), and the call.
    private static readonly Dictionary<string, (string? Parameter, Action<PdfCanvas> Call)> Limits = new()
    {
        ["tag-127"] = (null, c => c.BeginMarkedContent(new string('a', 127), "en")),
        ["tag-127-latin1"] = (null, c => c.BeginMarkedContent(new string('\u00E9', 127), "en")),
        ["tag-128"] = ("tag", c => c.BeginMarkedContent(new string('a', 128), "en")),
        ["tag-128-latin1"] = ("tag", c => c.BeginMarkedContent(new string('\u00E9', 128), lang: null)),
        ["text-32767-ascii"] = (null, c => c.BeginSpanMarkedContent(actualText: new string('a', 32767))),
        ["text-32768-ascii"] = ("actualText", c => c.BeginSpanMarkedContent(actualText: new string('a', 32768))),
        ["text-32767-parens"] = (null, c => c.BeginSpanMarkedContent(actualText: new string('(', 32767))),
        ["text-16382-e"] = (null, c => c.BeginSpanMarkedContent(actualText: new string('\u00E9', 16382))),
        ["text-16383-e"] = ("actualText", c => c.BeginSpanMarkedContent(actualText: new string('\u00E9', 16383))),
        ["text-8191-pairs"] = (null, c => c.BeginSpanMarkedContent(
            actualText: string.Concat(Enumerable.Repeat("\U0001F600", 8191)))),
        ["lang-32767"] = (null, c => c.BeginSpanMarkedContent(LongLang)),
        ["lang-32768"] = ("lang", c => c.BeginSpanMarkedContent(LongLang + "f")),
        ["mcid-text-32768"] = ("actualText", c => c.BeginMarkedContent("P", actualText: new string('a', 32768))),
        ["mcid-lang-32768"] = ("lang", c => c.BeginMarkedContent("P", LongLang + "f")),
        ["bbox-at-limit"] = (null, c => Box(c, 3.403e38, 2)),
        // The next double formats to the same 15 digits as the limit, so the file holds the limit.
        ["bbox-next-double"] = (null, c => Box(c, Math.BitIncrement(3.403e38), 2)),
        ["bbox-llx"] = ("bbox", c => Box(c, -Over, 0)),
        ["bbox-lly"] = ("bbox", c => Box(c, -Over, 1)),
        ["bbox-urx"] = ("bbox", c => Box(c, Over, 2)),
        ["bbox-ury"] = ("bbox", c => Box(c, Over, 3)),
        ["bbox-max"] = ("bbox", c => Box(c, double.MaxValue, 2)),
    };

    private static void Box(PdfCanvas canvas, double value, int at)
    {
        double[] box = [0, 0, 1, 1];
        box[at] = value;
        canvas.BeginArtifactMarkedContent(null, bbox: new PdfRectangle(box[0], box[1], box[2], box[3]));
    }

    public static TheoryData<string, string> LimitsByPath()
    {
        var data = new TheoryData<string, string>();
        foreach (var name in Limits.Keys)
        {
            foreach (var path in new[] { "Save", "SaveAsync", "PrepareForSigning" })
                data.Add(name, path);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(LimitsByPath))]
    public void APdfASaveRefusesAValueOverItsLimit(string name, string path)
    {
        var (parameter, call) = Limits[name];
        foreach (var claim in Claims)
        {
            using var doc = NewDocument(claim);
            var page = doc.AddPage(PageSize.A4);
            var canvas = new PdfCanvas(page);
            call(canvas);
            canvas.EndMarkedContent();
            canvas.Finish();
            var drawn = page.ContentBytes!;

            if (parameter is not null && IsPdfA(claim))
            {
                var ex = Assert.Throws<ArgumentException>(() => Write(doc, path));
                Assert.Equal(parameter, ex.ParamName);
                Assert.True(ex.Message.Length < 300, ex.Message);
            }
            else
            {
                Assert.Equal([.. drawn, (byte)'\n'], PageContent(Write(doc, path)));
            }
        }
    }

    // The save judges the largest value of each page, whichever sequence held it and whichever page that is.
    [Theory]
    [InlineData("text-32768-ascii", "text-32767-ascii", "actualText")]
    [InlineData("lang-32768", "lang-32767", "lang")]
    [InlineData("bbox-max", "bbox-at-limit", "bbox")]
    public void AnOverLimitValueIsNotReplacedByASmallerOneDrawnAfterIt(string over, string within, string parameter)
    {
        using var doc = NewDocument(Claim.PdfA2b);
        var canvas = new PdfCanvas(doc.AddPage(PageSize.A4));
        Limits[over].Call(canvas);
        canvas.EndMarkedContent();
        Limits[within].Call(canvas);
        canvas.EndMarkedContent();
        canvas.BeginSpanMarkedContent("en", "a");
        canvas.EndMarkedContent();
        Box(canvas, 1, 2);
        canvas.EndMarkedContent();
        canvas.Finish();

        Assert.Equal(parameter, Assert.Throws<ArgumentException>(() => Write(doc, "Save")).ParamName);
    }

    [Theory]
    [InlineData("text-32768-ascii", "actualText")]
    [InlineData("lang-32768", "lang")]
    [InlineData("bbox-max", "bbox")]
    public void AnOverLimitValueOnALaterPageIsRefused(string over, string parameter)
    {
        using var doc = NewDocument(Claim.PdfA2b);
        for (var i = 0; i < 3; i++)
        {
            var canvas = new PdfCanvas(doc.AddPage(PageSize.A4));
            if (i == 1)
            {
                Limits[over].Call(canvas);
                canvas.EndMarkedContent();
            }

            canvas.Finish();
        }

        Assert.Equal(parameter, Assert.Throws<ArgumentException>(() => Write(doc, "Save")).ParamName);
    }

    [Theory]
    [InlineData("tag-128")]
    [InlineData("text-32768-ascii")]
    [InlineData("bbox-max")]
    public void ARefusedSaveLeavesTheDocumentToBeSaved(string name)
    {
        var call = Limits[name].Call;

        // Redrawn by a second canvas.
        using (var doc = NewDocument(Claim.PdfA2b))
        {
            var page = doc.AddPage(PageSize.A4);
            var first = new PdfCanvas(page);
            call(first);
            first.Finish();
            Assert.Throws<ArgumentException>(() => Write(doc, "Save"));
            new PdfCanvas(page).Finish();
            Write(doc, "Save");
        }

        // Content set directly.
        using (var doc = NewDocument(Claim.PdfA2b))
        {
            var page = doc.AddPage(PageSize.A4);
            var canvas = new PdfCanvas(page);
            call(canvas);
            canvas.Finish();
            page.ContentBytes = "q Q"u8.ToArray();
            Write(doc, "Save");
        }

        // The claim cleared.
        using (var doc = NewDocument(Claim.PdfA2b))
        {
            var canvas = new PdfCanvas(doc.AddPage(PageSize.A4));
            call(canvas);
            canvas.Finish();
            Assert.Throws<ArgumentException>(() => Write(doc, "Save"));
            doc.Conformance = Claim.None;
            Write(doc, "Save");
        }
    }

    [Fact]
    public void ARefusedCallRecordsNothingForTheSave()
    {
        using var doc = NewDocument(Claim.PdfA2b);
        var canvas = new PdfCanvas(doc.AddPage(PageSize.A4));
        var longTag = new string('a', 128);
        var longText = new string('a', 32768);
        canvas.BeginMarkedContent("P");
        Assert.Throws<InvalidOperationException>(() => canvas.BeginMarkedContent(longTag, actualText: longText));
        canvas.MoveTo(0, 0);
        Assert.Throws<InvalidOperationException>(() => canvas.BeginSpanMarkedContent(actualText: longText));
        Assert.Throws<InvalidOperationException>(() => canvas.BeginArtifactMarkedContent(
            null, bbox: new PdfRectangle(0, 0, double.MaxValue, 1)));
        canvas.EndPath();
        Assert.Throws<ArgumentException>(() => canvas.BeginSpanMarkedContent("en_US", longText));
        canvas.EndMarkedContent();
        canvas.Finish();

        Write(doc, "Save");
    }

    // ── Reading back ────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Lilith")]
    [InlineData("(a)\\")]
    [InlineData("\u00E9\u65E5\U0001F600")]
    [InlineData("\r\n\t\u007F\u0D00\u0A00\u2829\u5C00")]
    [InlineData("\uFEFFa")]
    [InlineData("\0\uFFFE\uFFFF")]
    [InlineData("")]
    public void TheContentReadBackDecodesToTheSameText(string text)
    {
        using var doc = NewDocument(Claim.None);
        var canvas = new PdfCanvas(doc.AddPage(PageSize.A4));
        canvas.BeginMarkedContent("P", "en-GB", text);
        canvas.EndMarkedContent();
        canvas.BeginSpanMarkedContent("fr", text);
        canvas.EndMarkedContent();
        canvas.Finish();
        using var reader = PdfReader.Open(Write(doc, "Save"));
        var context = new PreflightContext(reader, PdfConformance.PdfUA1, []);

        var usage = ContentStreamUsage.Analyze(context, context.EnumeratePages().First());

        Assert.Collection(
            usage.MarkedContentSequences,
            first => Assert.Equal((0, "en-GB", text), (first.Mcid, first.Lang, first.ActualText)),
            second => Assert.Equal((null, "fr", text), (second.Mcid, second.Lang, second.ActualText)));
    }
}
