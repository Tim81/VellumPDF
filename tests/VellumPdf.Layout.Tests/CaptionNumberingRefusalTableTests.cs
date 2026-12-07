// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The refusal table of <see cref="CaptionNumbering"/> (#301), one row per source and defect. The
/// accessor rows are checked by <see cref="TheAccessorsRefuse"/>, the rows the save makes by
/// <see cref="TheSaveRefusesBeforeAnyLayout_orSavesAsItDidWithoutNumbering"/>. The expected outcome of
/// a row is the table's wording written out in <see cref="Rows"/>, never read from the code under
/// test. A row marked <see cref="When.Before"/> is raised before any layout, so the document saves
/// once the numbering is removed; <see cref="When.After"/> is raised after it started and the
/// document cannot be saved again; <see cref="When.Saves"/> saves.
/// </summary>
public sealed class CaptionNumberingRefusalTableTests
{
    private enum When { Before, After, Saves }

    private static readonly TextStyle Plain = Courier10;

    private static CaptionNumbering All() => new()
    {
        Figures = new CaptionCounter { Label = "Fig", Suffix = ":" },
        Tables = new CaptionCounter { Label = "Tab", Suffix = ":" },
        Lists = new CaptionCounter { Label = "Lst", Suffix = ":" },
    };

    private static Document New(CaptionNumbering? numbering = null, PdfConformance claim = PdfConformance.None)
    {
        var doc = claim == PdfConformance.None ? Doc() : FontReportSupport.NewDocument(claim);
        if (claim != PdfConformance.None)
        {
            doc.PageSize = new PdfRectangle(0, 0, 300, 300);
            doc.Margins = new EdgeInsets(20);
        }

        doc.Timestamp = new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
        doc.DocumentId = new byte[16];
        doc.CaptionNumbering = numbering ?? All();
        return doc;
    }

    private static TableElement Tbl(Caption? caption, CaptionPlacement placement = CaptionPlacement.Before, int rows = 3) =>
        CaptionSupport.Table(rows, caption, placement);

