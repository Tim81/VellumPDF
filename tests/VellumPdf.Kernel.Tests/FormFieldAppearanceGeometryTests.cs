// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Document;
using VellumPdf.Forms;
using VellumPdf.TestSupport;
using VellumPdf.TestSupport.Matrix;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The appearance of a field whose rectangle names the other two corners (#780), and of a field
/// whose font size is written as zero or is negative (#781).
/// </summary>
public sealed class FormFieldAppearanceGeometryTests
{
    public enum Field
    {
        Text,
        Multiline,
        Combo,
        List,
        Push,
        Check,
        Radio,
    }

    public enum Swap
    {
        X,
        Y,
        Both,
    }

    private static PdfRectangle Rect(double width, double height) => new(72, 700, 72 + width, 700 + height);

    private static PdfRectangle Swapped(PdfRectangle r, Swap swap) => new(
        swap is Swap.X or Swap.Both ? r.UrX : r.LlX,
        swap is Swap.Y or Swap.Both ? r.UrY : r.LlY,
        swap is Swap.X or Swap.Both ? r.LlX : r.UrX,
        swap is Swap.Y or Swap.Both ? r.LlY : r.UrY);

    private static byte[] FileWith(
        Field kind,
        PdfRectangle rect,
        double size,
        string value = "WWWWWWWW",
        PdfConformance claim = PdfConformance.None) =>
        Save(DocumentWith(kind, rect, size, value, claim));

    private static PdfDocument DocumentWith(
        Field kind,
        PdfRectangle rect,
        double size,
        string value = "WWWWWWWW",
        PdfConformance claim = PdfConformance.None)
    {
        var doc = NewDocument(claim);
        var page = doc.AddPage();
        var options = new FormFieldOptions { FontSize = size, Multiline = kind == Field.Multiline };
        switch (kind)
        {
            case Field.Text or Field.Multiline:
                doc.AddTextField(page, "f", rect, value, options);
                break;
            case Field.Combo:
                doc.AddChoiceField(page, "f", rect, [value], value, true, options);
                break;
            case Field.List:
                doc.AddChoiceField(page, "f", rect, [value], value, false, options);
                break;
            case Field.Push:
                doc.AddPushButton(page, "f", rect, value, options);
                break;
            case Field.Check:
                doc.AddCheckBox(page, "f", rect, true, options);
                break;
            default:
                doc.AddRadioButtonGroup("f", [new RadioOption(page, rect, "A")], "A", options);
                break;
        }

        return doc;
    }

    /// <summary>Each normal appearance of the one widget: its state, its BBox and its content.</summary>
    private static List<(string State, double[] Box, string Content)> Appearances(Scan.Parsed p) =>
    [
        .. NormalAppearances(p, p.Widgets().Single().Dict!)
            .OrderBy(a => a.Key, StringComparer.Ordinal)
            .Select(a => (a.Key, p.Nums(a.Value.Dict!["BBox"]), Encoding.Latin1.GetString(StreamBytes(a.Value)))),
    ];

    /// <summary>The size of the one Tf of the drawn (not Off) appearance.</summary>
    private static double DrawnSize(Scan.Parsed p) =>
        NormalAppearances(p, p.Widgets().Single().Dict!)
            .Where(a => a.Key != "Off")
            .SelectMany(a => FontsSelected(a.Value))
            .Single()
            .Size;

    private static double DrawnSize(Field kind, PdfRectangle rect, double size, string value = "v") =>
        DrawnSize(Scan.Parse(FileWith(kind, rect, size, value)));

    // ── #780: ISO 32000-1, 7.9.5 allows any two opposite corners ────────────────────────────

    public static TheoryData<Field, Swap, double> SwapCells()
    {
        var data = new TheoryData<Field, Swap, double>();
        foreach (var kind in Enum.GetValues<Field>())
            foreach (var swap in Enum.GetValues<Swap>())
                foreach (var size in new[] { 12.0, 0.0 })
                    data.Add(kind, swap, size);
        return data;
    }

    [Theory]
    [MemberData(nameof(SwapCells))]
    public void SwappedCorners_drawTheAppearanceOfTheOrderedRectangle(Field kind, Swap swap, double size)
    {
        var ordered = Rect(200, 20);
        var swapped = Swapped(ordered, swap);
        var expected = Scan.Parse(FileWith(kind, ordered, size));
        var actual = Scan.Parse(FileWith(kind, swapped, size));

        // /Rect stays as the caller gave it.
        Assert.Equal(
            [swapped.LlX, swapped.LlY, swapped.UrX, swapped.UrY],
            actual.Nums(actual.Widgets().Single().Dict!["Rect"]));

        var appearances = Appearances(actual);
        Assert.All(appearances, a => Assert.Equal([0, 0, 200, 20], a.Box));
        Assert.Equal(
            Appearances(expected).Select(a => (a.State, a.Content)),
            appearances.Select(a => (a.State, a.Content)));
    }

    [Theory]
    [InlineData(Field.Text)]
    [InlineData(Field.Check)]
    [InlineData(Field.Radio)]
    [InlineData(Field.Combo)]
    [InlineData(Field.Push)]
    public void ANonFiniteCorner_isStillRefusedAtTheSave(Field kind)
    {
        (PdfRectangle Rect, double Size)[] cases =
        [
            (new(double.NaN, 700, 272, 720), 12),
            (new(double.PositiveInfinity, 700, 272, 720), 12),
            (new(72, 700, 272, double.NegativeInfinity), 0),
            (new(72, 700, 272, double.NaN), 0),
            // Finite corners whose width is not.
            (new(-1.7e308, 700, 1.7e308, 720), 12),
        ];
        foreach (var (rect, size) in cases)
        {
            // The call accepts the rectangle.
            using var doc = DocumentWith(kind, rect, size);

            Assert.Throws<ArgumentException>(() => Save(doc));
        }
    }

    // Eight W on the 54 pt field: the first option is drawn when none is selected.
    [Fact]
    public void AChoiceWithNoSelection_isSizedByTheOptionItDraws()
    {
        using var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        doc.AddChoiceField(
            page, "f", Rect(54, 20), ["WWWWWWWW"], null, true, new FormFieldOptions { FontSize = 0 });

        Assert.Equal(6.621, DrawnSize(Scan.Parse(Save(doc))));
    }

    // ── #781: a size written as zero is chosen from the rectangle ───────────────────────────

    // Helvetica: W is 944 and the space 278 units in 1000, so eight W measure 7.552 per point.
    [Theory]
    // The ceiling.
    [InlineData(Field.Text, 200, 20, "v", "12")]
    [InlineData(Field.Push, 200, 120, "v", "12")]
    // The height: 0.7 of 10.
    [InlineData(Field.Text, 200, 10, "v", "7")]
    [InlineData(Field.Combo, 200, 10, "v", "7")]
    [InlineData(Field.List, 200, 10, "v", "7")]
    [InlineData(Field.Multiline, 200, 10, "v", "7")]
    [InlineData(Field.Push, 200, 10, "v", "7")]
    // The width: 50 / 7.552 for a text field, 46 / 7.552 for a push button.
    [InlineData(Field.Text, 54, 20, "WWWWWWWW", "6.621")]
    [InlineData(Field.Combo, 54, 20, "WWWWWWWW", "6.621")]
    [InlineData(Field.List, 54, 20, "WWWWWWWW", "6.621")]
    [InlineData(Field.Multiline, 54, 20, "WWWWWWWW", "6.621")]
    [InlineData(Field.Push, 54, 20, "WWWWWWWW", "6.091")]
    // The floor, where the text is clipped.
    [InlineData(Field.Text, 30, 20, "WWWWWWWW", "4")]
    [InlineData(Field.Push, 30, 20, "WWWWWWWW", "4")]
    // A field lower than 4 / 0.7: the floor applies and the text is clipped.
    [InlineData(Field.Text, 200, 4, "v", "4")]
    // An empty value: the height alone.
    [InlineData(Field.Text, 1, 10, "", "7")]
    // A control character is drawn, and so measured, as a space: 50 / (7.552 + 0.278).
    [InlineData(Field.Text, 54, 20, "WWWW\tWWWW", "6.386")]
    [InlineData(Field.Text, 54, 20, "WWWW\u007FWWWW", "6.386")]
    [InlineData(Field.Text, 54, 20, "WWWW\u0085WWWW", "6.386")]
    // A check box and a radio button: 0.8 of the smaller side, with no floor or ceiling.
    [InlineData(Field.Check, 200, 20, "v", "16")]
    [InlineData(Field.Check, 30, 120, "v", "24")]
    [InlineData(Field.Check, 10, 4, "v", "3.2")]
    [InlineData(Field.Radio, 200, 20, "v", "16")]
    public void SizeZero_isChosenFromTheRectangle(Field kind, double width, double height, string value, string expected)
    {
        Assert.Equal(
            double.Parse(expected, CultureInfo.InvariantCulture),
            DrawnSize(kind, Rect(width, height), 0, value));
    }

    // The token written at three decimals decides, not the value.
    [Theory]
    [InlineData(0.0004, 12)]
    [InlineData(-0.0004, 12)]
    [InlineData(0.0005, 0.001)]
    [InlineData(-0.0005, 0.001)]
    [InlineData(-12, 12)]
    [InlineData(-3.5, 3.5)]
    public void ASize_isDrawnAtItsWrittenMagnitude_orChosenWhenThatIsZero(double size, double expected)
    {
        foreach (var kind in new[] { Field.Text, Field.Multiline, Field.Combo, Field.List, Field.Push })
            Assert.Equal(expected, DrawnSize(kind, Rect(200, 20), size));
    }

    [Theory]
    [InlineData(0.0004, 16)]
    [InlineData(-0.0004, 16)]
    [InlineData(0.0005, 0.001)]
    [InlineData(-12, 12)]
    public void ACheckBoxSize_followsTheSameRule(double size, double expected) =>
        Assert.Equal(expected, DrawnSize(Field.Check, Rect(200, 20), size));

    [Theory]
    [InlineData(0.0004, 16)]
    [InlineData(-12, 16)]
    [InlineData(0.0005, 0.001)]
    public void ARadioSize_atOrBelowZero_keepsTheChosenSize(double size, double expected) =>
        Assert.Equal(expected, DrawnSize(Field.Radio, Rect(200, 20), size));

    [Theory]
    [InlineData(0.0)]
    [InlineData(-12.0)]
    public void ARadioWithSwappedCorners_takesTheSizeOfTheAbsoluteRectangle(double size) =>
        Assert.Equal(16, DrawnSize(Field.Radio, Swapped(Rect(200, 20), Swap.X), size));

    [Theory]
    [InlineData(0.0, "0")]
    [InlineData(-12.0, "-12")]
    [InlineData(-0.0004, "-0")]
    public void TheDefaultAppearance_keepsTheSizeAsGiven(double size, string written)
    {
        foreach (var kind in new[] { Field.Text, Field.Multiline, Field.Combo, Field.List })
        {
            var p = Scan.Parse(FileWith(kind, Rect(200, 20), size));
            var da = Assert.IsType<Scan.PStr>(p.Widgets().Single().Dict!["DA"]);
            Assert.Equal($"/Helv {written} Tf 0 g", Encoding.Latin1.GetString(da.Bytes));
        }
    }

    [Theory]
    [InlineData(Field.Text)]
    [InlineData(Field.Push)]
    public void SizeZero_stillRefusesACharacterTheFontCannotDraw(Field kind)
    {
        var refused = Assert.Throws<ArgumentException>(() => FileWith(kind, Rect(200, 20), 0, "a\u4E00"));
        Assert.Contains("U+4E00", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Field.Text)]
    [InlineData(Field.Combo)]
    [InlineData(Field.Push)]
    [InlineData(Field.Check)]
    public void AFieldWithNoArea_keepsANegativeSizeAsGiven(Field kind)
    {
        Assert.Equal(-12, DrawnSize(kind, Rect(0, 20), -12));
        Assert.Equal(-12, DrawnSize(kind, Rect(200, 0), -12));
    }

    // ── The save calls ──────────────────────────────────────────────────────────────────────

    /// <summary>A field of each kind on a rectangle with both corner pairs swapped, at size 0.</summary>
    private static PdfDocument SwappedForm(PdfConformance claim)
    {
        var doc = new PdfDocument { Conformance = claim, Language = "en-US" };
        doc.Info.Title = "Forms";
        TestFormFont.WhenClaimed(doc);
        if (claim is PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a)
            doc.SetPdfAOutputIntent(IccProfiles.Srgb, 3, "sRGB");
        var page = doc.AddPage();
        var options = new FormFieldOptions { FontSize = 0 };
        PdfRectangle At(double y) => new(272, y + 20, 72, y);
        doc.AddTextField(page, "text", At(700), "v", options);
        doc.AddCheckBox(page, "check", At(660), true, options);
        doc.AddChoiceField(page, "choice", At(620), ["x"], "x", true, options);
        doc.AddPushButton(page, "push", At(580), "Go", options);
        doc.AddRadioButtonGroup("radio", [new RadioOption(page, At(540), "A")], "A", options);
        return FormTagging.ForUa1(doc, ("text", null), ("check", null), ("choice", null), ("push", null), ("radio", "A"));
    }

    // An encrypted cell is held to its outcome alone: the scanner reads no encrypted file.
    [Theory]
    [MemberData(nameof(SaveMatrix.KernelCells), MemberType = typeof(SaveMatrix))]
    public Task EverySaveCall_writesPositiveBoxesAndSizes_orIsRefused(
        PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunKernel(SwappedForm, claim, call, settings, outcome =>
        {
            Assert.Equal(SaveMatrix.ExpectedRefusal(claim, call, settings), outcome.Refusal?.GetType());
            var encrypted = (settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0;
            if (outcome.Refusal is not null || encrypted)
                return;

            var p = Scan.Parse(outcome.Bytes);
            var streams = new List<Scan.Obj>();
            var subdictionaries = 0;
            foreach (var w in p.Widgets().Where(w => w.Dict!.Has("AP")))
            {
                var states = NormalAppearances(p, w.Dict!);
                if (!states.ContainsKey(""))
                    subdictionaries++;

                // A check box and a radio button have an Off state beside the drawn one. A push
                // button has one stream, under PDF/A as the state Off.
                if (states.Count > 1)
                    states.Remove("Off");
                streams.AddRange(states.Values);
            }

            // The check box and the radio button, and under PDF/A the push button (#776).
            var pdfA = claim is PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a;
            Assert.Equal(pdfA ? 3 : 2, subdictionaries);

            Assert.Equal(5, streams.Count);
            Assert.All(streams, s => Assert.Equal([0, 0, 200, 20], p.Nums(s.Dict!["BBox"])));
            // Under a claim the two button marks are paths and select no font (#671).
            var withText = streams.Where(s => FontsSelected(s).Count > 0).ToList();
            Assert.Equal(claim == PdfConformance.None ? 5 : 3, withText.Count);
            Assert.All(withText, s => Assert.True(Assert.Single(FontsSelected(s)).Size > 0));
            Assert.All(streams.Except(withText), s => Assert.Contains("f", Operators(s)));
        });

    // ── What a renderer draws ───────────────────────────────────────────────────────────────

    public static TheoryData<Field> TextKinds() =>
        new(Field.Text, Field.Multiline, Field.Combo, Field.List, Field.Push);

    /// <summary>The dark pixels of the field at 72 dpi, inside an inset of 2 that leaves out the border.</summary>
    private static int DarkPixelsInside(byte[] pdf)
    {
        using var dir = new TempDir();
        var path = dir.Path("field.pdf");
        File.WriteAllBytes(path, pdf);
        ExternalTool.TryRun(
            "pdftoppm",
            ["-r", "72", "-gray", "-singlefile", path, dir.Path("page")],
            out var exit, out _, out var stderr, out var timedOut);
        Assert.False(timedOut);
        Assert.True(exit == 0, stderr);

        // A PGM: "P5", width, height and the maximum, then one byte per pixel.
        var image = File.ReadAllBytes(dir.Path("page.pgm"));
        var header = Encoding.ASCII.GetString(image, 0, 32).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("P5", header[0]);
        var width = int.Parse(header[1], CultureInfo.InvariantCulture);
        var height = int.Parse(header[2], CultureInfo.InvariantCulture);
        var first = image.Length - width * height;

        var dark = 0;
        for (var y = height - 720 + 2; y < height - 700 - 2; y++)
            for (var x = 72 + 2; x < 272 - 2; x++)
            {
                if (image[first + y * width + x] < 128)
                    dark++;
            }

        return dark;
    }

    // A check box and a radio button are not here: without a claim they draw ZapfDingbats, which is
    // not embedded, so what a renderer shows depends on the fonts of the machine. FormMarkPathTests
    // has the marks under a claim.
    [Theory]
    [MemberData(nameof(TextKinds))]
    public void SwappedCornersAndSizesAtOrBelowZero_showTheValue(Field kind)
    {
        var rect = Rect(200, 20);
        var reference = DarkPixelsInside(FileWith(kind, rect, 12));
        Assert.True(reference > 100, $"the reference shows only {reference} dark pixels");

        foreach (var swap in Enum.GetValues<Swap>())
            Assert.Equal(reference, DarkPixelsInside(FileWith(kind, Swapped(rect, swap), 12)));

        foreach (var size in new[] { 0.0, -12.0, 0.0004 })
            Assert.Equal(reference, DarkPixelsInside(FileWith(kind, rect, size)));
    }

    // A viewer draws the state that /AS selects, so the subdictionary of #776 shows the same button.
    // Both files have the form font, so only the claim differs.
    [Theory]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2a)]
    public void UnderPdfA_ThePushButtonDrawsTheSamePixels(PdfConformance claim)
    {
        static byte[] Button(PdfConformance declared)
        {
            var doc = DocumentWith(Field.Push, Rect(200, 20), 12, claim: declared);
            doc.SetFormFont(TestFormFont.Bytes);
            return Save(doc);
        }

        var unclaimed = DarkPixelsInside(Button(PdfConformance.None));
        Assert.True(unclaimed > 100, $"the unclaimed button shows only {unclaimed} dark pixels");

        Assert.Equal(unclaimed, DarkPixelsInside(Button(claim)));
    }
}
