// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG2Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG4Support;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Kernel.Tests;

// Colour spaces and what a PDF/A claim makes of them (ISO 32000-1 8.6.4, 19005-2 6.2.4 and 6.2.10),
// the colours of a note block and of a band rule (#721, #735), and the tagging of what is painted
// (ISO 14289-1 7.1 and 7.3).
public sealed partial class ConformanceAuditG4Tests
{
    private static readonly ColorRgb Pale = new(0.9, 0.95, 1.0);

    private static readonly ColorRgb Ink = new(0.2, 0.4, 0.6);

    // ── Reading what was painted ─────────────────────────────────────────────────────────────────

    /// <summary>The operators of the first q...Q that holds <paramref name="paint"/>, with the one before and after it.</summary>
    private static (List<Op> Region, Op? Before, Op? After) Region(string content, string paint)
    {
        var ops = Operators(content);
        var at = ops.FindIndex(o => o.Name == paint);
        Assert.True(at >= 0, $"the page paints no {paint}");
        var start = ops.FindLastIndex(at, o => o.Name == "q");
        var depth = 0;
        var end = start;
        for (; end < ops.Count; end++)
        {
            if (ops[end].Name == "q")
                depth++;
            else if (ops[end].Name == "Q" && --depth == 0)
                break;
        }

        return (ops[start..(end + 1)], start > 0 ? ops[start - 1] : null,
            end + 1 < ops.Count ? ops[end + 1] : null);
    }

    private static double[] Numbers(Op op) => [.. op.Operands.Select(D)];

    private static void AssertFiveDecimalsAtMost(Op op)
    {
        foreach (var operand in op.Operands)
            Assert.Matches(@"^-?\d+(\.\d{1,5})?$", operand);
    }

    private static byte[] NoteFile(PdfConformance claim, Action<NoteBlock>? configure = null,
        LayoutDocument? into = null)
    {
        var doc = into ?? NewDocument(claim);
        var style = Style(doc, DejaVu);
        var note = new NoteBlock { Background = Pale, BorderColor = Ink, BorderWidth = 2, Padding = new EdgeInsets(6) };
        note.Add("A note that is set apart from the text.", style);
        configure?.Invoke(note);
        doc.Add(note);
        return Save(doc);
    }

    private static byte[] BandFile(PdfConformance claim, BandRule rule, bool header = false)
    {
        var doc = NewDocument(claim);
        var style = Style(doc, DejaVu, 9);
        var band = new RunningBand("Page {page} of {pages}", style) { Rule = rule };
        if (header)
            doc.Header = band;
        else
            doc.Footer = band;
        doc.Add(new Paragraph("Body text.", Style(doc, DejaVu)));
        return Save(doc);
    }

