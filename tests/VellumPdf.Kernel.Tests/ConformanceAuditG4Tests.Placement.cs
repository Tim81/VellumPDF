// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.TestSupport;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG2Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG4Support;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Kernel.Tests;

// FitToPage (#683, #471) against ISO 32000-1 8.3.4 and 8.9.4, and the word spacing of a justified
// line (#674, #665) against 9.3.3.
public sealed partial class ConformanceAuditG4Tests
{
    // ── FitToPage: the cm matrix against the page box ────────────────────────────────────────────

    public sealed record Page(string Name, double Width, double Height, double Margin, int ImageWidth, int ImageHeight,
        HorizontalAlignment Alignment, bool Bands, bool ExceedsWithoutFit)
    {
        public override string ToString() => Name;
    }

    private static readonly Page[] Pages =
    [
        new("a4-portrait-square", 595.28, 841.89, 72, 100, 100, HorizontalAlignment.Left, false, false),
        new("a4-landscape-square", 841.89, 595.28, 72, 100, 100, HorizontalAlignment.Left, false, true),
        new("letter-wide-image", 612, 792, 36, 200, 100, HorizontalAlignment.Left, false, false),
        new("small-landscape-square", 300, 200, 20, 100, 100, HorizontalAlignment.Center, false, true),
        new("tall-narrow-tall-image", 200, 1000, 10, 100, 1000, HorizontalAlignment.Right, false, true),
        new("square-page-no-margin", 400, 400, 0, 50, 300, HorizontalAlignment.Center, false, true),
        new("short-page-with-bands", 500, 160, 10, 100, 100, HorizontalAlignment.Left, true, true),
    ];

    public static TheoryData<string> PageNames()
    {
        var data = new TheoryData<string>();
        foreach (var p in Pages)
            data.Add(p.Name);
        return data;
    }

    private static (LayoutDocument Doc, double ContentTop, double ContentBottom) FitDocument(Page page, bool fit)
    {
        var doc = NewDocument(PdfConformance.None, new PdfRectangle(0, 0, page.Width, page.Height),
            new EdgeInsets(page.Margin));
        var top = page.Height - page.Margin;
        var bottom = page.Margin;
        if (page.Bands)
        {
            var style = Style(doc, DejaVu, 9);
            var header = new RunningBand("Header", style);
            var footer = new RunningBand("Footer {page}", style);
            doc.Header = header;
            doc.Footer = footer;
            top -= header.EffectiveHeight;
            bottom += footer.EffectiveHeight;
        }

        var png = Png(page.ImageWidth, page.ImageHeight, 8, 0, new byte[page.ImageWidth * page.ImageHeight],
            page.ImageWidth);
        doc.Add(new LayoutImage(LayoutImage.FromBytes(png).Image)
        {
            FitToPage = fit,
            Alignment = page.Alignment,
        });
        return (doc, top, bottom);
    }

    [Theory]
    [MemberData(nameof(PageNames))]
    public void Iso32000_1_8_9_4_AFittedImageIsAUnitSquareScaledInsideTheContentBoxWithItsProportions(string name)
    {
        var page = Pages.Single(p => p.Name == name);
        var (doc, top, bottom) = FitDocument(page, fit: true);
        var file = Save(doc);
        using var pdf = new Pdf(file);

        // 19005-2 6.1.13: every number of the content is a plain decimal with no exponent, within the real limits.
        Assert.All(Operators(pdf.Page(0)).SelectMany(o => o.Operands).Where(o => o.Length > 0 && (char.IsDigit(o[0]) || o[0] == '-')),
            o => Assert.Matches(@"^-?\d+(\.\d{1,5})?$", o));

        // The construct: q, cm, Do, Q, one image on one page.
        Assert.Equal(1, pdf.Reader.PageCount);
        var content = pdf.Page(0);
        var ops = Operators(content);
        var doAt = ops.FindIndex(o => o.Name == "Do");
        Assert.Equal(["q", "cm", "Do", "Q"], ops.Skip(doAt - 2).Take(4).Select(o => o.Name).ToArray());
        var (matrix, _) = Assert.Single(PlacedImages(content));
        Assert.Equal(6, matrix.Length);

        // 8.3.4 and 8.9.4: [w 0 0 h x y] maps the unit square to the rectangle of the image with no rotation or
        // skew, with positive extents, so the matrix is invertible and the image is not mirrored.
        var (w, h, x, y) = (matrix[0], matrix[3], matrix[4], matrix[5]);
        Assert.Equal([0, 0], [matrix[1], matrix[2]]);
        Assert.True(w > 0 && h > 0);

        // The proportions of the source are kept (to the five decimals the writer prints).
        Assert.Equal((double)page.ImageWidth / page.ImageHeight, w / h, 3);

        // The rectangle lies inside the content box, which lies inside the MediaBox.
        var mediaBox = pdf.Array(pdf.Reader.GetPage(0).Dictionary.Get(N("MediaBox"))).Items().Select(Num).ToArray();
        Assert.Equal([0, 0, page.Width, page.Height], mediaBox);
        const double eps = 1e-3;
        Assert.InRange(x, page.Margin - eps, page.Width - page.Margin + eps);
        Assert.InRange(x + w, page.Margin - eps, page.Width - page.Margin + eps);
        Assert.InRange(y, bottom - eps, top + eps);
        Assert.InRange(y + h, bottom - eps, top + eps);

        // Alignment moves it inside its row: left at the left margin, centred, or against the right margin.
        var inner = page.Width - (2 * page.Margin);
        Assert.Equal(page.Alignment switch
        {
            HorizontalAlignment.Center => page.Margin + ((inner - w) / 2),
            HorizontalAlignment.Right => page.Margin + inner - w,
            _ => page.Margin,
        }, x, 3);

        // An image taller than the content box is scaled to exactly its height; one that fits is not enlarged.
        var contentHeight = top - bottom;
        if (page.ExceedsWithoutFit)
            Assert.Equal(contentHeight, h, 3);
        else
            Assert.True(h <= contentHeight + eps);
    }

