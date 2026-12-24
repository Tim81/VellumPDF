// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Conformance.Rules.Fonts;
using VellumPdf.Conformance.Tests.Oracle;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Forms;
using HandFile = VellumPdf.Conformance.Tests.AppearanceFontInputTests.HandFile;
using KernelConformance = VellumPdf.Document.PdfConformance;

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// The nine rules that judge a font dictionary also judge a font that only an annotation appearance
/// shows (#952). One violating font per rule, on hand-built files.
/// </summary>
[Collection("veraPDF")]
public sealed class AppearanceFontDictionaryTests
{
    public static TheoryData<string> Fonts =>
    [
        "no Type",
        "Identity with no ToUnicode",
        "CIDSystemInfo",
        "CMap name",
        "no CIDToGIDMap",
        "CIDSet",
        "CharSet",
        "MacExpertEncoding",
        "symbolic with Encoding",
    ];

    [Theory]
    [MemberData(nameof(Fonts))]
    public void AFontOfAnAppearanceIsJudgedAsAPageFontIs(string font)
    {
        var rule = Rule(font);
        var onPage = Built(font, (file, number) => file.Page(number, "AA"));
        var inStamp = Built(font, (file, number) => file.Page(annots: [file.Stamp(number, "AA")]));

        var page = Assert.Single(Found(onPage, rule.Level), a => a.RuleId == rule.Id);
        var appearance = Assert.Single(Found(inStamp, rule.Level), a => a.RuleId == rule.Id);

        Assert.Equal(page.Message + Suffix(1, appearance.Clause), appearance.Message);
        Assert.True(VeraPdfFails(inStamp, rule));
    }

    [Theory]
    [MemberData(nameof(Fonts))]
    public void AHiddenAnnotationIsRead(string font)
    {
        var rule = Rule(font);
        var bytes = Built(font, (file, number) => file.Page(annots:
        [
            file.Annotation(file.Form($"<< /Font << /F {number} 0 R >> >>", "AA", 0), flags: 2),
        ]));

        Assert.Single(Found(bytes, rule.Level), a => a.RuleId == rule.Id);
        Assert.True(VeraPdfFails(bytes, rule));
    }

    // Preflight judges an appearance font where a glyph is referenced. veraPDF is expected to judge one
    // selected for an empty string too (measured for embedding, D13); its mapping rule asks each glyph,
    // so it should have nothing to ask there.
    [Theory]
    [MemberData(nameof(Fonts))]
    public void AFontSelectedForAnEmptyStringIsNotJudged(string font)
    {
        var rule = Rule(font);
        var bytes = Built(font, (file, number) => file.Page(annots: [file.Stamp(number, "")]));

        Assert.DoesNotContain(Found(bytes, rule.Level), a => a.RuleId == rule.Id);
        Assert.Equal(font != "Identity with no ToUnicode", VeraPdfFails(bytes, rule));
    }

