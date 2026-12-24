// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #1040: <see cref="BandRule.EdgeGap"/>. Pages are 300 x 300 pt with 20 pt margins and the text is
/// Courier at 10 pt: a zoned band's automatic height is 16 (leading 12 plus 4), its text box 10.55 tall,
/// and a 0.5 pt rule takes 1.5 with its clearance. A rule's centre is the edge gap plus half its width
/// inside the edge <see cref="BandRule.Position"/> names.
/// </summary>
public sealed class BandRuleEdgeGapTests
{
    private const double Text = 0.805 * 10 + 0.25 * 10;

    private static readonly Regex Line = new(@"(?m)^\S+ (?<y>\S+) m\n\S+ \k<y> l\nS$");
    private static readonly Regex Shown = new(@"(?m)^1 0 0 1 \S+ (?<y>\S+) Tm\n\((?<t>[^)]*)\) Tj$");

    private static double N(string value) => double.Parse(value, CultureInfo.InvariantCulture);

    private static RunningBand Zoned(BandRule rule, double? height = null) =>
        new(new BandZone("band", Courier10), BandZone.Empty, BandZone.Empty) { Rule = rule, Height = height };

    private static BandRule Rule(BandRulePosition position, double gap) => new(position) { EdgeGap = gap };

    private static Document Page(RunningBand? band, bool header)
    {
        var doc = new Document { PageSize = new PdfRectangle(0, 0, 300, 300), Margins = new EdgeInsets(20) };
        if (header) doc.Header = band;
        else doc.Footer = band;
        return doc;
    }