    [Theory]
    [MemberData(nameof(PageNames))]
    public void Iso32000_1_8_9_4_WithoutFitToPageAnImageTallerThanTheContentBoxIsRefusedAndOneThatFitsIsUnchanged(
        string name)
    {
        var page = Pages.Single(p => p.Name == name);
        if (page.ExceedsWithoutFit)
        {
            var (doc, _, _) = FitDocument(page, fit: false);
            var e = Assert.Throws<InvalidOperationException>(() => Save(doc));
            Assert.Contains("FitToPage", e.Message);
            return;
        }

        // The image that fits has the same matrix with and without the member.
        var plain = FitDocument(page, fit: false).Doc;
        var fitted = FitDocument(page, fit: true).Doc;
        using var a = new Pdf(Save(plain));
        using var b = new Pdf(Save(fitted));
        Assert.Equal(Assert.Single(PlacedImages(a.Page(0))).Matrix, Assert.Single(PlacedImages(b.Page(0))).Matrix);
    }

    [Fact]
    public void Iso32000_1_8_3_4_AFitThatWouldWriteAnExtentAsZeroIsRefusedAndNeverMakesTheMatrixSingular()
    {
        // An explicit height of 1e9 pt fitted to a 700 pt box is a factor of 7e-7, and a width of 1e-5 pt becomes
        // 7e-12 pt, which the five-decimal writer would print as 0 and so make the matrix non-invertible (8.3.4).
        var doc = NewDocument(PdfConformance.None);
        doc.Add(new LayoutImage(Load(KindTable["png-grey8"])) { Width = 1e-5, Height = 1e9, FitToPage = true });
        var e = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("width of 0", e.Message);
    }

    [Fact]
    public void Iso32000_1_8_4_2_AFittedImageIsDrawnInsideItsOwnGraphicsStateSoNothingAfterItIsScaled()
    {
        var page = Pages[1];
        var doc = FitDocument(page, fit: true).Doc;
        doc.Add(new Paragraph("After the image.", Style(doc, DejaVu)));
        using var pdf = new Pdf(Save(doc));

        // The construct: the fitted image fills the page, so the paragraph is on the next page, drawn after a scaled
        // matrix was set on the first.
        Assert.Equal(2, pdf.Reader.PageCount);
        Assert.Equal(["q", "cm", "Do", "Q"], OperatorNames(pdf.Page(0)).ToArray());
        var names = OperatorNames(pdf.Page(1));
        Assert.True(names.Contains("Tj") || names.Contains("TJ"));

        // q and Q balance on each page and the nesting never exceeds 28 (19005-2 6.1.13), so the scaled matrix
        // is undone by the Q that follows the Do.
        var max = 0;
        foreach (var index in new[] { 0, 1 })
        {
            var depth = 0;
            foreach (var n in OperatorNames(pdf.Page(index)))
            {
                if (n == "q")
                    max = Math.Max(max, ++depth);
                else if (n == "Q")
                    depth--;
                Assert.True(depth >= 0);
            }

            Assert.Equal(0, depth);
        }

        Assert.InRange(max, 1, 28);
    }