    // ── ISO 32000-1 8.6.4.3, 8.4.4 and 8.5.3.3: a note block's background and border ──────────────

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_8_6_4_3_ANoteBlockPaintsItsBackgroundAndBorderWithDeviceRgbOperands(PdfConformance claim)
    {
        var file = NoteFile(claim);
        using var pdf = new Pdf(file);
        var (region, before, after) = Region(pdf.Page(0), "rg");

        // The construct: q, background (rg, re, f), border (rg, four re, f), Q.
        Assert.Equal(["q", "rg", "re", "f", "rg", "re", "re", "re", "re", "f", "Q"], region.Select(o => o.Name).ToArray());

        // 8.6.4.3: each component is a number from 0 to 1, written as the operands of rg. The writer formats to
        // five decimals, so the colours below are exact.
        Assert.Equal([0.9, 0.95, 1.0], Numbers(region[1]));
        Assert.Equal([0.2, 0.4, 0.6], Numbers(region[4]));
        AssertFiveDecimalsAtMost(region[1]);
        AssertFiveDecimalsAtMost(region[4]);

        // The background fills the content box's width and ends at the top margin; the border is four bars of
        // BorderWidth inside the box, filled in one path (8.5.3.3, nonzero winding, so the bars need no join).
        var page = new LayoutDocument().PageSize;
        var left = new LayoutDocument().Margins.Left;
        var width = page.Width - left - new LayoutDocument().Margins.Right;
        var box = Numbers(region[2]);
        Assert.Equal(left, box[0], 3);
        Assert.Equal(width, box[2], 3);
        Assert.Equal(page.Height - new LayoutDocument().Margins.Top, box[1] + box[3], 3);
        var bars = region.Where(o => o.Name == "re").Skip(1).Select(Numbers).ToArray();
        Assert.Contains(bars, b => Close(b, [box[0], box[1], 2, box[3]]));
        Assert.Contains(bars, b => Close(b, [box[0] + box[2] - 2, box[1], 2, box[3]]));
        Assert.Contains(bars, b => Close(b, [box[0] + 2, box[1], box[2] - 4, 2]));
        Assert.Contains(bars, b => Close(b, [box[0] + 2, box[1] + box[3] - 2, box[2] - 4, 2]));

        // Only DeviceRGB operators colour the box: no cs, sc, g, k or their stroking forms, and the colour is
        // set inside q and Q so it does not leak into the text that follows.
        Assert.DoesNotContain(region, o => o.Name is "cs" or "CS" or "sc" or "SC" or "scn" or "SCN" or "g" or "G"
            or "k" or "K" or "RG" or "B" or "b" or "f*");

        // 19005-2 6.2.5 and 6.2.10-1: no graphics state dictionary is written, so no TR, HTP, blend mode or
        // overprint setting can be in it, and no group is written either.
        var resources = pdf.Dict(pdf.Reader.GetPage(0).Dictionary.Get(N("Resources")));
        Assert.Null(resources.Get(N("ExtGState")));
        Assert.Null(pdf.Reader.GetPage(0).Dictionary.Get(N("Group")));
        Assert.DoesNotContain(Operators(pdf.Page(0)), o => o.Name is "gs" or "ri" or "i" or "sh" or "BI");

        // 14289-1 7.1 and 19005-2 6.7.3.1: in a tagged document neither is content, so both are one artifact;
        // otherwise no marked-content operator is written around them.
        if (Tagged(claim))
        {
            Assert.Equal(("BMC", "/Artifact"), (before!.Name, before.Operands[0]));
            Assert.Equal("EMC", after!.Name);
        }
        else
        {
            Assert.NotEqual("BMC", before?.Name);
        }
    }

    private static bool Close(double[] a, double[] b) =>
        a.Length == b.Length && a.Zip(b).All(p => Math.Abs(p.First - p.Second) < 1e-3);

    [Theory]
    [MemberData(nameof(OracleClaimData))]
    public void Iso19005_2_6_2_4_3_ANoteBlockInAFileWithAnSrgbOutputIntentPassesVeraPdfAndQpdf(PdfConformance claim)
    {
        var file = NoteFile(claim);

        // The construct: rg is in the file and the output intent is RGB.
        using var pdf = new Pdf(file);
        Assert.Contains(" rg", pdf.Page(0));
        Assert.Equal(3, OutputIntentComponents(pdf));

        Assert.Empty(VeraFailures(ConformanceAuditG2Support.Flavour(claim), file));
        QpdfChecks(file);
    }

    [Fact]
    public void Iso32000_1_8_6_4_3_AChannelIsWrittenAsItsFiveDecimalFormAndATinyOneAsZero()
    {
        foreach (var (given, written) in new[] { (0.0, "0"), (1.0, "1"), (1e-9, "0"), (0.123456789, "0.12346"), (0.999999, "1") })
        {
            using var pdf = new Pdf(NoteWith(new ColorRgb(given, given, given), new ColorRgb(0, 0, 0)));
            var operands = Region(pdf.Page(0), "rg").Region[1].Operands;
            Assert.All(operands, o => Assert.Equal(written, o));
        }
    }

    private static byte[] NoteWith(ColorRgb background, ColorRgb border)
    {
        var doc = NewDocument(PdfConformance.None);
        var note = new NoteBlock { Background = background, BorderColor = border, BorderWidth = 1 };
        note.Add("Text", Style(doc, DejaVu));
        doc.Add(note);
        return Save(doc);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.0000001)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Iso32000_1_8_6_4_3_AChannelOutsideZeroToOneIsRefusedWhenTheColourIsBuilt(double channel)
    {
        var bad = new ColorRgb(0.5, channel, 0.5);

        // Each of the three colours of a note block and a band rule is checked where it is set, and the message
        // cites 8.6.4.3, which says a DeviceRGB component is a number from 0.0 to 1.0.
        Assert.Contains("8.6.4.3", Assert.Throws<ArgumentOutOfRangeException>(() => new NoteBlock { Background = bad }).Message);
        Assert.Throws<ArgumentOutOfRangeException>(() => new NoteBlock { BorderColor = bad });
        Assert.Throws<ArgumentOutOfRangeException>(() => new BandRule(BandRulePosition.Above, 0.5, bad));
    }

