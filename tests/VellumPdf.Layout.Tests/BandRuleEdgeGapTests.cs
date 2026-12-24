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

    private static byte[] Save(RunningBand band, bool header, bool tagged = false)
    {
        using var doc = new Document { PageSize = new PdfRectangle(0, 0, 300, 300), Margins = new EdgeInsets(20) };
        doc.Tagged = tagged;
        if (header) doc.Header = band;
        else doc.Footer = band;
        doc.Add(new Heading("H1", Courier10));
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    // The rule's y, the band text's baseline and the body's baseline, in PDF coordinates.
    private static (double Rule, double Band, double Body) At(byte[] pdf)
    {
        var content = Assert.Single(PageContents(pdf));
        var shown = Shown.Matches(content).ToDictionary(m => m.Groups["t"].Value, m => N(m.Groups["y"].Value));
        return (N(Assert.Single(Line.Matches(content)).Groups["y"].Value), shown["band"], shown["H1"]);
    }

    // With an automatic height the band grows by the gap: the content moves by it, and the rule and the
    // band's text stay where they were on a header's content-side rule and a footer's.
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

    [Fact]
    public void AZeroGap_writesWhatNoGapWrites()
    {
        var without = At(Save(Zoned(new BandRule(BandRulePosition.Below)), true));

        foreach (var zero in new[] { 0.0, -0.0 })
            Assert.Equal(without, At(Save(Zoned(Rule(BandRulePosition.Below, zero)), true)));
        Assert.Equal(0, new BandRule(BandRulePosition.Below).EdgeGap);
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
        // The same height holds the band without the gap.
        Save(Zoned(Rule(BandRulePosition.Below, 0), 14), true);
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

    // A logo is as tall as the band less the rule, its clearance and the gap.
    [Fact]
    public void ALogo_keepsItsHeightInAnAutomaticBand_andGivesTheGapInAFixedOne()
    {
        RunningBand Band(double gap, double? height) =>
            Zoned(Rule(BandRulePosition.Below, gap), height);

        Assert.Equal(Band(0, null).LogoHeight, Band(3, null).LogoHeight, 1e-9);
        Assert.Equal(Band(0, 24).LogoHeight - 3, Band(3, 24).LogoHeight, 1e-9);
    }

    [Fact]
    public void ATaggedDocument_keepsTheMovedRuleInTheBandsArtifact()
    {
        var content = Assert.Single(PageContents(Save(Zoned(Rule(BandRulePosition.Below, 3)), true, tagged: true)));

        var rule = Assert.Single(Line.Matches(content));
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
    }
}