    // ── ISO 32000-1 9.3.3: word spacing ───────────────────────────────────────────────────────────

    private const string Words = "aa bb cc dd ee ff gg hh ii jj kk ll mm nn oo pp qq rr ss tt uu vv ww xx yy zz";

    private static LayoutDocument JustifiedDocument(Func<LayoutDocument, TextStyle> style)
    {
        var doc = NewDocument(PdfConformance.None, new PdfRectangle(0, 0, 300, 400), new EdgeInsets(50));
        doc.Add(new Paragraph(Words, style(doc)) { Alignment = HorizontalAlignment.Justify });
        return doc;
    }

    /// <summary>The state in force at each shown string: the font's subtype, the Tw, the bytes shown.</summary>
    private static List<(string Subtype, double WordSpacing, byte[] Bytes)> ShownWithSpacing(Pdf pdf)
    {
        var fonts = new Dictionary<string, string>();
        var resources = pdf.Dict(pdf.Reader.GetPage(0).Dictionary.Get(N("Resources")));
        foreach (var (key, value) in pdf.Dict(resources.Get(N("Font"))).Entries)
            fonts[key.Value] = Assert.IsType<PdfName>(pdf.Dict(value).Get(PdfName.Subtype)).Value;

        var result = new List<(string, double, byte[])>();
        var font = "";
        var tw = 0.0;
        foreach (var op in Operators(pdf.Page(0)))
        {
            switch (op.Name)
            {
                case "Tf":
                    font = op.Operands[0][1..];
                    break;
                case "Tw":
                    tw = D(op.Operands[0]);
                    break;
                case "Tj":
                    result.Add((fonts[font], tw, StringBytes(op.Operands[0])));
                    break;
                case "TJ":
                    foreach (var piece in op.Operands.Where(o => o.StartsWith('(') || o.StartsWith('<')))
                        result.Add((fonts[font], tw, StringBytes(piece)));
                    break;
            }
        }

        return result;
    }

    [Fact]
    public void Iso32000_1_9_3_3_AJustifiedStandard14LineSpreadsItsSlackOverTheSingleByteSpacesWithTw()
    {
        var helvetica = new TextStyle { FontRef = new FontReference(Standard14.Helvetica), FontSize = 12 };
        using var pdf = new Pdf(Save(JustifiedDocument(_ => helvetica)));
        var shown = ShownWithSpacing(pdf);

        // The construct: a simple (Type1) font shown with a positive Tw on the justified lines.
        var spaced = shown.Where(s => s.WordSpacing != 0).ToList();
        Assert.NotEmpty(spaced);
        Assert.All(spaced, s => Assert.Equal("Type1", s.Subtype));

        // 9.3.3: Tw acts on the single-byte code 32 of a simple font, so a justified string has some, and the
        // width of the string plus Tw for each of them is the width of the content box (200 pt).
        foreach (var (_, tw, bytes) in spaced)
        {
            var spaces = bytes.Count(b => b == 32);
            Assert.True(spaces > 0);
            var text = System.Text.Encoding.Latin1.GetString(bytes);
            Assert.Equal(200.0, helvetica.MeasureString(text) + (spaces * tw), 3);
        }

        // Tw is a state parameter, so it is put back to 0 and the last line, which is not justified, has none.
        var ops = OperatorNames(pdf.Page(0));
        Assert.Equal(ops.Count(n => n == "Tw") / 2, spaced.Count);
        Assert.Equal(0.0, shown[^1].WordSpacing);
        Assert.All(Regex.Matches(pdf.Page(0), @"(\S+) Tw").Select(m => m.Groups[1].Value),
            v => Assert.Matches(@"^-?\d+(\.\d{1,5})?$", v));
    }