    // ── ISO 32000-1 8.4.3.2 and 8.6.4.3: a band rule ──────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_8_4_3_2_ABandRuleIsOneStrokedLineOfItsWidthInItsColour(PdfConformance claim)
    {
        var rule = new BandRule(BandRulePosition.Above, 1.5, new ColorRgb(0.1, 0.2, 0.3));
        var file = BandFile(claim, rule);
        using var pdf = new Pdf(file);
        var (region, before, after) = Region(pdf.Page(0), "RG");

        // The construct: q, RG, w, m, l, S, Q.
        Assert.Equal(["q", "RG", "w", "m", "l", "S", "Q"], region.Select(o => o.Name).ToArray());

        // 19005-2 6.2.5: no graphics state dictionary is written for a rule.
        Assert.Null(pdf.Dict(pdf.Reader.GetPage(0).Dictionary.Get(N("Resources"))).Get(N("ExtGState")));

        // 8.4.3.2: the width is a non-negative number; 8.6.4.3: the stroking colour is three numbers from 0 to 1.
        Assert.Equal([0.1, 0.2, 0.3], Numbers(region[1]));
        Assert.Equal(1.5, Numbers(region[2])[0]);

        // The line is horizontal, runs from the left margin to the right margin of the page, and lies inside the
        // page, 0.75 pt (half the width) inside the band's top edge.
        var margins = new LayoutDocument().Margins;
        var page = new LayoutDocument().PageSize;
        var from = Numbers(region[3]);
        var to = Numbers(region[4]);
        Assert.Equal(from[1], to[1]);
        Assert.Equal(margins.Left, from[0], 3);
        Assert.Equal(page.Width - margins.Right, to[0], 3);
        Assert.InRange(from[1], 0, page.Height);

        // 14289-1 7.1: a rule is decoration, so it is an artifact in a tagged file, and no operator but RG sets
        // the colour.
        Assert.DoesNotContain(region, o => o.Name is "rg" or "cs" or "CS" or "SC" or "SCN" or "G" or "K");
        if (Tagged(claim))
        {
            // The sequence that opens this rule's own q...Q is the artifact, and the one after it closes. In a
            // UA-1 file it has a property list (14289-1 7.8).
            var open = claim == PdfConformance.PdfUA1 ? "BDC" : "BMC";
            Assert.Equal((open, "/Artifact"), (before!.Name, before.Operands[0]));
            Assert.Equal("EMC", after!.Name);
        }
        else
        {
            Assert.NotEqual("BMC", before?.Name);
        }
    }

    [Fact]
    public void Iso32000_1_8_4_3_2_AZeroWidthRuleIsWrittenAsAZeroLineWidthWhichTheClauseAllows()
    {
        var file = BandFile(PdfConformance.None, new BandRule(BandRulePosition.Below, 0, Ink), header: true);
        using var pdf = new Pdf(file);
        var (region, _, _) = Region(pdf.Page(0), "RG");

        // 8.4.3.2: "shall be non-negative" admits 0, the thinnest line the device renders. The clause advises
        // against it because the result depends on the device; BandRule documents that.
        Assert.Equal("0", region.Single(o => o.Name == "w").Operands[0]);
        Assert.Equal(["q", "RG", "w", "m", "l", "S", "Q"], region.Select(o => o.Name).ToArray());
    }

    [Theory]
    [InlineData(-0.5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Iso32000_1_8_4_3_2_ANegativeOrNonFiniteRuleWidthIsRefusedWhenTheRuleIsBuilt(double width)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BandRule(BandRulePosition.Above, width));
    }

    [Theory]
    [MemberData(nameof(OracleClaimData))]
    public void Iso19005_2_6_2_4_3_ABandRuleInAFileWithAnSrgbOutputIntentPassesVeraPdfAndQpdf(PdfConformance claim)
    {
        var file = BandFile(claim, new BandRule(BandRulePosition.Above, 1, Ink));
        using var pdf = new Pdf(file);
        Assert.Contains(" RG", pdf.Page(0));
        Assert.Equal(3, OutputIntentComponents(pdf));
        Assert.Empty(VeraFailures(ConformanceAuditG2Support.Flavour(claim), file));
        QpdfChecks(file);
    }