    private static TextStyle Bad(string kind) => kind switch
    {
        "size" => new TextStyle { Font = Standard14.Helvetica, FontSize = double.NaN },
        "colour" => new TextStyle { Font = Standard14.Helvetica, FontSize = 12, Color = new ColorRgb(double.NaN, 0, 0) },
        "font" => new TextStyle { Font = (Standard14)99, FontSize = 12 },
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    // A caption whose first run draws no text and has the style that cannot be drawn in.
    private static Caption BadFirst(string kind) => new([new TextRun("", Bad(kind)), new TextRun("Cap", Plain)]);

    private static Caption Good(string text = "Cap") => new(text, Plain);

    private static AnchoredBlock Block(bool artifact, LayoutImage image) =>
        new AnchoredBlock(150) { IsArtifact = artifact, Position = AnchorPosition.TopLeft, RelativeTo = AnchorFrame.Page }.Add(image);

    private static LayoutImage Pic(Caption? caption) => Image(10, 10, caption, width: 40);

    private sealed class Wrapper(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    private static EmbeddedFontHandle Foreign()
    {
        using var other = new Document();
        return other.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
    }

    private sealed record Row(string Id, Func<Document> Make, When Outcome, params string[] Message)
    {
        /// <summary>Whether the document saves once its numbering is taken off.</summary>
        internal bool SavesWithoutNumbering { get; init; } = true;
    }

    private static readonly Row[] Rows = BuildRows();

    private static Row[] BuildRows()
    {
        var rows = new List<Row>();

        // A Roman count above 3999 is refused naming the element; 3999 itself saves.
        rows.Add(new("roman-4000", () =>
        {
            var doc = New(new CaptionNumbering { Figures = new CaptionCounter { Format = NumberingFormat.UpperRoman, Start = 3999 } });
            doc.Add(Pic(Good("one")));
            doc.Add(Pic(Good("two")));
            return doc;
        }, When.Before, "Image 1 (caption)", "4000", "Roman numeral"));
        rows.Add(new("roman-3999", () =>
        {
            var doc = New(new CaptionNumbering { Figures = new CaptionCounter { Format = NumberingFormat.LowerRoman, Start = 3999 } });
            doc.Add(Pic(Good("one")));
            return doc;
        }, When.Saves));

        // A counted caption whose first run has no style; a caption that is not counted saves.
        foreach (var kind in new[] { "image", "table", "list" })
        {
            var at = kind switch { "image" => "Image 0 (caption)", "table" => "Table 0 (caption)", _ => "List 0 (caption)" };
            Document Build(bool numbered, bool counter, bool on)
            {
                var caption = new Caption([new TextRun("", null!), new TextRun("Cap", Plain)]) { Numbered = numbered };
                var numbering = new CaptionNumbering
                {
                    Figures = counter || kind != "image" ? new CaptionCounter() : null,
                    Tables = counter || kind != "table" ? new CaptionCounter() : null,
                    Lists = counter || kind != "list" ? new CaptionCounter() : null,
                };
                var doc = New(numbering);
                if (!on) doc.CaptionNumbering = null;
                switch (kind)
                {
                    case "image": doc.Add(Pic(caption)); break;
                    case "table": doc.Add(Tbl(caption)); break;
                    default: doc.Add(List(2, caption)); break;
                }

                return doc;
            }

            rows.Add(new($"null-style-{kind}", () => Build(true, true, true), When.Before, at, "no style"));
            rows.Add(new($"null-style-{kind}-numbered-false", () => Build(false, true, true), When.Saves));
            rows.Add(new($"null-style-{kind}-counter-null", () => Build(true, false, true), When.Saves));
            rows.Add(new($"null-style-{kind}-numbering-off", () => Build(true, true, false), When.Saves));
        }

        // The style the number is drawn in, refused before layout for a counted caption.
        foreach (var (kind, cause) in new[] { ("size", "a font size of NaN"), ("colour", "a text colour whose red channel is NaN"), ("font", "the undefined Standard-14 value 99") })
        {
            rows.Add(new($"style-{kind}", () => { var doc = New(); doc.Add(Pic(BadFirst(kind))); return doc; }, When.Before, "Image 0 (caption)", cause));
            rows.Add(new($"style-{kind}-table", () => { var doc = New(); doc.Add(Tbl(BadFirst(kind))); return doc; }, When.Before, "Table 0 (caption)", cause));
            rows.Add(new($"style-{kind}-numbered-false", () =>
            {
                var doc = New();
                doc.Add(Pic(new Caption([new TextRun("", Bad(kind)), new TextRun("Cap", Plain)]) { Numbered = false }));
                return doc;
            }, When.Saves));
        }

        rows.Add(new("style-foreign-font", () =>
        {
            var doc = New();
            doc.Add(Pic(new Caption([new TextRun("", new TextStyle { FontRef = Foreign(), FontSize = 12 }), new TextRun("Cap", Plain)])));
            return doc;
        }, When.Before, "Image 0 (caption)", "different document"));

        // One counted Caption reached from two elements, or drawn by two placements.
        const string Shared = "one number in two places";
        rows.Add(new("shared-image-table", () =>
        {
            var doc = New(); var c = Good(); doc.Add(Pic(c)); doc.Add(Tbl(c)); return doc;
        }, When.Before, Shared, "Image 0 (caption)", "Table 1 (caption)"));
        rows.Add(new("shared-two-tables", () =>
        {
            var doc = New(); var c = Good(); doc.Add(Tbl(c)); doc.Add(Tbl(c)); return doc;
        }, When.Before, Shared, "Table 0 (caption)", "Table 1 (caption)"));
        rows.Add(new("shared-table-list", () =>
        {
            var doc = New(); var c = Good(); doc.Add(Tbl(c)); doc.Add(List(2, c)); return doc;
        }, When.Before, Shared, "Table 0 (caption)", "List 1 (caption)"));
        rows.Add(new("shared-flow-image-artifact-block-image", () =>
        {
            var doc = New(); var c = Good(); doc.Add(Pic(c)); doc.Add(Block(true, Pic(c))); return doc;
        }, When.Before, Shared, "Image 0 (caption)", "AnchoredBlock 1"));
        rows.Add(new("shared-with-an-element-whose-counter-is-null", () =>
        {
            var doc = New(new CaptionNumbering { Figures = new CaptionCounter() }); var c = Good(); doc.Add(Pic(c)); doc.Add(Tbl(c)); return doc;
        }, When.Before, Shared, "Image 0 (caption)", "Table 1 (caption)"));
        rows.Add(new("shared-table-added-twice", () =>
        {
            var doc = New(); var t = Tbl(Good()); doc.Add(t); doc.Add(t); return doc;
        }, When.Before, Shared, "Table 0 (caption)", "Table 1 (caption)"));
        rows.Add(new("shared-image-added-twice", () =>
        {
            var doc = New(); var i = Pic(Good()); doc.Add(i); doc.Add(i); return doc;
        }, When.Before, Shared, "Image 0 (caption)", "Image 1 (caption)"));
        rows.Add(new("shared-image-flow-and-block", () =>
        {
            var doc = New(); var i = Pic(Good()); doc.Add(i); doc.Add(Block(false, i)); return doc;
        }, When.Before, Shared, "Image 0 (caption)", "AnchoredBlock 1"));
        rows.Add(new("shared-block-added-twice", () =>
        {
            var doc = New(); var b = Block(false, Pic(Good())); doc.Add(b); doc.Add(b); return doc;
        }, When.Before, Shared, "AnchoredBlock 0", "AnchoredBlock 1"));
        rows.Add(new("shared-image-twice-in-one-block", () =>
        {
            var doc = New(); var i = Pic(Good()); doc.Add(new AnchoredBlock(150) { Position = AnchorPosition.TopLeft, RelativeTo = AnchorFrame.Page }.Add(i).Add(i)); return doc;
        }, When.Before, Shared, "AnchoredBlock 0 (item 0)", "AnchoredBlock 0 (item 1)"));
        rows.Add(new("shared-image-flow-and-image-renderer", () =>
        {
            var doc = New(); var i = Pic(Good()); doc.Add(i); doc.Add(new LayoutImageRenderer(i)); return doc;
        }, When.Before, Shared, "Image 0 (caption)", "Image 1 (caption)"));
        rows.Add(new("shared-both-pieces-draw-a-caption-after", () =>
        {
            var doc = New(); var t = Tbl(Good(), CaptionPlacement.After, 6); doc.Add(new TableRenderer(t)); doc.Add(new TableRenderer(t, 2)); return doc;
        }, When.Before, Shared, "Table 0 (caption)", "Table 1 (caption)"));

        // Not refused: nothing is counted, or the placements of one element draw the caption once.
        rows.Add(new("not-shared-numbered-false", () =>
        {
            var doc = New(); var c = new Caption("Cap", Plain) { Numbered = false }; doc.Add(Pic(c)); doc.Add(Tbl(c)); return doc;
        }, When.Saves));
        rows.Add(new("not-shared-counters-null", () =>
        {
            var doc = New(new CaptionNumbering()); var c = Good(); doc.Add(Pic(c)); doc.Add(Tbl(c)); return doc;
        }, When.Saves));
        rows.Add(new("not-shared-numbering-off", () =>
        {
            var doc = New(); doc.CaptionNumbering = null; var c = Good(); doc.Add(Pic(c)); doc.Add(Tbl(c)); return doc;
        }, When.Saves));
        rows.Add(new("not-shared-table-pieces-by-hand-caption-before", () =>
        {
            var doc = New(); var t = Tbl(Good(), CaptionPlacement.Before, 6); doc.Add(new TableRenderer(t)); doc.Add(new TableRenderer(t, 3)); return doc;
        }, When.Saves));
        rows.Add(new("not-shared-list-pieces-by-hand", () =>
        {
            var doc = New(); var l = List(6, Good()); doc.Add(new ListRenderer(l)); doc.Add(new ListRenderer(l, 2)); return doc;
        }, When.Saves));
        rows.Add(new("not-shared-artifact-block-added-twice", () =>
        {
            var doc = New(); var b = Block(true, Pic(Good())); doc.Add(b); doc.Add(b); return doc;
        }, When.Saves));

        // A character of the number's text that the fallback chain of its style cannot draw.
        foreach (var (id, font, claim, strict, outcome) in new (string, string, PdfConformance, bool, When)[]
        {
            ("chain-lacks-pdfa", "lacks", PdfConformance.PdfA2b, false, When.Before),
            ("chain-lacks-no-claim", "lacks", PdfConformance.None, false, When.Saves),
            ("chain-lacks-no-claim-strict", "lacks", PdfConformance.None, true, When.After),
            ("chain-covers-pdfa", "covers", PdfConformance.PdfA2b, false, When.Saves),
            ("chain-on-standard-14-pdfa", "std14", PdfConformance.PdfA2b, false, When.Before),
        })
        {
            rows.Add(new(id, () =>
            {
                var doc = New(new CaptionNumbering { Figures = new CaptionCounter { Label = "☃" } }, claim);
                doc.StrictDiagnostics = strict;
                var sans = doc.UseTrueTypeFont(File.ReadAllBytes(Path.Combine(FontReportSupport.FontsDir, "LiberationSans-Regular.ttf")));
                var style = font switch
                {
                    "lacks" => new TextStyle { FontRef = sans, FontSize = 12, FallbackFonts = [sans] },
                    "covers" => new TextStyle { FontRef = sans, FontSize = 12, FallbackFonts = [doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes)] },
                    _ => new TextStyle { Font = Standard14.Helvetica, FontSize = 12, FallbackFonts = [doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes)] },
                };
                doc.Add(Pic(new Caption("Cap", style)));
                return doc;
            }, outcome)
            { SavesWithoutNumbering = id != "chain-on-standard-14-pdfa" });
        }

        // A chapter level needs heading numbering, whether or not a caption is counted.
        const string NeedsHeadingNumbering = "ChapterLevel";
        foreach (var kind in new[] { "figures", "tables", "lists" })
        {
            CaptionNumbering Only(int level)
            {
                var counter = new CaptionCounter { ChapterLevel = level };
                return new CaptionNumbering
                {
                    Figures = kind == "figures" ? counter : null,
                    Tables = kind == "tables" ? counter : null,
                    Lists = kind == "lists" ? counter : null,
                };
            }

            rows.Add(new($"chapter-level-no-heading-numbering-{kind}-nothing-counted", () =>
            {
                var doc = New(Only(0)); doc.Add(new Paragraph("text", Plain)); return doc;
            }, When.Before, NeedsHeadingNumbering, "HeadingNumbering", kind));
            rows.Add(new($"chapter-level-no-heading-numbering-{kind}-counted", () =>
            {
                var doc = New(Only(5));
                switch (kind)
                {
                    case "figures": doc.Add(Pic(Good())); break;
                    case "tables": doc.Add(Tbl(Good())); break;
                    default: doc.Add(List(2, Good())); break;
                }

                return doc;
            }, When.Before, NeedsHeadingNumbering, "HeadingNumbering", kind));
            rows.Add(new($"chapter-level-with-heading-numbering-{kind}", () =>
            {
                var doc = New(Only(2)); doc.HeadingNumbering = new HeadingNumbering(); doc.Add(new Heading("H", Plain)); return doc;
            }, When.Saves));
        }

        // The refusal reads the first counter that sets one, so a document with one counter that does and
        // another that does not is refused as well.
        rows.Add(new("chapter-level-no-heading-numbering-one-of-three", () =>
        {
            var doc = New(new CaptionNumbering { Figures = new CaptionCounter(), Tables = new CaptionCounter { ChapterLevel = 1 }, Lists = new CaptionCounter() });
            doc.Add(new Paragraph("text", Plain));
            return doc;
        }, When.Before, NeedsHeadingNumbering, "HeadingNumbering", "tables"));
        rows.Add(new("chapter-level-null-no-heading-numbering", () =>
        {
            var doc = New(new CaptionNumbering { Figures = new CaptionCounter { ChapterLevel = null } }); doc.Add(Pic(Good())); return doc;
        }, When.Saves));

        return [.. rows];
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(6)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void ChapterLevelRefusesALevelOutsideZeroToFive(int level) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new CaptionCounter { ChapterLevel = level });

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(5)]
    public void ChapterLevelKeepsALevelFromZeroToFive(int level) =>
        Assert.Equal(level, new CaptionCounter { ChapterLevel = level }.ChapterLevel);

    [Fact]
    public void ChapterLevelAndChapterSeparatorKeepTheirDefaults()
    {
        var counter = new CaptionCounter();
        Assert.Null(counter.ChapterLevel);
        Assert.Equal(".", counter.ChapterSeparator);
    }

    public static TheoryData<string> RowIds() => [.. Rows.Select(r => r.Id)];

    // What a document does on its first save, as one comparable string.
    private static string Outcome(Func<Document> make)
    {
        using var doc = make();
        try
        {
            return "saved:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Save(doc)));
        }
        catch (Exception e)
        {
            return e.GetType().Name + ":" + e.Message;
        }
    }

    [Theory]
    [MemberData(nameof(RowIds))]
    public void TheSaveRefusesBeforeAnyLayout_orSavesAsItDidWithoutNumbering(string id)
    {
        var row = Rows.Single(r => r.Id == id);
        using var doc = row.Make();
        switch (row.Outcome)
        {
            case When.Saves:
                Assert.NotEmpty(Save(doc));
                break;

            case When.Before:
                var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
                foreach (var text in row.Message) Assert.Contains(text, ex.Message, StringComparison.Ordinal);

                // Raised before the layout started: the retry repeats the message, never the one of a
                // document that cannot be saved again, and the document saves once the numbering is
                // taken off, unless the same refusal is made for a direct run of that style.
                Assert.Equal(ex.Message, Assert.Throws<InvalidOperationException>(() => Save(doc)).Message);
                doc.CaptionNumbering = null;
                if (row.SavesWithoutNumbering) Assert.NotEmpty(Save(doc));
                break;

            default:
                Assert.Throws<InvalidOperationException>(() => Save(doc));
                Assert.Contains("cannot be saved again", Assert.Throws<InvalidOperationException>(() => Save(doc)).Message, StringComparison.Ordinal);
                break;
        }
    }

    // A caption that is not counted is checked where it is without numbering, and that is after the
    // layout started, or not at all: the same document without numbering does what it does with it.
    [Theory]
    [InlineData("size")]
    [InlineData("colour")]
    [InlineData("font")]
    public void ACaptionThatIsNotCounted_isCheckedAsItIsWithoutNumbering(string kind)
    {
        Document Build(bool numberingOn, bool numbered, bool counter)
        {
            var doc = New(new CaptionNumbering { Figures = counter ? new CaptionCounter() : null });
            if (!numberingOn) doc.CaptionNumbering = null;
            doc.Add(Pic(new Caption([new TextRun("", Bad(kind)), new TextRun("Cap", Plain)]) { Numbered = numbered }));
            return doc;
        }

        var without = Outcome(() => Build(false, true, true));
        Assert.Equal(without, Outcome(() => Build(true, false, true)));
        Assert.Equal(without, Outcome(() => Build(true, true, false)));
    }

    [Theory]
    [InlineData("Label")]
    [InlineData("LabelSeparator")]
    [InlineData("Suffix")]
    [InlineData("TextSeparator")]
    [InlineData("ChapterSeparator")]
    public void TheAccessorsRefuse(string property)
    {
        Assert.Throws<ArgumentNullException>(() => Set(property, null!));
        Assert.Throws<ArgumentException>(() => Set(property, "a\uD800b"));
        Assert.Throws<ArgumentException>(() => Set(property, "\uDC00"));
        Assert.Equal("😀", Set(property, "😀"));
    }

    public static TheoryData<string, char, bool> ControlCases()
    {
        var data = new TheoryData<string, char, bool>();
        foreach (var property in new[] { "Label", "LabelSeparator", "Suffix", "TextSeparator", "ChapterSeparator" })
            foreach (var c in new[] { '\u0000', '\u0009', '\u000A', '\u001F', '\u007F', '\u0085', '\u009F' })
                foreach (var middle in new[] { false, true })
                    data.Add(property, c, middle);
        return data;
    }

    [Theory]
    [MemberData(nameof(ControlCases))]
    public void TheAccessorsRefuseAControlCharacter(string property, char c, bool middle)
    {
        var value = middle ? "ab" + c + "d" : c + "ab";
        var index = middle ? 2 : 0;
        var ex = Assert.Throws<ArgumentException>(() => Set(property, value));
        Assert.Equal("value", ex.ParamName);
        Assert.Contains($"U+{(int)c:X4} at index {index}", ex.Message);
    }

    [Theory]
    [InlineData("Label")]
    [InlineData("LabelSeparator")]
    [InlineData("Suffix")]
    [InlineData("TextSeparator")]
    [InlineData("ChapterSeparator")]
    public void TheAccessorsKeepWhatIsNotAControlCharacter(string property)
    {
        foreach (var value in new[] { " ", "~", " ", "¡", " ", "a😀b", "" })
            Assert.Equal(value, Set(property, value));
    }

    [Theory]
    [InlineData("Label")]
    [InlineData("LabelSeparator")]
    [InlineData("Suffix")]
    [InlineData("TextSeparator")]
    [InlineData("ChapterSeparator")]
    public void TheSurrogateRefusalKeepsItsMessageAndComesFirst(string property)
    {
        var ex = Assert.Throws<ArgumentException>(() => Set(property, "a\uD800b"));
        Assert.Equal("The text holds an unpaired surrogate, U+D800 at index 1. (Parameter 'value')", ex.Message);
        // A control character before the surrogate does not change which refusal is raised.
        var both = Assert.Throws<ArgumentException>(() => Set(property, "\t\uD800"));
        Assert.Contains("unpaired surrogate", both.Message);
        Assert.Throws<ArgumentNullException>(() => Set(property, null!));
    }

    private static string Set(string property, string value)
    {
        var counter = property switch
        {
            "Label" => new CaptionCounter { Label = value },
            "LabelSeparator" => new CaptionCounter { LabelSeparator = value },
            "Suffix" => new CaptionCounter { Suffix = value },
            "TextSeparator" => new CaptionCounter { TextSeparator = value },
            _ => new CaptionCounter { ChapterSeparator = value },
        };
        return property switch
        {
            "Label" => counter.Label,
            "LabelSeparator" => counter.LabelSeparator,
            "Suffix" => counter.Suffix,
            "TextSeparator" => counter.TextSeparator,
            _ => counter.ChapterSeparator,
        };
    }

    [Fact]
    public void TheFormatAndTheStartAreRefusedOutOfRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CaptionCounter { Format = (NumberingFormat)99 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new CaptionCounter { Format = (NumberingFormat)(-1) });
        Assert.Throws<ArgumentOutOfRangeException>(() => new CaptionCounter { Start = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new CaptionCounter { Start = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new CaptionCounter { Start = int.MinValue });
        Assert.Equal(1, new CaptionCounter().Start);
        Assert.Equal(int.MaxValue, new CaptionCounter { Start = int.MaxValue }.Start);
        foreach (var format in Enum.GetValues<NumberingFormat>())
            Assert.Equal(format, new CaptionCounter { Format = format }.Format);
    }

    [Fact]
    public void TheDefaultsWriteNoLibraryText()
    {
        var counter = new CaptionCounter();
        Assert.Equal("", counter.Label);
        Assert.Equal(" ", counter.LabelSeparator);
        Assert.Equal("", counter.Suffix);
        Assert.Equal(" ", counter.TextSeparator);
        Assert.Equal(NumberingFormat.Decimal, counter.Format);
        Assert.True(new Caption("x").Numbered);
        Assert.Null(new CaptionNumbering().Figures);
        Assert.Null(new CaptionNumbering().Tables);
        Assert.Null(new CaptionNumbering().Lists);
        Assert.Null(new Document().CaptionNumbering);
    }

    // A renderer of the caller's that wraps one of the library's: the save does not see the wrapped
    // element. Its caption is drawn with the number the same Caption gets where it is counted, and
    // nothing is refused. This is documented as not to be relied on; the test only keeps the
    // statement of the documentation true.
    [Fact]
    public void AWrapper_drawsTheNumberItsElementIsGivenElsewhere_andNothingIsRefused()
    {
        using var doc = New();
        var table = Tbl(Good("wrapped"));
        doc.Add(table);
        doc.Add(new Wrapper(new TableRenderer(table)));
        var content = string.Concat(PageContents(Save(doc)));
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(content, @"\(Tab 1: wrapped\) Tj").Count);
    }

    [Fact]
    public void AWrapper_ofAnElementCountedNowhere_drawsNoNumber()
    {
        using var doc = New(new CaptionNumbering());
        doc.Add(new Wrapper(new TableRenderer(Tbl(Good("wrapped")))));
        var content = string.Concat(PageContents(Save(doc)));
        Assert.Contains("(wrapped) Tj", content, StringComparison.Ordinal);
        Assert.DoesNotContain("Tab", content, StringComparison.Ordinal);
    }

    // The numbers follow the order the elements were added, not the pages: a block drawn at the top
    // of the first page keeps its place in that order.
    [Fact]
    public void ABlockKeepsItsPlaceInTheOrderTheElementsWereAdded_notThePageOrder()
    {
        using var doc = New();
        doc.Add(Pic(Good("first")));
        doc.Add(Block(false, Pic(Good("second"))));
        var text = string.Concat(PageContents(Save(doc)));
        Assert.Contains("(Fig 1: first) Tj", text, StringComparison.Ordinal);
        Assert.Contains("(Fig 2: second) Tj", text, StringComparison.Ordinal);
    }

    // The label is drawn as written, whatever the document's language; a caption has none of its own.
    [Fact]
    public void TheLabelIsDrawnAsWritten_whateverTheDocumentsLanguage()
    {
        using var doc = New(new CaptionNumbering { Figures = new CaptionCounter { Label = "Figure", Suffix = "." } });
        doc.Language = "nl-NL";
        doc.Add(Pic(Good("tekst")));
        Assert.Contains("(Figure 1. tekst) Tj", string.Concat(PageContents(Save(doc))), StringComparison.Ordinal);
    }

    // A label with a pair of surrogates and a suffix with a tab are text like any run's.
    [Fact]
    public void ASurrogatePairInTheLabelIsDrawn_andAnEmptyLabelWritesNoSeparator()
    {
        using var doc = New(new CaptionNumbering
        {
            Figures = new CaptionCounter { Label = "😀", LabelSeparator = "###" },
            Tables = new CaptionCounter { LabelSeparator = "###" },
        });
        doc.Add(Pic(Good("pic")));
        doc.Add(Tbl(Good("tbl")));
        var text = string.Concat(PageContents(Save(doc)));
        Assert.Contains("###1 pic) Tj", text, StringComparison.Ordinal);
        Assert.Contains("(1 tbl) Tj", text, StringComparison.Ordinal);
    }

    // Nothing is stored in an element: the caption and the image two documents share are numbered
    // afresh by each, so a second document counts from the start and writes the same bytes.
    [Fact]
    public void ElementsTwoDocumentsShare_areNumberedAfreshByEach()
    {
        var picture = Pic(Good("pic"));
        var other = Pic(Good("again"));
        byte[] Build()
        {
            using var doc = New();
            doc.Add(picture);
            doc.Add(other);
            return Save(doc);
        }

        var first = Build();
        Assert.Equal(first, Build());
        var text = string.Concat(PageContents(first));
        Assert.Contains("(Fig 1: pic) Tj", text, StringComparison.Ordinal);
        Assert.Contains("(Fig 2: again) Tj", text, StringComparison.Ordinal);
    }

    // The runs of a counted caption are read with the paragraph that holds the number as their owner,
    // and under the indices the caller wrote: an anchor on one is registered and can be linked to,
    // and a message names the run as the caller counts it, not one further for the number.
    [Fact]
    public void AnAnchorOnARunOfACountedCaption_isRegisteredAndLinkable()
    {
        using var doc = New();
        doc.Add(Pic(new Caption([new TextRun("see ", Plain), new TextRun("here", Plain) { Anchor = "cap-a" }])));
        doc.Add(new Paragraph([new TextRun("go", new TextStyle { Font = Standard14.Courier, FontSize = 10, LinkAnchor = "cap-a" })]));
        var pdf = Save(doc);
        Assert.Contains("(Fig 1: see ", string.Concat(PageContents(pdf)), StringComparison.Ordinal);
        Assert.Contains("cap-a", GeneratedContentsSupport.Dests(pdf).Keys);
        Assert.Single(GeneratedContentsSupport.PageLinks(pdf), l => l.Dest == "cap-a");
    }

    [Fact]
    public void ARefusalAboutARunOfACountedCaption_namesTheRunTheCallerWrote()
    {
        using var doc = New();
        doc.Add(Pic(new Caption([new TextRun("a", Plain) { Anchor = "dup" }, new TextRun("b", Plain) { Anchor = "dup" }])));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("(caption) (run 0)", ex.Message, StringComparison.Ordinal);
        Assert.Contains("(caption) (run 1)", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("(run 2)", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void APageReferenceAndAHeadingReferenceInACountedCaption_resolve()
    {
        using var doc = New();
        doc.HeadingNumbering = new HeadingNumbering();
        doc.Add(new Heading("Target", Plain) { Anchor = "h" });
        doc.Add(new Paragraph("para", Plain) { Anchor = "p" });
        doc.Add(Pic(new Caption([new TextRun("see ", Plain), TextRun.PageReference("p", Plain), new TextRun(" and ", Plain), TextRun.HeadingReference("h", Plain)])));
        var pdf = Save(doc);
        var links = GeneratedContentsSupport.PageLinks(pdf);
        Assert.Single(links, l => l.Dest == "p");
        Assert.Single(links, l => l.Dest == "h");
        Assert.Contains("Fig 1: see", string.Concat(PageContents(pdf)), StringComparison.Ordinal);
    }

    // The number is a run of its own: the link of the caption's first run covers that run's text and
    // not the number, so the link starts further right than it does in the same document unnumbered.
    [Fact]
    public void TheNumberDoesNotKeepTheLinkOfTheFirstRun()
    {
        double LinkX(bool numbered)
        {
            using var doc = New();
            if (!numbered) doc.CaptionNumbering = null;
            doc.Add(new Paragraph("target", Plain) { Anchor = "t" });
            var link = new TextStyle { Font = Standard14.Courier, FontSize = 10, LinkAnchor = "t" };
            doc.Add(Pic(new Caption("click", link)));
            var links = GeneratedContentsSupport.PageLinks(Save(doc));
            return Assert.Single(links, l => l.Dest == "t").X0;
        }

        // "Fig 1: " is seven Courier characters of 6 points each.
        Assert.Equal(42.0, LinkX(true) - LinkX(false), 3);
    }

    // Two captioned images in one anchored block take consecutive numbers, in the order they were
    // added, and the images either side of the block keep the numbers around them.
    [Fact]
    public void TwoCaptionedImagesInOneBlock_areBothNumberedInOrder()
    {
        using var doc = New();
        doc.Add(Pic(Good("one")));
        doc.Add(new AnchoredBlock(150) { Position = AnchorPosition.TopRight, RelativeTo = AnchorFrame.Page }
            .Add(Pic(Good("two"))).Add(Pic(Good("three"))));
        doc.Add(Pic(Good("four")));
        var text = string.Concat(PageContents(Save(doc)));
        foreach (var expected in new[] { "(Fig 1: one) Tj", "(Fig 2: two) Tj", "(Fig 3: three) Tj", "(Fig 4: four) Tj" })
            Assert.Contains(expected, text, StringComparison.Ordinal);
    }
}