    [Fact]
    public void Iso32000_1_9_3_3_ANoBreakSpaceIsNotCode32SoTwDoesNotSpreadTheSlackOverIt()
    {
        var helvetica = new TextStyle { FontRef = new FontReference(Standard14.Helvetica), FontSize = 12 };
        var doc = NewDocument(PdfConformance.None, new PdfRectangle(0, 0, 300, 400), new EdgeInsets(50));
        doc.Add(new Paragraph("aa\u00A0bb cc dd\u00A0ee ff gg hh ii jj kk ll mm nn oo pp qq rr ss tt uu vv", helvetica)
        {
            Alignment = HorizontalAlignment.Justify,
        });
        using var pdf = new Pdf(Save(doc));
        var spaced = ShownWithSpacing(pdf).Where(s => s.WordSpacing != 0).ToList();

        // The construct: a justified string shows byte A0 (WinAnsi no-break space) as well as byte 32.
        Assert.Contains(spaced, s => s.Bytes.Contains((byte)0xA0));

        // Tw acts on code 32 alone, so the line is as wide as the box when the slack is shared by those spaces only.
        foreach (var (_, tw, bytes) in spaced)
        {
            var text = System.Text.Encoding.Latin1.GetString(bytes);
            Assert.Equal(200.0, helvetica.MeasureString(text) + (bytes.Count(b => b == 32) * tw), 3);
        }
    }

    [Fact]
    public void Iso32000_1_9_3_3_AJustifiedEmbeddedFontLineSetsNoWordSpacingBecauseItsCodesAreTwoBytes()
    {
        using var pdf = new Pdf(Save(JustifiedDocument(doc => Style(doc, DejaVu, 12))));
        var shown = ShownWithSpacing(pdf);

        // The construct: strings are shown through a Type 0 font, and there are enough of them to justify.
        Assert.True(shown.Count > 10);
        Assert.All(shown, s => Assert.Equal("Type0", s.Subtype));

        // 9.3.3 applies Tw to a single-byte code 32 only, so a Type 0 font with Identity-H codes is never
        // spaced with it: Tw is never set, and the gaps are made by positioning the words.
        Assert.All(shown, s => Assert.Equal(0.0, s.WordSpacing));
        Assert.DoesNotMatch(@"[1-9\-.]\S* Tw", pdf.Page(0));
        Assert.True(Operators(pdf.Page(0)).Count(o => o.Name == "Tm") >= shown.Count);
    }

    [Fact]
    public void Iso32000_1_9_3_3_AJustifiedLineThatMixesAStandard14AndAnEmbeddedFragmentSetsNoWordSpacing()
    {
        var doc = NewDocument(PdfConformance.None, new PdfRectangle(0, 0, 300, 400), new EdgeInsets(50));
        var helvetica = new TextStyle { FontRef = new FontReference(Standard14.Helvetica), FontSize = 12 };
        var paragraph = new Paragraph([new TextRun(Words[..30] + " ", helvetica), new TextRun(Words[30..], Style(doc, DejaVu, 12))])
        {
            Alignment = HorizontalAlignment.Justify,
        };
        doc.Add(paragraph);
        using var pdf = new Pdf(Save(doc));
        var shown = ShownWithSpacing(pdf);

        // The construct: both a Type1 and a Type0 string are shown.
        Assert.Contains(shown, s => s.Subtype == "Type1");
        Assert.Contains(shown, s => s.Subtype == "Type0");

        // A line that holds an embedded fragment is positioned as a whole, so Tw never applies to the codes of
        // the Type 0 string and the standard-14 fragment is spaced by position as well.
        Assert.All(shown, s => Assert.Equal(0.0, s.WordSpacing));
    }

    [Fact]
    public void Iso32000_1_9_3_3_PopplerReadsTheWordsOfAJustifiedLineSeparatedByOneSpaceInRawOrder()
    {
        foreach (var embedded in new[] { false, true })
        {
            var helvetica = new TextStyle { FontRef = new FontReference(Standard14.Helvetica), FontSize = 12 };
            var file = Save(JustifiedDocument(doc => embedded ? Style(doc, DejaVu, 12) : helvetica));

            // The same words come out whether the gap is made by Tw or by position.
            Assert.Equal(Words, RawText(file));
        }
    }

    /// <summary>The text in content order (<c>pdftotext -raw</c>), with white space inside a line kept as it is.</summary>
    private static string RawText(byte[] pdf)
    {
        using var dir = new TempDir();
        var path = dir.Path("subject.pdf");
        File.WriteAllBytes(path, pdf);
        if (!ExternalTool.TryRun("pdftotext", ["-raw", path, "-"], out var exit, out var text, out var stderr, out var timedOut))
            OracleGate.Unavailable("pdftotext");
        Assert.True(exit == 0 && !timedOut, $"pdftotext -raw exit {exit}, stderr: {stderr}");
        // A line end between two words is the space between them; every other space is kept as poppler gives it.
        return Regex.Replace(text.Trim(), "[\r\n]+", " ");
    }
}