    // ── ISO 19005-2 6.2.4.3: device colour needs an output intent of the same family ─────────────

    /// <summary>The component count of the first output intent's profile, or null when the file has none.</summary>
    private static int? OutputIntentComponents(Pdf pdf)
    {
        if (pdf.Catalog.Get(N("OutputIntents")) is not { } intents)
            return null;
        var intent = pdf.Dict(Assert.Single(pdf.Array(intents).Items()));
        Assert.Equal("GTS_PDFA1", Assert.IsType<PdfName>(intent.Get(N("S"))).Value);
        var profile = pdf.Reader.ResolveStream(Assert.IsType<PdfIndirectReference>(intent.Get(N("DestOutputProfile"))))!;
        return (int)Num(profile.Dictionary.Get(N("N")));
    }

    public enum Paint
    {
        RgbImage,
        GreyImage,
        CmykImage,
        NoteBlock,
        BandRule,
    }

    private static byte[] PaintFile(Paint paint, PdfConformance claim, bool cmykIntent)
    {
        var doc = NewDocument(claim);
        if (cmykIntent)
            doc.UseCmykOutputIntent();
        switch (paint)
        {
            case Paint.RgbImage:
                doc.Add(new LayoutImage(Load(KindTable["png-rgb8"])) { Width = 40, Height = 20 });
                break;
            case Paint.GreyImage:
                doc.Add(new LayoutImage(Load(KindTable["png-grey8"])) { Width = 40, Height = 20 });
                break;
            case Paint.CmykImage:
                doc.Add(new LayoutImage(Load(KindTable["jpeg-cmyk"])) { Width = 40, Height = 20 });
                break;
            case Paint.NoteBlock:
                return NoteFile(claim, null, doc);
            default:
                doc.Footer = new RunningBand("Page {page}", Style(doc, DejaVu, 9)) { Rule = new BandRule(BandRulePosition.Above, 1, Ink) };
                doc.Add(new Paragraph("Body", Style(doc, DejaVu)));
                break;
        }

        return Save(doc);
    }

    public static TheoryData<Paint, bool, PdfConformance> PaintCases()
    {
        var data = new TheoryData<Paint, bool, PdfConformance>();
        foreach (var paint in Enum.GetValues<Paint>())
            foreach (var cmyk in new[] { false, true })
                foreach (var claim in new[] { PdfConformance.PdfA2b, PdfConformance.PdfA2u, PdfConformance.PdfA2a })
                    data.Add(paint, cmyk, claim);
        return data;
    }

    private static string? ExpectedColourRule(Paint paint, bool cmykIntent) => (paint, cmykIntent) switch
    {
        (Paint.CmykImage, false) => "6.2.4.3-3",
        (Paint.RgbImage or Paint.NoteBlock or Paint.BandRule, true) => "6.2.4.3-2",
        _ => null,
    };

    [Theory]
    [MemberData(nameof(PaintCases))]
    public void Iso19005_2_6_2_4_3_TheFileHoldsTheColourSpaceItPaintsAndVeraPdfFailsOnlyWhereTheIntentIsOfAnotherFamily(
        Paint paint, bool cmykIntent, PdfConformance claim)
    {
        var file = PaintFile(paint, claim, cmykIntent);
        using var pdf = new Pdf(file);

        // The construct: the colour space of the paint, and the family of the output intent's profile.
        var content = pdf.Page(0);
        switch (paint)
        {
            case Paint.RgbImage:
                Assert.Equal("DeviceRGB", ImageObjects(pdf).Single().Name("ColorSpace"));
                break;
            case Paint.GreyImage:
                Assert.Equal("DeviceGray", ImageObjects(pdf).Single().Name("ColorSpace"));
                break;
            case Paint.CmykImage:
                Assert.Equal("DeviceCMYK", ImageObjects(pdf).Single().Name("ColorSpace"));
                break;
            case Paint.NoteBlock:
                Assert.Contains(" rg", content);
                break;
            default:
                Assert.Contains(" RG", content);
                break;
        }

        Assert.Equal(cmykIntent ? 4 : 3, OutputIntentComponents(pdf));

        // veraPDF 6.2.4.3-2 (DeviceRGB needs an RGB output intent), -3 (DeviceCMYK needs a CMYK one) and -4
        // (DeviceGray needs any PDF/A output intent). The library writes the file in the mismatching cases (#474).
        var failedAll = VeraFailures(ConformanceAuditG2Support.Flavour(claim), file);
        var failed = failedAll.Where(f => f.StartsWith("6.2.4.3", StringComparison.Ordinal));
        Assert.Equal(ExpectedColourRule(paint, cmykIntent) is { } rule ? [rule] : [], failed.ToArray());

        // 6.2.3 and 6.2.4.2: the profile of the intent, sRGB or the generic CMYK one, passes veraPDF's rules for an
        // output profile (prtr or mntr, version below 5), and nothing else in these files fails. The CMYK one has no
        // colour tables (#1030).
        Assert.DoesNotContain(failedAll, f => f.StartsWith("6.2.3", StringComparison.Ordinal));
        Assert.Equal(failed.ToArray(), failedAll.ToArray());
    }