    // Rendering mode 3 shows glyphs, so the font is referenced.
    [Theory]
    [MemberData(nameof(Fonts))]
    public void AFontShownInModeThreeIsJudged(string font)
    {
        var rule = Rule(font);
        var bytes = Built(font, (file, number) => file.Page(annots: [file.Stamp(number, "AA", mode: 3)]));

        Assert.Single(Found(bytes, rule.Level), a => a.RuleId == rule.Id);
        Assert.True(VeraPdfFails(bytes, rule));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2U)]
    [InlineData(PdfConformance.PdfUA1)]
    public void AConformingFontOfAnAppearanceGetsNoFinding(PdfConformance level)
    {
        var file = new HandFile();
        var program = Program(file);
        var font = TrueType(file, program, flags: 32, "/WinAnsiEncoding");
        file.Page(annots: [file.Stamp(font, "A")]);

        Assert.DoesNotContain(Found(file.ToBytes(), level), a => a.Message.Contains(InAppearance, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Fonts))]
    public void AFontOnAPageAndInAnAppearanceGivesOneFindingWithNoPageNamed(string font)
    {
        var rule = Rule(font);
        var bytes = Built(font, (file, number) => file.Page(number, "AA", [file.Stamp(number, "AA")]));

        var finding = Assert.Single(Found(bytes, rule.Level), a => a.RuleId == rule.Id);

        Assert.DoesNotContain(InAppearance, finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFindingNamesTheFirstPageThatShowsTheFont()
    {
        var bytes = Built("symbolic with Encoding", (file, number) =>
        {
            file.Page();
            file.Page(annots: [file.Stamp(number, "A")]);
            file.Page(annots: [file.Stamp(number, "A")]);
        });

        var finding = Assert.Single(Found(bytes, PdfConformance.PdfUA1), a => a.RuleId == "ISO14289-1:7.21.6-3");

        Assert.Equal(
            "The symbolic TrueType font /DejaVuSans carries an /Encoding entry. PDF/UA-1 §7.21.6 requires symbolic "
            + "TrueType fonts to have no /Encoding entry in their font dictionary. The font is used in the "
            + "appearance of an annotation on page 2 (ISO 14289-1:2014, 7.21.6). Change that font, or remove the "
            + "conformance claim.",
            finding.Message);
    }

    // The font program of the first stamp does not decode. The rule goes on to the next font.
    [Fact]
    public void ADamagedAppearanceFontDoesNotEndTheRule()
    {
        var file = new HandFile();
        var program = file.AddStream("/Filter /FlateDecode /Length1 4", "not compressed"u8.ToArray());
        var damaged = Type1(file, program, "/a");
        var good = Built(file, "CharSet");
        file.Page(annots: [file.Stamp(damaged, "A"), file.Stamp(good, "A")]);

        var finding = Assert.Single(
            Found(file.ToBytes(), PdfConformance.PdfUA1), a => a.RuleId == "ISO14289-1:7.21.4.2-1");

        Assert.EndsWith(Suffix(1, finding.Clause), finding.Message, StringComparison.Ordinal);
    }

    // The rollover and down appearances are not read (#450). veraPDF 1.30.4 is expected, from its model
    // of an annotation, to report the font there.
    [Theory]
    [InlineData("R")]
    [InlineData("D")]
    public void ARolloverOrDownAppearanceIsNotRead(string key)
    {
        var rule = Rule("symbolic with Encoding");
        var bytes = Built("symbolic with Encoding", (file, number) =>
        {
            var normal = file.Form("<< >>", "", 0);
            var other = file.Form($"<< /Font << /F {number} 0 R >> >>", "A", 0);
            file.Page(annots:
            [
                file.Add(
                    "<< /Type /Annot /Subtype /Stamp /Rect [10 10 100 40] /F 4 "
                    + $"/AP << /N {normal} 0 R /{key} {other} 0 R >> >>"),
            ]);
        });

        Assert.DoesNotContain(Found(bytes, rule.Level), a => a.RuleId == rule.Id);
        Assert.True(VeraPdfFails(bytes, rule));
    }

    // The library writes its field appearances in Standard 14 fonts and, with no claim, ZapfDingbats.
    public static TheoryData<string, KernelConformance, PdfConformance> SavedFields
    {
        get
        {
            var data = new TheoryData<string, KernelConformance, PdfConformance>();
            string[] fields =
            [
                "text", "multiline text", "empty text", "check box on", "check box off", "radio group",
                "combo box", "list box", "push button",
            ];
            (KernelConformance Claim, PdfConformance Level)[] levels =
            [
                (KernelConformance.PdfA2b, PdfConformance.PdfA2B),
                (KernelConformance.PdfA2u, PdfConformance.PdfA2U),
                (KernelConformance.PdfA2a, PdfConformance.PdfA2A),
                (KernelConformance.PdfUA1, PdfConformance.PdfUA1),
            ];
            foreach (var field in fields)
            {
                foreach (var (claim, level) in levels)
                {
                    data.Add(field, claim, level);
                    data.Add(field, KernelConformance.None, level);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(SavedFields))]
    public void AFieldThisLibraryWritesGetsNoFindingForItsFontDictionaries(
        string field, KernelConformance claim, PdfConformance validated)
    {
        IEnumerable<PreflightAssertion> found = Found(Saved(field, claim), validated);

        // With no claim a button mark is drawn in ZapfDingbats with no /ToUnicode, which levels U and A
        // report (ISO 19005-2, 6.2.11.7.2).
        if (claim == KernelConformance.None && field is "check box on" or "check box off" or "radio group"
            && validated is PdfConformance.PdfA2U or PdfConformance.PdfA2A)
        {
            const string NoValue = "ISO19005-2:6.2.11.7.2-tounicode";
            Assert.Contains(found, a => a.RuleId == NoValue);
            found = found.Where(a => a.RuleId != NoValue);
        }

        // The embedding findings for these fonts name the appearance too, and are not asked about here.
        Assert.DoesNotContain(found, a => a.Message.Contains(InAppearance, StringComparison.Ordinal)
            || a.Message.Contains("The text is in the appearance of an annotation", StringComparison.Ordinal));
        Assert.DoesNotContain(found, a => a.Message.StartsWith("Rule evaluation failed", StringComparison.Ordinal));
    }

    // ISO 19005-2, 6.2.11.7.2 exempts these collections from the ToUnicode entry. veraPDF is expected
    // to accept each file; not measured yet.
    [Theory]
    [InlineData("GB1", false)]
    [InlineData("CNS1", false)]
    [InlineData("Japan1", false)]
    [InlineData("Japan1", true)]
    [InlineData("Korea1", false)]
    public void ATypeZeroFontOfAnExemptCollectionNeedsNoToUnicode(string ordering, bool inAppearance)
    {
        var file = new HandFile();
        var font = Type0(
            file, "/Identity-H", CidFont(file, "DejaVuSans", Program(file), "/CIDToGIDMap /Identity", ordering: ordering));
        if (inAppearance)
            file.Page(annots: [file.Stamp(font, "AA")]);
        else
            file.Page(font, "AA");
        var bytes = file.ToBytes();
        var rule = Rule("Identity with no ToUnicode");

        Assert.DoesNotContain(Found(bytes, rule.Level), a => a.RuleId == rule.Id);
        Assert.False(VeraPdfFails(bytes, rule));
    }

    // 7.21.6 asks the cmap entries of a font "used for rendering" (D14).
    [Theory]
    [InlineData("appearance in mode 3", false, true)]
    [InlineData("appearance", true, true)]
    [InlineData("mode 3 first, then visible", true, true)]
    [InlineData("page in mode 3", false, true)]
    [InlineData("page in mode 3 and mode 0", true, true)]
    [InlineData("page in mode 3, visible in an appearance", true, true)]
    [InlineData("page in mode 3 with a form", true, true)]
    [InlineData("page, selected and shows nothing", false, true)]
    [InlineData("appearance in mode 3, a page draws a form", false, true)]
    [InlineData("page in mode 3, an appearance draws a form", true, true)]
    [InlineData("page in mode 3, an appearance without resources", true, true)]
    [InlineData("page in mode 3, a square without resources", false, true)]
    [InlineData("page in mode 3, an appearance with an inline image", true, true)]
    [InlineData("page in mode 3, an annotation with a down appearance", true, true)]
    public void ASymbolOnlyCmapIsReportedWhereTheFontIsRendered(string input, bool reported, bool reportedByVeraPdf)
    {
        var file = new HandFile();
        var font = TrueType(file, SymbolOnlyProgram(file), flags: 32, "/WinAnsiEncoding");
        switch (input)
        {
            case "appearance in mode 3":
                file.Page(annots: [file.Stamp(font, "A", mode: 3)]);
                break;
            case "appearance":
                file.Page(annots: [file.Stamp(font, "A")]);
                break;
            case "mode 3 first, then visible":
                file.Page(annots: [file.Stamp(font, "A", mode: 3), file.Stamp(font, "A")]);
                break;
            case "page in mode 3":
                file.PageShowing(font, "3 Tr (A) Tj");
                break;
            case "page in mode 3 and mode 0":
                file.PageShowing(font, "3 Tr (A) Tj 0 Tr (A) Tj");
                break;
            case "page in mode 3, visible in an appearance":
                file.PageShowing(font, "3 Tr (A) Tj", annots: [file.Stamp(font, "A")]);
                break;
            case "page in mode 3 with a form":
                file.PageShowing(font, "3 Tr (A) Tj", form: Square(file, "/Resources << >>"));
                break;
            case "page, selected and shows nothing":
                file.PageShowing(font, "");
                break;
            case "appearance in mode 3, a page draws a form":
                file.Page(annots: [file.Stamp(font, "A", mode: 3)]);
                file.PageShowing(font: null, "", form: Square(file, "/Resources << >>"));
                break;
            case "page in mode 3, an appearance draws a form":
                var logo = Square(file, "/Resources << >>");
                var drawing = file.AddStream(
                    $"/Type /XObject /Subtype /Form /BBox [0 0 90 30] /Resources << /XObject << /X {logo} 0 R >> >>",
                    "/X Do"u8.ToArray());
                file.PageShowing(font, "3 Tr (A) Tj", annots: [file.Annotation(drawing)]);
                break;
            case "page in mode 3, an appearance without resources":
                var text = file.AddStream("/Type /XObject /Subtype /Form /BBox [0 0 90 30]", "BT (A) Tj ET"u8.ToArray());
                file.PageShowing(font, "3 Tr (A) Tj", annots: [file.Annotation(text)]);
                break;
            case "page in mode 3, a square without resources":
                file.PageShowing(font, "3 Tr (A) Tj", annots: [file.Annotation(Square(file, ""))]);
                break;
            case "page in mode 3, an appearance with an inline image":
                var image = file.AddStream(
                    "/Type /XObject /Subtype /Form /BBox [0 0 90 30] /Resources << >>",
                    "BI /W 1 /H 1 /CS /G /BPC 8 ID x EI"u8.ToArray());
                file.PageShowing(font, "3 Tr (A) Tj", annots: [file.Annotation(image)]);
                break;
            default:
                var normal = Square(file, "/Resources << >>");
                var down = file.Add(
                    "<< /Type /Annot /Subtype /Stamp /Rect [10 10 100 40] /F 4 "
                    + $"/AP << /N {normal} 0 R /D {normal} 0 R >> >>");
                file.PageShowing(font, "3 Tr (A) Tj", annots: [down]);
                break;
        }

        var bytes = file.ToBytes();

        Assert.Equal(reported, Found(bytes, PdfConformance.PdfUA1).Any(a => a.RuleId == "ISO14289-1:7.21.6-1"));
        Assert.Equal(
            reportedByVeraPdf,
            VeraPdfFails(bytes, (PdfConformance.PdfUA1, "ISO14289-1:7.21.6-1", "7.21.6", 1)));
    }

    // The operators stand inside the page's text object, after a font is selected.
    [Theory]
    [InlineData("3 Tr (A) Tj ET BI /W 1 /H 1 /CS /G /BPC 8 ID x BT")]
    [InlineData(
        "3 Tr (A) Tj ET BI /W 1 /H 1 /CS /G /BPC 8 ID xEI BT 0 Tr /F 12 Tf (A) Tj ET "
        + "BI /W 1 /H 1 /CS /G /BPC 8 ID x EI BT")]
    [InlineData("3 Tr (A) Tj /Tag <<")]
    [InlineData("3 Tr (A) Tj ET BI /W 1 /H 1 /CS /G /BPC 8 ID x EI BT")]
    [InlineData("3 Tr (A) Tj ID x EI")]
    [InlineData("4294967299 Tr (A) Tj")]
    public void APageFontWhoseUseIsNotReadInFullIsJudged(string operators)
    {
        var file = new HandFile();
        var font = TrueType(file, SymbolOnlyProgram(file), flags: 32, "/WinAnsiEncoding");
        file.PageShowing(font, operators);

        Assert.Single(Found(file.ToBytes(), PdfConformance.PdfUA1), a => a.RuleId == "ISO14289-1:7.21.6-1");
    }

    [Theory]
    [InlineData("pattern")]
    [InlineData("Type 3 font")]
    [InlineData("graphics state with a font")]
    [InlineData("graphics state with a soft mask")]
    public void APageFontIsJudgedWhereTextCanBePaintedElsewhere(string other)
    {
        var file = new HandFile();
        var font = TrueType(file, SymbolOnlyProgram(file), flags: 32, "/WinAnsiEncoding");
        var operators = "3 Tr (A) Tj";
        var fonts = "";
        var resources = "";
        switch (other)
        {
            case "pattern":
                var pattern = file.AddStream(
                    "/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 1 1] /XStep 1 /YStep 1 "
                    + "/Resources << >>",
                    "0 0 1 1 re f"u8.ToArray());
                resources = $"/Pattern << /P {pattern} 0 R >>";
                break;
            case "Type 3 font":
                var glyph = file.AddStream("", "1000 0 d0"u8.ToArray());
                fonts = "/T " + file.Add(
                    "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1000 1000] /FontMatrix [0.001 0 0 0.001 0 0] "
                    + $"/CharProcs << /a {glyph} 0 R >> /Encoding << /Differences [97 /a] >> "
                    + "/FirstChar 97 /LastChar 97 /Widths [1000] >>") + " 0 R";
                operators += " /T 12 Tf";
                break;
            case "graphics state with a font":
                resources = $"/ExtGState << /G << /Font [{font} 0 R 12] >> >>";
                operators += " /G gs";
                break;
            default:
                var group = file.AddStream(
                    "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Group << /S /Transparency /CS /DeviceGray >> "
                    + "/Resources << >>",
                    "0 0 1 1 re f"u8.ToArray());
                resources = $"/ExtGState << /G << /SMask << /S /Luminosity /G {group} 0 R >> >> >>";
                operators += " /G gs";
                break;
        }

        file.PageShowing(font, operators, fonts: fonts, resources: resources);

        Assert.Single(Found(file.ToBytes(), PdfConformance.PdfUA1), a => a.RuleId == "ISO14289-1:7.21.6-1");
    }

    [Theory]
    [InlineData("/G gs", 1)]
    [InlineData("/H gs", 0)]
    public void APageFontIsJudgedWhereAnAppearanceTakesASoftMaskFromThePage(string content, int findings)
    {
        var file = new HandFile();
        var font = TrueType(file, SymbolOnlyProgram(file), flags: 32, "/WinAnsiEncoding");
        var group = file.AddStream(
            "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Group << /S /Transparency /CS /DeviceGray >> "
            + "/Resources << >>",
            "0 0 1 1 re f"u8.ToArray());
        var appearance = file.AddStream(
            "/Type /XObject /Subtype /Form /BBox [0 0 90 30]", Encoding.ASCII.GetBytes(content));
        file.PageShowing(
            font, "3 Tr (A) Tj", annots: [file.Annotation(appearance)],
            resources: $"/ExtGState << /G << /SMask << /S /Luminosity /G {group} 0 R >> >> /H << /CA 1 >> >>");

        Assert.Equal(
            findings,
            Found(file.ToBytes(), PdfConformance.PdfUA1).Count(a => a.RuleId == "ISO14289-1:7.21.6-1"));
    }

    // Two pages show one appearance without /Resources; /G is what each page says it is.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public void ASharedAppearanceIsReadWithTheResourcesOfEachPage(bool secondPageMasks, int findings)
    {
        var file = new HandFile();
        var font = TrueType(file, SymbolOnlyProgram(file), flags: 32, "/WinAnsiEncoding");
        var group = file.AddStream(
            "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Group << /S /Transparency /CS /DeviceGray >> "
            + "/Resources << >>",
            "0 0 1 1 re f"u8.ToArray());
        var appearance = file.AddStream("/Type /XObject /Subtype /Form /BBox [0 0 90 30]", "/G gs"u8.ToArray());
        int[] annots = [file.Annotation(appearance)];
        const string plain = "/ExtGState << /G << /CA 1 >> >>";
        var masked = $"/ExtGState << /G << /SMask << /S /Luminosity /G {group} 0 R >> >> >>";
        file.PageShowing(font, "3 Tr (A) Tj", annots: annots, resources: plain);
        file.PageShowing(font, "3 Tr (A) Tj", annots: annots, resources: secondPageMasks ? masked : plain);

        Assert.Equal(
            findings,
            Found(file.ToBytes(), PdfConformance.PdfUA1).Count(a => a.RuleId == "ISO14289-1:7.21.6-1"));
    }

    // Both states of one appearance take a name from the page; only /H can have a soft mask.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public void TheNamesOfBothStatesOfAnAppearanceAreAskedOfThePage(bool secondPageMasks, int findings)
    {
        var file = new HandFile();
        var font = TrueType(file, SymbolOnlyProgram(file), flags: 32, "/WinAnsiEncoding");
        var group = file.AddStream(
            "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Group << /S /Transparency /CS /DeviceGray >> "
            + "/Resources << >>",
            "0 0 1 1 re f"u8.ToArray());
        var first = file.AddStream("/Type /XObject /Subtype /Form /BBox [0 0 90 30]", "/G gs"u8.ToArray());
        var second = file.AddStream("/Type /XObject /Subtype /Form /BBox [0 0 90 30]", "/H gs"u8.ToArray());
        int[] annots =
        [
            file.Add(
                "<< /Type /Annot /Subtype /Stamp /Rect [0 0 90 30] /F 4 /AS /On "
                + $"/AP << /N << /On {first} 0 R /Off {second} 0 R >> >> >>"),
        ];
        const string plain = "/ExtGState << /G << /CA 1 >> /H << /CA 1 >> >>";
        var masked =
            $"/ExtGState << /G << /CA 1 >> /H << /SMask << /S /Luminosity /G {group} 0 R >> >> >>";
        file.PageShowing(font, "3 Tr (A) Tj", annots: annots, resources: plain);
        file.PageShowing(font, "3 Tr (A) Tj", annots: annots, resources: secondPageMasks ? masked : plain);

        Assert.Equal(
            findings,
            Found(file.ToBytes(), PdfConformance.PdfUA1).Count(a => a.RuleId == "ISO14289-1:7.21.6-1"));
    }

    [Fact]
    public void APageFontIsJudgedWhereAContentStreamIsAnImage()
    {
        var file = new HandFile();
        var font = TrueType(file, SymbolOnlyProgram(file), flags: 32, "/WinAnsiEncoding");
        var text = file.AddStream("", "BT /F 12 Tf 3 Tr (A) Tj ET"u8.ToArray());
        var image = file.AddStream("/Filter /DCTDecode", [0xFF, 0xD8, 0xFF, 0xD9]);
        file.PageWithContents(font, [text, image]);

        Assert.Single(Found(file.ToBytes(), PdfConformance.PdfUA1), a => a.RuleId == "ISO14289-1:7.21.6-1");
    }

    // A form that paints a square.
    private static int Square(HandFile file, string resources) => file.AddStream(
        $"/Type /XObject /Subtype /Form /BBox [0 0 90 30] {resources}", "0 0 10 10 re f"u8.ToArray());

    // Fonts with nothing wrong in them for the nine rules.
    [Theory]
    [InlineData("Type 0", PdfConformance.PdfA2U)]
    [InlineData("Type 0", PdfConformance.PdfUA1)]
    [InlineData("Type 1 subset", PdfConformance.PdfUA1)]
    public void AConformingCompositeOrType1FontGetsNoFinding(string kind, PdfConformance level)
    {
        var file = new HandFile();
        int font;
        if (kind == "Type 0")
        {
            var map = file.AddStream("", Encoding.ASCII.GetBytes(
                "/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CMapName /Adobe-Identity-UCS def "
                + "/CMapType 2 def 1 begincodespacerange <0000> <FFFF> endcodespacerange 1 beginbfchar <4141> "
                + "<0041> endbfchar endcmap CMapName currentdict /CMap defineresource pop end end"));
            var cid = CidFont(file, "DejaVuSans", Program(file), "/CIDToGIDMap /Identity");
            font = file.Add(
                "<< /Type /Font /Subtype /Type0 /BaseFont /DejaVuSans /Encoding /Identity-H "
                + $"/DescendantFonts [{cid} 0 R] /ToUnicode {map} 0 R >>");
        }
        else
        {
            var (bytes, length1, length2, length3) = Type1FontAsset.ToFontFile();
            var program = file.AddStream(
                string.Create(
                    CultureInfo.InvariantCulture, $"/Length1 {length1} /Length2 {length2} /Length3 {length3}"),
                bytes);
            var names = Type1Glyphs.TryEnumerate(bytes, length1)!;
            font = Type1(file, program, string.Concat(names.Select(n => "/" + n)));
        }

        file.Page(annots: [file.Stamp(font, "AA")]);

        Assert.DoesNotContain(Found(file.ToBytes(), level), a => a.Message.Contains(InAppearance, StringComparison.Ordinal));
    }

    // DejaVu with its cmap header cut down to one Microsoft Symbol (3,0) record.
    private static int SymbolOnlyProgram(HandFile file)
    {
        using var asset = typeof(OracleCorpus).Assembly.GetManifestResourceStream("DejaVuSans.ttf")!;
        using var copy = new MemoryStream();
        asset.CopyTo(copy);
        var font = copy.ToArray();
        var tables = (font[4] << 8) | font[5];
        for (var i = 0; i < tables; i++)
        {
            var record = 12 + (i * 16);
            if (Encoding.ASCII.GetString(font, record, 4) != "cmap")
                continue;
            var cmap = (font[record + 8] << 24) | (font[record + 9] << 16) | (font[record + 10] << 8) | font[record + 11];
            byte[] header = [0, 1, 0, 3, 0, 0];
            header.CopyTo(font, cmap + 2);
        }

        return file.AddStream(string.Create(CultureInfo.InvariantCulture, $"/Length1 {font.Length}"), font);
    }

    private const string InAppearance = "The font is used in the appearance of an annotation";

    private static string Suffix(int page, string clause) => string.Create(
        CultureInfo.InvariantCulture,
        $" {InAppearance} on page {page} ({clause}). Change that font, or remove the conformance claim.");

    private static (PdfConformance Level, string Id, string Clause, int Test) Rule(string font) => font switch
    {
        "no Type" => (PdfConformance.PdfA2B, "ISO19005-2:6.2.11.2-type", "6.2.11.2", 1),
        "Identity with no ToUnicode" => (PdfConformance.PdfA2U, "ISO19005-2:6.2.11.7.2-tounicode", "6.2.11.7.2", 1),
        "CIDSystemInfo" => (PdfConformance.PdfUA1, "ISO14289-1:7.21.3.1-1", "7.21.3.1", 1),
        "CMap name" => (PdfConformance.PdfUA1, "ISO14289-1:7.21.3.3-1", "7.21.3.3", 1),
        "no CIDToGIDMap" => (PdfConformance.PdfUA1, "ISO14289-1:7.21.3.2-1", "7.21.3.2", 1),
        "CIDSet" => (PdfConformance.PdfUA1, "ISO14289-1:7.21.4.2-2", "7.21.4.2", 2),
        "CharSet" => (PdfConformance.PdfUA1, "ISO14289-1:7.21.4.2-1", "7.21.4.2", 1),
        "MacExpertEncoding" => (PdfConformance.PdfUA1, "ISO14289-1:7.21.6-2", "7.21.6", 2),
        _ => (PdfConformance.PdfUA1, "ISO14289-1:7.21.6-3", "7.21.6", 3),
    };

    private static byte[] Built(string font, Action<HandFile, int> place)
    {
        var file = new HandFile();
        place(file, Built(file, font));
        return file.ToBytes();
    }

    // Adds the font that breaks one rule and gives its object number.
    private static int Built(HandFile file, string font)
    {
        switch (font)
        {
            case "no Type":
                return file.Add("<< /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
            case "Identity with no ToUnicode":
                return Type0(file, "/Identity-H", CidFont(file, "DejaVuSans", Program(file), "/CIDToGIDMap /Identity"));
            case "CIDSystemInfo":
                var map = file.AddStream(
                    "/Type /CMap /CMapName /Foo-H "
                    + "/CIDSystemInfo << /Registry (Adobe) /Ordering (Japan1) /Supplement 0 >>",
                    Encoding.ASCII.GetBytes(
                        "/CIDInit /ProcSet findresource begin 12 dict begin begincmap "
                        + "/CIDSystemInfo 3 dict dup begin /Registry (Adobe) def /Ordering (Japan1) def "
                        + "/Supplement 0 def end def /CMapName /Foo-H def /WMode 0 def "
                        + "1 begincodespacerange <0000> <FFFF> endcodespacerange "
                        + "1 begincidrange <0000> <FFFF> 0 endcidrange endcmap "
                        + "CMapName currentdict /CMap defineresource pop end end"));
                return Type0(file, $"{map} 0 R", CidFont(file, "DejaVuSans", Program(file), "/CIDToGIDMap /Identity"));
            case "CMap name":
                return Type0(file, "/Foo-H", CidFont(file, "DejaVuSans", Program(file), "/CIDToGIDMap /Identity"));
            case "no CIDToGIDMap":
                return Type0(file, "/Identity-H", CidFont(file, "DejaVuSans", Program(file), ""));
            case "CIDSet":
                var set = file.AddStream("", [0x80]);
                return Type0(
                    file,
                    "/Identity-H",
                    CidFont(file, "AAAAAA+DejaVuSans", Program(file), "/CIDToGIDMap /Identity", $"/CIDSet {set} 0 R"));
            case "CharSet":
                var (bytes, length1, length2, length3) = Type1FontAsset.ToFontFile();
                var program = file.AddStream(
                    string.Create(
                        CultureInfo.InvariantCulture, $"/Length1 {length1} /Length2 {length2} /Length3 {length3}"),
                    bytes);
                var names = Type1Glyphs.TryEnumerate(bytes, length1)!.Where(n => n != "u1047F");
                return Type1(file, program, string.Concat(names.Select(n => "/" + n)));
            case "MacExpertEncoding":
                return TrueType(file, Program(file), flags: 32, "/MacExpertEncoding");
            default:
                return TrueType(file, Program(file), flags: 4, "/WinAnsiEncoding");
        }
    }

    internal static int Program(HandFile file)
    {
        using var asset = typeof(OracleCorpus).Assembly.GetManifestResourceStream("DejaVuSans.ttf")!;
        using var program = new MemoryStream();
        asset.CopyTo(program);
        return file.AddStream(
            string.Create(CultureInfo.InvariantCulture, $"/Length1 {program.Length}"), program.ToArray());
    }

    private static int Descriptor(HandFile file, string name, int flags, string entries) => file.Add(
        string.Create(
            CultureInfo.InvariantCulture,
            $"<< /Type /FontDescriptor /FontName /{name} /Flags {flags} /FontBBox [-1021 -463 1793 1232] ")
        + $"/ItalicAngle 0 /Ascent 928 /Descent -236 /CapHeight 928 /StemV 80 {entries} >>");

    internal static int TrueType(HandFile file, int program, int flags, string encoding)
    {
        var descriptor = Descriptor(file, "DejaVuSans", flags, $"/FontFile2 {program} 0 R");
        return file.Add(
            $"<< /Type /Font /Subtype /TrueType /BaseFont /DejaVuSans /Encoding {encoding} "
            + $"/FirstChar 65 /LastChar 65 /Widths [684] /FontDescriptor {descriptor} 0 R >>");
    }

    private static int Type1(HandFile file, int program, string charSet)
    {
        var descriptor = Descriptor(
            file, "AAAAAA+NotoSansShavian", 4, $"/CharSet ({charSet}) /FontFile {program} 0 R");
        return file.Add(
            "<< /Type /Font /Subtype /Type1 /BaseFont /AAAAAA+NotoSansShavian "
            + $"/FirstChar 65 /LastChar 65 /Widths [0] /FontDescriptor {descriptor} 0 R >>");
    }

    internal static int CidFont(
        HandFile file, string name, int program, string entries, string descriptorEntries = "",
        string ordering = "Identity")
    {
        var descriptor = Descriptor(file, name, 4, $"/FontFile2 {program} 0 R {descriptorEntries}");
        return file.Add(
            $"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /{name} "
            + $"/CIDSystemInfo << /Registry (Adobe) /Ordering ({ordering}) /Supplement 0 >> "
            + $"/FontDescriptor {descriptor} 0 R {entries} >>");
    }

    internal static int Type0(HandFile file, string encoding, int cidFont) => file.Add(
        $"<< /Type /Font /Subtype /Type0 /BaseFont /DejaVuSans /Encoding {encoding} "
        + $"/DescendantFonts [{cidFont} 0 R] >>");

    private static byte[] Saved(string field, KernelConformance claim)
    {
        using var d = new PdfDocument { Tagged = true, Language = "en-US", Conformance = claim };
        d.Info.Title = "Field fonts";
        var page = d.AddPage();
        var box = new PdfRectangle(100, 600, 300, 620);
        var options = new FormFieldOptions { Description = "Name" };
        string[] exports = [];
        switch (field)
        {
            case "text":
                d.AddTextField(page, "f", box, "v", options);
                break;
            case "multiline text":
                d.AddTextField(
                    page, "f", box, "v\nw", new FormFieldOptions { Description = "Name", Multiline = true });
                break;
            case "empty text":
                d.AddTextField(page, "f", box, "", options);
                break;
            case "check box on":
                d.AddCheckBox(page, "f", box, checkedState: true, options: options);
                break;
            case "check box off":
                d.AddCheckBox(page, "f", box, options: options);
                break;
            case "radio group":
                exports = ["a", "b"];
                d.AddRadioButtonGroup(
                    "f",
                    [new RadioOption(page, box, "a"), new RadioOption(page, new(100, 540, 300, 560), "b")],
                    "a",
                    options);
                break;
            case "combo box":
                d.AddChoiceField(page, "f", box, ["a", "b"], "a", fieldOptions: options);
                break;
            case "list box":
                d.AddChoiceField(page, "f", box, ["a", "b"], "a", combo: false, fieldOptions: options);
                break;
            default:
                d.AddPushButton(page, "f", box, "Go", options);
                break;
        }

        if (exports.Length == 0)
        {
            var form = new PdfStructElem("Form");
            form.AddFormFieldReference("f");
            d.RegisterStructElem(form);
        }

        foreach (var export in exports)
        {
            var form = new PdfStructElem("Form");
            form.AddFormFieldReference("f", export);
            d.RegisterStructElem(form);
        }

        using var ms = new MemoryStream();
        d.Save(ms);
        return ms.ToArray();
    }

    internal static List<PreflightAssertion> Found(byte[] bytes, PdfConformance level)
        => [.. PdfPreflight.Validate(bytes, level).Assertions];

    internal static bool VeraPdfFails(byte[] bytes, (PdfConformance Level, string Id, string Clause, int Test) rule)
    {
        var (profile, name) = rule.Level switch
        {
            PdfConformance.PdfA2B => ("2b", "PDF/A-2b validation profile"),
            PdfConformance.PdfA2U => ("2u", "PDF/A-2u validation profile"),
            _ => ("ua1", "PDF/UA-1 validation profile"),
        };

        VeraPdf.EnsureAvailable();
        // veraPDF's CLI shim on CI mounts /tmp into its container, so the file must be there.
        var dir = !OperatingSystem.IsWindows() && Directory.Exists("/tmp") ? "/tmp" : Path.GetTempPath();
        var path = Path.Combine(dir, $"vellum-oracle-952-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, bytes);
        try
        {
            var report = VeraPdf.Report(path, profile);
            Assert.Contains($"profileName=\"{name}\"", report, StringComparison.Ordinal);
            return report.Contains(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"clause=\"{rule.Clause}\" testNumber=\"{rule.Test}\" status=\"failed\""),
                StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