    private static byte[] Bytes(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static byte[] Save(RunningBand band, bool header, bool tagged = false)
    {
        using var doc = Page(band, header);
        doc.Tagged = tagged;
        doc.Add(new Heading("H1", Courier10));
        return Bytes(doc);
    }

    // The rule's y, the band text's baseline and the body's baseline, in PDF coordinates.
    private static (double Rule, double Band, double Body) At(byte[] pdf)
    {
        var content = Assert.Single(PageContents(pdf));
        var shown = Shown.Matches(content).ToDictionary(m => m.Groups["t"].Value, m => N(m.Groups["y"].Value));
        return (N(Assert.Single(Line.Matches(content)).Groups["y"].Value), shown["band"], shown["H1"]);
    }

    // With an automatic height the band grows by the gap: a header starts the content that much lower
    // and a footer ends it that much higher, which moves no line of a page this empty. A header's
    // Below rule and a footer's Above rule stay where they were on the page.
    [Theory]
    [InlineData(true, BandRulePosition.Below, 264.25, 264.25, -3)]
    [InlineData(false, BandRulePosition.Above, 35.75, 35.75, 0)]
    [InlineData(true, BandRulePosition.Above, 279.75, 276.75, -3)]
    [InlineData(false, BandRulePosition.Below, 20.25, 23.25, 0)]
    public void AnAutomaticHeight_growsByTheGap(
        bool header, BandRulePosition position, double ruleWithout, double ruleWith, double bodyMoves)
    {
        var without = At(Save(Zoned(Rule(position, 0)), header));
        var with = At(Save(Zoned(Rule(position, 3)), header));

        Assert.Equal(19, Zoned(Rule(position, 3)).EffectiveHeight);
        Assert.Equal(ruleWithout, without.Rule, 1e-5);
        Assert.Equal(ruleWith, with.Rule, 1e-5);
        Assert.Equal(bodyMoves, with.Body - without.Body, 1e-5);
        // The text keeps its place in what the rule and the gap leave of the band. On the page it moves
        // only where the gap is on the page's side of it.
        var textMoves = (header, position) switch
        {
            (true, BandRulePosition.Above) => -3.0,
            (false, BandRulePosition.Below) => 3.0,
            _ => 0.0,
        };
        Assert.Equal(textMoves, with.Band - without.Band, 1e-5);
    }

    // A fixed height keeps the content where it is and takes the gap from the band: the rule moves into
    // the band by the gap, and the text centres in what is left.
    [Theory]
    [InlineData(true, BandRulePosition.Below, 256.25, 259.25, 1.5)]
    [InlineData(false, BandRulePosition.Above, 43.75, 40.75, -1.5)]
    [InlineData(true, BandRulePosition.Above, 279.75, 276.75, -1.5)]
    [InlineData(false, BandRulePosition.Below, 20.25, 23.25, 1.5)]
    public void AFixedHeight_keepsTheContent(
        bool header, BandRulePosition position, double ruleWithout, double ruleWith, double textMoves)
    {
        var without = At(Save(Zoned(Rule(position, 0), 24), header));
        var with = At(Save(Zoned(Rule(position, 3), 24), header));

        Assert.Equal(ruleWithout, without.Rule, 1e-5);
        Assert.Equal(ruleWith, with.Rule, 1e-5);
        Assert.Equal(0, with.Body - without.Body, 1e-5);
        Assert.Equal(textMoves, with.Band - without.Band, 1e-5);
    }

    // A string band's height does not count its rule, so only the line moves, and nothing is checked.
    [Theory]
    [InlineData(true, BandRulePosition.Below, 3, 3)]
    [InlineData(false, BandRulePosition.Above, 3, -3)]
    [InlineData(true, BandRulePosition.Below, 500, 500)]
    public void AStringBand_movesTheLineAlone(bool header, BandRulePosition position, double gap, double ruleMoves)
    {
        RunningBand Band(double g) => new("band", Courier10) { Rule = Rule(position, g) };

        var without = At(Save(Band(0), header));
        var with = At(Save(Band(gap), header));

        Assert.Equal(ruleMoves, with.Rule - without.Rule, 1e-5);
        Assert.Equal(without.Band, with.Band);
        Assert.Equal(without.Body, with.Body);
    }

    [Theory]
    [InlineData(-1.0, "-1")]
    [InlineData(double.NaN, "NaN")]
    [InlineData(double.PositiveInfinity, "Infinity")]
    [InlineData(double.NegativeInfinity, "-Infinity")]
    public void AGapThatIsNotAFiniteNumberOfAtLeastZero_isRefusedWhenSet(double gap, string shown)
    {
        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => Rule(BandRulePosition.Below, gap));

        Assert.Equal("value", refused.ParamName);
        Assert.StartsWith(
            $"A rule's edge gap must be a finite number of at least zero (was {shown}).",
            refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void AZeroGap_writesTheBytesThatNoGapWrites(bool header, bool zoned)
    {
        var position = header ? BandRulePosition.Below : BandRulePosition.Above;
        byte[] Written(BandRule rule)
        {
            var band = zoned ? Zoned(rule) : new RunningBand("band", Courier10) { Rule = rule };
            using var doc = Page(band, header);
            doc.Timestamp = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
            doc.DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F");
            doc.Add(new Heading("H1", Courier10));
            return Bytes(doc);
        }

        var without = Written(new BandRule(position));

        Assert.Equal(without, Written(Rule(position, 0.0)));
        Assert.Equal(without, Written(Rule(position, -0.0)));
        Assert.Equal(0, new BandRule(position).EdgeGap);
    }

    [Fact]
    public void AFixedHeightThatCannotHoldTheGap_isRefusedByTheSave()
    {
        var refused = Assert.Throws<InvalidOperationException>(
            () => Save(Zoned(Rule(BandRulePosition.Below, 3), 14), true));

        var need = FormattableString.Invariant($"{Text + 1.5 + 3}");
        Assert.Equal(
            FormattableString.Invariant(
                $"The header band's height (14) cannot hold its content: its text box is {Text} tall and its rule is 0.5 wide with a clearance of 1 and an edge gap of 3, which needs {need}. Give the band a height of at least {need}, leave Height unset, or use a smaller BandRule.EdgeGap."),
            refused.Message);
        // The same height holds the band without the gap, and the refused document takes it.
        using var doc = Page(Zoned(Rule(BandRulePosition.Below, 3), 14), header: true);
        doc.Add(new Heading("H1", Courier10));
        Assert.Throws<InvalidOperationException>(() => Bytes(doc));
        doc.Header = Zoned(Rule(BandRulePosition.Below, 0), 14);
        Assert.NotEmpty(Bytes(doc));
    }

    [Fact]
    public void AHeightThatNoSmallerGapWouldHelp_isNotAdvisedOne()
    {
        var refused = Assert.Throws<InvalidOperationException>(
            () => Save(Zoned(Rule(BandRulePosition.Below, 3), 11), true));

        var need = FormattableString.Invariant($"{Text + 1.5 + 3}");
        Assert.Equal(
            FormattableString.Invariant(
                $"The header band's height (11) cannot hold its content: its text box is {Text} tall and its rule is 0.5 wide with a clearance of 1 and an edge gap of 3, which needs {need}. Give the band a height of at least {need}, or leave Height unset."),
            refused.Message);
    }

    [Fact]
    public void ARangesBandThatCannotHoldTheGap_isNamedByTheRefusal()
    {
        using var doc = new Document { PageSize = new PdfRectangle(0, 0, 300, 300), Margins = new EdgeInsets(20) };
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal)
        {
            Header = Zoned(Rule(BandRulePosition.Below, 3), 14),
        };
        doc.Add(new Heading("H1", Courier10));

        var refused = Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));