    [Theory]
    [InlineData(Paint.CmykImage, false)]
    [InlineData(Paint.RgbImage, true)]
    [InlineData(Paint.NoteBlock, true)]
    [InlineData(Paint.BandRule, true)]
    public void Iso19005_2_6_2_4_3_PinsTodayAFileThatPaintsAColourItsOutputIntentDoesNotCoverIsSavedWithItsClaim(Paint paint,
        bool cmykIntent)
    {
        // #474 asks the save to report that the claim cannot be met, through the notify-and-continue channel, and to
        // write the file. That channel has no member for this report yet (Layout has TextEncodingWarnings and
        // BandTruncations only), so there is nothing to assert about the report. What is pinned is the write: the
        // save does not throw, the claim is stamped as part 2 conformance B, and veraPDF fails 6.2.4.3.
        var file = PaintFile(paint, PdfConformance.PdfA2b, cmykIntent);
        var text = System.Text.Encoding.Latin1.GetString(file);
        Assert.Matches(@"pdfaid:part[^0-9]{1,8}2", text);
        Assert.Matches(@"pdfaid:conformance[^A-Z]{1,8}B", text);
        Assert.Contains(VeraFailures("2b", file), f => f.StartsWith("6.2.4.3", StringComparison.Ordinal));
    }

    [Theory(Skip = "Gap #303: the note block's fill and border are a bare /Artifact BMC. PDF/A-2a has only a should " +
        "(19005-2 6.7.3.1) for the Layout type, and ISO 14289-1 7.8 is about running headers and footers.")]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public void Iso19005_2_6_7_3_1_TheNoteBlockArtifactCarriesATypeInItsPropertyList(PdfConformance claim)
    {
        using var pdf = new Pdf(NoteFile(claim));
        var (_, before, _) = Region(pdf.Page(0), "rg");
        Assert.Equal("BDC", before!.Name);
        Assert.Equal("/Artifact", before.Operands[0]);
        Assert.Contains("/Type", before.Operands);
    }

    // ── ISO 19005-2 6.2.10, 32000-1 11.4.7: transparency without a page group ─────────────────────

    [Theory]
    [MemberData(nameof(AlphaKindNames))]
    public void Iso19005_2_6_2_10_AnImageWithASoftMaskNeedsNoPageGroupWhenAnOutputIntentIsPresent(string name)
    {
        var kind = KindTable[name];
        foreach (var claim in Claims)
        {
            var file = ImageFile(claim, kind);
            using var pdf = new Pdf(file);

            // The construct: the page draws an image that has an SMask.
            Assert.NotNull(Assert.Single(ImageObjects(pdf)).SoftMask);

            // 32000-1 Table 30 and 11.4.7: Group is optional, and the library writes none. 19005-2 6.2.10 needs a
            // group with CS only when the file has no PDF/A output intent, which a PDF/A file here always has.
            var page = pdf.Reader.GetPage(0).Dictionary;
            Assert.Null(page.Get(N("Group")));
            var resources = pdf.Dict(page.Get(N("Resources")));
            Assert.Null(resources.Get(N("ExtGState")));
            if (PdfA(claim))
                Assert.Equal(3, OutputIntentComponents(pdf));
        }
    }

    [Theory]
    [MemberData(nameof(OracleClaimData))]
    public void Iso19005_2_6_2_10_TheTransparentImagesOfEveryLoaderPassVeraPdfAndQpdf(PdfConformance claim)
    {
        var kinds = KindTable.Values.Where(k => k.SMask is not null).ToArray();
        var file = ImageFile(claim, kinds);
        using var pdf = new Pdf(file);
        Assert.Equal(kinds.Length, ImageObjects(pdf).Count(i => i.SoftMask is not null));
        Assert.Empty(VeraFailures(ConformanceAuditG2Support.Flavour(claim), file));
        QpdfChecks(file);
    }

    // ── Every loader's output under each claim ─────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(OracleClaimData))]
    public void Iso19005_2_6_2_8_TheOutputOfEveryLoaderThatNeedsNoCmykIntentPassesVeraPdfAndQpdf(PdfConformance claim)
    {
        var kinds = KindTable.Values.Where(k => k.ColorSpace != "DeviceCMYK").ToArray();
        var file = ImageFile(claim, kinds);

        // The construct: one image XObject for each kind, with a soft mask for each of the alpha kinds.
        using var pdf = new Pdf(file);
        Assert.Equal(kinds.Length, ImageObjects(pdf).Count(i => !i.Resource.Contains("/SMask")));
        Assert.Equal(kinds.Count(k => k.SMask is not null), ImageObjects(pdf).Count(i => i.SoftMask is not null));

        Assert.Empty(VeraFailures(ConformanceAuditG2Support.Flavour(claim), file));

        // qpdf decodes a DCT body to check it, and a frame header alone is not a decodable JPEG, so the check
        // covers the file without the JPEG kinds.
        QpdfChecks(ImageFile(claim, [.. kinds.Where(k => k.Filter != "DCTDecode")]));
    }

    // ── ISO 14289-1 7.3, Matterhorn 13 and 01: a figure is tagged, a decoration is an artifact ───

    private static List<PdfDictionary> StructElements(Pdf pdf)
    {
        var found = new List<PdfDictionary>();
        if (pdf.Catalog.Get(N("StructTreeRoot")) is not { } rootObject)
            return found;
        Walk(pdf.Dict(rootObject).Get(N("K")));
        return found;

        void Walk(PdfObject? node)
        {
            switch (pdf.Resolve(node))
            {
                case PdfArray array:
                    foreach (var item in array.Items())
                        Walk(item);
                    break;
                case PdfDictionary dict:
                    if (dict.Get(N("S")) is not null)
                        found.Add(dict);
                    Walk(dict.Get(N("K")));
                    break;
            }
        }
    }