        Assert.StartsWith("The height (14) of ", refused.Message, StringComparison.Ordinal);
        Assert.Contains("and an edge gap of 3, which needs ", refused.Message, StringComparison.Ordinal);
    }

    // An automatic height is never refused, whatever rounding the sum of the text box, the rule and the
    // gap takes: a leading of 1 makes that sum the height.
    [Fact]
    public void AnAutomaticHeight_isNeverTooSmall()
    {
        var style = new TextStyle { Font = VellumPdf.Fonts.Standard14.Courier, FontSize = 9.7, Leading = 1 };
        foreach (var width in new[] { 0.1, 0.3, 0.7, 1.0 / 3 })
        {
            for (var i = 1; i <= 200; i++)
            {
                var band = new RunningBand(new BandZone("band", style), BandZone.Empty, BandZone.Empty)
                {
                    Rule = new BandRule(BandRulePosition.Below, width) { EdgeGap = i * 0.1 / 3 },
                };
                band.ValidateZones(RunningBandKind.Header, 260);
            }
        }
    }

    // A logo is as tall as the band less the rule, its clearance and the gap: an automatic band of 16,
    // or 19 with the gap, draws it 14.5 tall, and a set height of 24 draws it 22.5 and then 19.5.
    [Theory]
    [InlineData(BandRulePosition.Below, 0.0, null, 14.5)]
    [InlineData(BandRulePosition.Below, 3.0, null, 14.5)]
    [InlineData(BandRulePosition.Below, 0.0, 24.0, 22.5)]
    [InlineData(BandRulePosition.Below, 3.0, 24.0, 19.5)]
    [InlineData(BandRulePosition.Above, 3.0, 24.0, 19.5)]
    public void ALogo_keepsItsHeightInAnAutomaticBand_andGivesTheGapInASetOne(
        BandRulePosition position, double gap, double? height, double expected)
    {
        var band = new RunningBand(
            BandZone.Logo(LayoutImage.FromBytes(ImageFixtures.Jpeg(8, 4))), BandZone.Empty, new BandZone("band", Courier10))
        {
            Rule = Rule(position, gap),
            Height = height,
        };

        var content = Assert.Single(PageContents(Save(band, true)));

        var drawn = Assert.Single(Regex.Matches(content, @"(?m)^(\S+) 0 0 (\S+) \S+ \S+ cm$"));
        Assert.Equal(expected, N(drawn.Groups[2].Value), 1e-5);
        Assert.Equal(expected * 2, N(drawn.Groups[1].Value), 1e-5);
    }

    // With nothing but a rule the automatic height is the default style's leading plus 4, 18.4, and the
    // gap on top: the line stays on the page and the content starts 3 lower.
    [Fact]
    public void ABandOfARuleAlone_growsByTheGap()
    {
        (double Line, double Body) Written(double gap)
        {
            var band = new RunningBand(BandZone.Empty, BandZone.Empty, BandZone.Empty)
            {
                Rule = Rule(BandRulePosition.Below, gap),
            };
            var content = Assert.Single(PageContents(Save(band, true)));
            return (N(Assert.Single(Line.Matches(content)).Groups["y"].Value),
                N(Shown.Match(content).Groups["y"].Value));
        }

        var (without, with) = (Written(0), Written(3));

        Assert.Equal(261.85, without.Line, 1e-5);
        Assert.Equal(261.85, with.Line, 1e-5);
        Assert.Equal(-3, with.Body - without.Body, 1e-5);
    }

    // Nineteen lines of 12 points fit the 244 that a footer of 16 leaves. With a gap of 20 it leaves
    // 224, and a line goes to a second page.
    [Fact]
    public void AFootersGap_sendsALineToTheNextPage()
    {
        int Pages(double gap)
        {
            using var doc = Page(Zoned(Rule(BandRulePosition.Above, gap)), header: false);
            doc.Add(new Paragraph(string.Join(' ', Enumerable.Repeat(new string('x', 40), 19)), Courier10));
            return PageContents(Bytes(doc)).Count;
        }

        Assert.Equal(1, Pages(0));
        Assert.Equal(2, Pages(20));
    }

    // Every page reserves the tallest header. A range's band of 40 sets the room on the first page too,
    // so the gap of the document's 16 point band moves nothing; a gap that makes the range's band the
    // tallest moves the content of the first page, which draws the document's band.
    [Fact]
    public void TheTallestBand_setsTheRoomOnEveryPage()
    {
        double FirstBody(double documentGap, double? rangeHeight, double rangeGap)
        {
            using var doc = Page(Zoned(Rule(BandRulePosition.Below, documentGap)), header: true);
            doc.Add(new Heading("H1", Courier10));
            doc.Add(new PageBreak
            {
                PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal)
                {
                    Header = Zoned(Rule(BandRulePosition.Below, rangeGap), rangeHeight),
                },
            });
            doc.Add(new Heading("H2", Courier10));
            var first = PageContents(Bytes(doc))[0];
            return N(Shown.Matches(first).Single(m => m.Groups["t"].Value == "H1").Groups["y"].Value);
        }

        Assert.Equal(FirstBody(0, 40, 0), FirstBody(3, 40, 0), 1e-5);
        Assert.Equal(-30, FirstBody(0, null, 30) - FirstBody(0, null, 0), 1e-5);
    }

    // A set height that holds the gap still has to leave the page room, and keeps the old message.
    [Fact]
    public void ASetHeightThatUsesUpThePage_keepsTheOldMessage()
    {
        var refused = Assert.Throws<ArgumentException>(
            () => Save(Zoned(Rule(BandRulePosition.Below, 3), 260), true));

        Assert.Equal(
            "The computed content area has no positive size (260.0×0.0pt). The margins, header, and footer together exceed the page dimensions. Reduce the margins or band heights. (Parameter 'margins')",
            refused.Message);
    }

    // The page's content box is 260 tall without bands. An automatic height of 16 plus 244 leaves none,
    // and plus 239 leaves 5, which the heading does not fit.
    // A header, a footer and a range's header. The refusal comes before the layout, so the same
    // document saves once the band has a smaller gap.
    [Theory]
    [InlineData("header")]
    [InlineData("footer")]
    [InlineData("range")]
    public void AGapThatUsesUpThePage_isRefusedByTheSave(string where)
    {
        var position = where == "footer" ? BandRulePosition.Above : BandRulePosition.Below;
        void Set(Document doc, double gap)
        {
            var band = Zoned(Rule(position, gap));
            if (where == "header") doc.Header = band;
            else if (where == "footer") doc.Footer = band;
            else doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = band };
        }

        using var doc = Page(null, header: true);
        Set(doc, 244);
        doc.Add(new Heading("H1", Courier10));

        var none = Assert.Throws<ArgumentException>(() => Bytes(doc));

        Assert.StartsWith("The computed content area has no positive size (260.0×0.0pt).", none.Message, StringComparison.Ordinal);
        Assert.EndsWith(
            " Reduce the margins, the band heights or BandRule.EdgeGap, which an automatic band height includes. (Parameter 'margins')",
            none.Message, StringComparison.Ordinal);
        Set(doc, 3);
        Assert.NotEmpty(Bytes(doc));
    }

    // An area of 5 does not hold the heading. The layout has started, so the document is spent.
    [Fact]
    public void AGapThatLeavesTooLittleRoom_isRefusedAfterTheLayoutStarted()
    {
        using var doc = Page(Zoned(Rule(BandRulePosition.Below, 239)), header: true);
        doc.Add(new Heading("H1", Courier10));

        Assert.Throws<InvalidOperationException>(() => Bytes(doc));

        doc.Header = Zoned(Rule(BandRulePosition.Below, 3));
        Assert.Throws<InvalidOperationException>(() => Bytes(doc));
    }

    // A taller band with a set height is what uses up the page, so the advice does not name the gap of
    // the document's band.
    [Fact]
    public void ATallerBandWithASetHeight_keepsTheOldAdvice()
    {
        using var doc = Page(Zoned(Rule(BandRulePosition.Below, 3)), header: true);
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = Zoned(new BandRule(BandRulePosition.Below), 300) };
        doc.Add(new Heading("H1", Courier10));

        var refused = Assert.Throws<ArgumentException>(() => Bytes(doc));

        Assert.StartsWith("The computed content area has no positive size (260.0×-40.0pt).", refused.Message, StringComparison.Ordinal);
        Assert.EndsWith(" Reduce the margins or band heights. (Parameter 'margins')", refused.Message, StringComparison.Ordinal);
    }

    // A width that is not positive is refused for the margins alone, before the bands are read.
    [Fact]
    public void AWidthThatIsNotPositive_isRefusedForTheMargins()
    {
        using var doc = Page(Zoned(Rule(BandRulePosition.Below, 3)), header: true);
        doc.Margins = new EdgeInsets(20, 150, 20, 150);
        doc.Add(new Heading("H1", Courier10));

        var refused = Assert.Throws<ArgumentException>(() => Bytes(doc));

        Assert.Equal(
            "Horizontal margins (300.0pt) meet or exceed page width (300.0pt). Reduce the left/right margins. (Parameter 'margins')",
            refused.Message);
    }

    // The line moves inside the artifact that holds the band: a zoned band's own, and on a string band
    // the rule's.
    [Theory]
    [InlineData(true, 259.25)]
    [InlineData(false, 267.25)]
    public void ATaggedDocument_keepsTheMovedRuleInTheBandsArtifact(bool zoned, double expected)
    {
        var band = zoned
            ? Zoned(Rule(BandRulePosition.Below, 3), 24)
            : new RunningBand("band", Courier10) { Rule = Rule(BandRulePosition.Below, 3) };

        var content = Assert.Single(PageContents(Save(band, true, tagged: true)));

        var rule = Assert.Single(Line.Matches(content));
        Assert.Equal(expected, N(rule.Groups["y"].Value), 1e-5);
        var opened = content.LastIndexOf("/Artifact", rule.Index, StringComparison.Ordinal);
        Assert.True(opened >= 0, content);
        Assert.DoesNotContain("EMC", content[opened..rule.Index], StringComparison.Ordinal);
    }

    // Without a claim a huge gap is written; under one the canvas refuses the number at the save.
    [Fact]
    public void AGapBeyondTheLargestRealOfPdfA_isRefusedByTheSaveUnderTheClaim()
    {
        using var doc = FontReportSupport.NewDocument(PdfConformance.PdfA2b);
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 10 };
        doc.Header = new RunningBand("band", style) { Rule = Rule(BandRulePosition.Below, 1e39) };
        doc.Add(new Heading("H1", style));

        var refused = Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));

        Assert.Contains("6.1.13", refused.Message, StringComparison.Ordinal);
        // The layout had started, so a smaller gap does not revive the document.
        doc.Header = new RunningBand("band", style) { Rule = Rule(BandRulePosition.Below, 3) };
        Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));
    }
}