    /// <summary>The marked-content tags open at each Do, by image resource name.</summary>
    private static List<(string Resource, string[] Open, int? Mcid)> DrawnWithTags(string content)
    {
        var drawn = new List<(string, string[], int?)>();
        var open = new Stack<(string Tag, int? Mcid)>();
        var ops = Operators(content);
        for (var i = 0; i < ops.Count; i++)
        {
            var op = ops[i];
            switch (op.Name)
            {
                case "BMC":
                    open.Push((op.Operands[0][1..], null));
                    break;
                case "BDC":
                    var mcid = op.Operands.IndexOf("/MCID") is var k and >= 0 ? (int?)int.Parse(op.Operands[k + 1], CultureInfo.InvariantCulture) : null;
                    open.Push((op.Operands[0][1..], mcid));
                    break;
                case "EMC":
                    open.Pop();
                    break;
                case "Do":
                    drawn.Add((op.Operands[0][1..], [.. open.Select(o => o.Tag).Reverse()], open.FirstOrDefault().Mcid));
                    break;
            }
        }

        return drawn;
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso14289_1_7_3_ABodyImageIsAFigureWithAltTextWhenTheFileIsTagged(PdfConformance claim)
    {
        var doc = NewDocument(claim);
        doc.Add(new LayoutImage(Load(KindTable["png-rgb8"])) { Width = 40, Height = 20, AltText = "Two coloured squares" });
        doc.Add(new LayoutImage(Load(KindTable["png-grey8"])) { Width = 40, Height = 20 });
        var file = Save(doc);
        using var pdf = new Pdf(file);
        var drawn = DrawnWithTags(pdf.Page(0));

        // The construct: two images are drawn.
        Assert.Equal(2, drawn.Count);
        if (!Tagged(claim))
        {
            // Without a claim to tag, or under PDF/A level B and U, an image is drawn outside marked content.
            Assert.All(drawn, d => Assert.Empty(d.Open));
            Assert.Empty(StructElements(pdf));
            return;
        }

        // Tagged: each image is in a Figure sequence with an MCID, and a Figure structure element carries Alt (7.3,
        // Table 323). An image with no AltText gets the word Figure (#583: not a description, which only a person
        // can judge: Matterhorn 13-004 machine-checks presence, 13-004's meaning is human-only).
        Assert.All(drawn, d => Assert.Equal(["Figure"], d.Open));
        var figures = StructElements(pdf).Where(e => ((PdfName)e.Get(N("S"))!).Value == "Figure").ToArray();
        Assert.Equal(2, figures.Length);
        Assert.Equal(["Two coloured squares", "Figure"], figures.Select(f => TextString(f.Get(N("Alt"))!)).ToArray());

        // 14.7.4.4: content items that are marked-content sequences are found through the page's StructParents key,
        // so the image XObject carries none.
        Assert.NotNull(pdf.Reader.GetPage(0).Dictionary.Get(N("StructParents")));
        Assert.All(ImageObjects(pdf), i => Assert.Null(i.Dict.Get(N("StructParent"))));
        Assert.Equal(drawn.Select(d => d.Mcid), figures.Select(f => (int?)Num(f.Get(N("K")))));
    }

    [Theory]
    [MemberData(nameof(OracleClaimData))]
    public void Iso14289_1_7_3_VeraPdfAcceptsATaggedFigureAndAnArtifactBackgroundUnderEveryClaim(PdfConformance claim)
    {
        var doc = NewDocument(claim);
        doc.Add(new LayoutImage(Load(KindTable["png-rgba8"])) { Width = 40, Height = 20, AltText = "A red square" });
        var file = NoteFile(claim, null, doc);
        Assert.Empty(VeraFailures(ConformanceAuditG2Support.Flavour(claim), file));
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso14289_1_7_3_ALogoInABandIsAnArtifactAndNotAFigure(PdfConformance claim)
    {
        var doc = NewDocument(claim);
        var logo = new LayoutImage(Load(KindTable["png-rgb8"]));
        doc.Header = new RunningBand(BandZone.Logo(logo), BandZone.Empty, BandZone.Empty) { Height = 30 };
        doc.Add(new Paragraph("Body text.", Style(doc, DejaVu)));
        var file = Save(doc);
        using var pdf = new Pdf(file);
        var drawn = DrawnWithTags(pdf.Page(0));

        // The construct: the logo is drawn once.
        var one = Assert.Single(drawn);
        if (Tagged(claim))
        {
            // Decoration is an artifact (7.3 first exception, and 7.1: artifacts are not in the tree).
            Assert.Equal(["Artifact"], one.Open);
            Assert.DoesNotContain(StructElements(pdf), e => ((PdfName)e.Get(N("S"))!).Value == "Figure");
        }
        else
        {
            Assert.Empty(one.Open);
        }
    }

    [Fact]
    public void Iso14289_1_7_1_WhatIsPaintedOutsideTheStructureIsAnArtifactAndNothingIsPaintedOutsideBoth()
    {
        // veraPDF 7.1-3: every painted object is either tagged or inside an Artifact sequence. A note block, a band
        // rule, a logo and a body image together leave nothing outside both.
        var doc = NewDocument(PdfConformance.PdfUA1);
        doc.Footer = new RunningBand("Page {page}", Style(doc, DejaVu, 9)) { Rule = new BandRule(BandRulePosition.Above, 1, Ink) };
        doc.Header = new RunningBand(BandZone.Logo(new LayoutImage(Load(KindTable["png-rgb8"]))), BandZone.Empty,
            BandZone.Empty)
        { Height = 30 };
        doc.Add(new LayoutImage(Load(KindTable["png-rgba8"])) { Width = 40, Height = 20, AltText = "A red square" });
        var file = NoteFile(PdfConformance.PdfUA1, null, doc);
        Assert.Empty(VeraFailures("ua1", file));
        QpdfChecks(file);

        // The construct: the page paints a fill, a stroke and two images.
        using var pdf = new Pdf(file);
        var names = Operators(pdf.Page(0)).Select(o => o.Name).ToList();
        Assert.Contains("f", names);
        Assert.Contains("S", names);
        Assert.Equal(2, names.Count(n => n == "Do"));
        Assert.Equal(names.Count(n => n is "BMC" or "BDC"), names.Count(n => n == "EMC"));
    }
}
