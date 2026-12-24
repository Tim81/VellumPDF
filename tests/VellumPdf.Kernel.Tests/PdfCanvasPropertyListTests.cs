// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Canvas;
using VellumPdf.Document;

namespace VellumPdf.Kernel.Tests;

/// <summary>The marked-content members of <see cref="PdfCanvas"/> that write a property list, at the call.</summary>
public sealed class PdfCanvasPropertyListTests
{
    private static PdfPage NewPage() => new(new PdfRectangle(0, 0, 612, 792));

    private static string Draw(Action<PdfCanvas> draw)
    {
        var page = NewPage();
        var canvas = new PdfCanvas(page);
        draw(canvas);
        canvas.Finish();
        return Encoding.Latin1.GetString(page.ContentBytes!);
    }

    private static string Utf16(params int[] units)
    {
        var bytes = new List<byte> { 0xFE, 0xFF };
        foreach (var u in units)
        {
            bytes.Add((byte)(u >> 8));
            bytes.Add((byte)u);
        }

        var sb = new StringBuilder("(");
        foreach (var b in bytes)
        {
            sb.Append(b switch
            {
                (byte)'(' => "\\(",
                (byte)')' => "\\)",
                (byte)'\\' => "\\\\",
                0x0A => "\\n",
                0x0D => "\\r",
                _ => ((char)b).ToString(),
            });
        }

        return sb.Append(')').ToString();
    }

    [Theory]
    [InlineData("P", null, null, "/P <</MCID 0>> BDC\n")]
    [InlineData("Span", "en", null, "/Span <</MCID 0 /Lang (en)>> BDC\n")]
    [InlineData("P", null, "Lilith", "/P <</MCID 0 /ActualText (Lilith)>> BDC\n")]
    [InlineData("P", "en", "x", "/P <</MCID 0 /Lang (en) /ActualText (x)>> BDC\n")]
    [InlineData("P", "", "", "/P <</MCID 0 /Lang () /ActualText ()>> BDC\n")]
    [InlineData("P", null, "(a)\\", "/P <</MCID 0 /ActualText (\\(a\\)\\\\)>> BDC\n")]
    [InlineData("P", null, " ~", "/P <</MCID 0 /ActualText ( ~)>> BDC\n")]
    [InlineData("Artifact", "en", null, "/Artifact <</MCID 0 /Lang (en)>> BDC\n")]
    [InlineData("", "en", null, "/ <</MCID 0 /Lang (en)>> BDC\n")]
    [InlineData("é", "en", null, "/#E9 <</MCID 0 /Lang (en)>> BDC\n")]
    [InlineData("a b/c", "en", null, "/a#20b#2Fc <</MCID 0 /Lang (en)>> BDC\n")]
    public void TheMcidMemberWritesItsEntries(string tag, string? lang, string? actualText, string expected) =>
        Assert.Equal(expected, Draw(c => Assert.Equal(0, c.BeginMarkedContent(tag, lang, actualText))));

    public static TheoryData<int[]> Utf16Values => new()
    {
        new[] { 0x00E9 },
        new[] { 0x65E5, 0x672C },
        new[] { 0xD83D, 0xDE00 },
        new[] { 0x000D },
        new[] { 0x000A },
        new[] { 0x0D00 },
        new[] { 0x0A00 },
        new[] { 0x2829 },
        new[] { 0x5C00 },
        new[] { 0x0000 },
        new[] { 0xFFFE },
        new[] { 0xFFFF },
        new[] { 0xFEFF, 0x0041 },
        new[] { 0x0009 },
        new[] { 0x007F },
    };

    [Theory]
    [MemberData(nameof(Utf16Values))]
    public void ActualTextOutsidePrintableAsciiIsUtf16(int[] units)
    {
        var text = new string([.. units.Select(u => (char)u)]);

        Assert.Equal($"/Span <</ActualText {Utf16(units)}>> BDC\n", Draw(c => c.BeginSpanMarkedContent(actualText: text)));
    }

    [Theory]
    [InlineData("en", null, "/Span <</Lang (en)>> BDC\n")]
    [InlineData(null, "x", "/Span <</ActualText (x)>> BDC\n")]
    [InlineData("en", "x", "/Span <</Lang (en) /ActualText (x)>> BDC\n")]
    [InlineData("", null, "/Span <</Lang ()>> BDC\n")]
    public void TheSpanMemberWritesItsEntriesAndNoMcid(string? lang, string? actualText, string expected) =>
        Assert.Equal(
            expected + "/P <</MCID 0>> BDC\n",
            Draw(c =>
            {
                c.BeginSpanMarkedContent(lang, actualText);
                Assert.Equal(0, c.BeginMarkedContent("P"));
            }));

    [Theory]
    [InlineData("en")]
    [InlineData("EN-us")]
    [InlineData("es-419")]
    [InlineData("sr-Latn-RS")]
    [InlineData("de-CH-1901")]
    [InlineData("zh-min-nan")]
    [InlineData("x-foo")]
    [InlineData("X-foo")]
    [InlineData("en-X-foo")]
    [InlineData("en-US-x-twain")]
    [InlineData("en-a-bb-a-cc")]
    [InlineData("zh-aaa-bbb-ccc")]
    [InlineData("root")]
    [InlineData("abcde")]
    [InlineData("de-abcde")]
    [InlineData("en-1-bb")]
    [InlineData("x-a")]
    [InlineData("en-a-bb-b-cc")]
    [InlineData("en-GB-oed")]
    [InlineData("i-ami")]
    [InlineData("i-bnn")]
    [InlineData("i-default")]
    [InlineData("i-enochian")]
    [InlineData("i-hak")]
    [InlineData("i-klingon")]
    [InlineData("I-KLINGON")]
    [InlineData("i-lux")]
    [InlineData("i-mingo")]
    [InlineData("i-navajo")]
    [InlineData("i-pwn")]
    [InlineData("i-tao")]
    [InlineData("i-tay")]
    [InlineData("i-tsu")]
    [InlineData("sgn-BE-FR")]
    [InlineData("sgn-BE-NL")]
    [InlineData("sgn-CH-DE")]
    public void AWellFormedLanguageTagIsWritten(string lang) =>
        Assert.Equal($"/Span <</Lang ({lang})>> BDC\n", Draw(c => c.BeginSpanMarkedContent(lang)));

    public static TheoryData<string> BadTags => new()
    {
        "a", "q-q", "i-foo", "en-a", "en-x", "en-ab1", "en-US-x", "en_US", "en us", " en", "en ", "en\n", "en-", "-en",
        "en--US", "\u00E9", "en-abcdefghi", "abcdefghi", "zh-aaa-bbb-ccc-ddd", "root-abc", "en-Latn-Cyrl", "en-US-GB",
        "en-US-Latn", "de-DE-abcd", "en-a-b", "en-a-bb-c", "x", "i-klingon-foo", "en-GB-oed-x-foo", "i-\u212Alingon",
        "\u017Fgn-BE-FR",
    };

    [Theory]
    [MemberData(nameof(BadTags))]
    public void ALanguageTagThatIsNotWellFormedIsRefused(string lang)
    {
        AssertRefused<ArgumentException>("lang", c => c.BeginSpanMarkedContent(lang));
        AssertRefused<ArgumentException>("lang", c => c.BeginMarkedContent("P", lang));
    }

    // The refused call leaves the bytes, the MCID and the open-sequence record as they were.
    private static void AssertRefused<T>(string? parameter, Action<PdfCanvas> call, Action<PdfCanvas>? before = null)
        where T : Exception
    {
        static void After(PdfCanvas c)
        {
            c.EndMarkedContent();
            c.BeginMarkedContent("After", "en");
        }

        var control = Draw(c =>
        {
            before?.Invoke(c);
            After(c);
        });
        var refused = Draw(c =>
        {
            before?.Invoke(c);
            var ex = Assert.Throws<T>(() => call(c));
            if (ex is ArgumentException argument)
                Assert.Equal(parameter, argument.ParamName);
            After(c);
        });

        Assert.Equal(control, refused);
    }

    [Fact]
    public void TheMcidMemberRefusesItsArgumentsInParameterOrder()
    {
        AssertRefused<ArgumentNullException>("tag", c => c.BeginMarkedContent(null!, "en_US", "\u001B"));
        AssertRefused<ArgumentException>("tag", c => c.BeginMarkedContent("a\0b", "en_US", "\u001B"));
        AssertRefused<ArgumentException>("tag", c => c.BeginMarkedContent("\u0100", "en_US", "\u001B"));
        AssertRefused<ArgumentException>("tag", c => c.BeginMarkedContent("\u65E5", lang: null));
        AssertRefused<ArgumentException>("lang", c => c.BeginMarkedContent("P", "en_US", "\u001B"));
        AssertRefused<ArgumentException>("actualText", c => c.BeginMarkedContent("P", "en", "\u001B"));
    }

    [Theory]
    [InlineData(0x001B)]
    [InlineData(0xD800)]
    [InlineData(0xDC00)]
    public void ActualTextWithAnEscapeOrAnUnpairedSurrogateIsRefused(int unit)
    {
        foreach (var text in new[] { $"{(char)unit}", $"a{(char)unit}b", $"a{(char)unit}" })
        {
            AssertRefused<ArgumentException>("actualText", c => c.BeginSpanMarkedContent("en", text));
            AssertRefused<ArgumentException>("actualText", c => c.BeginMarkedContent("P", actualText: text));
        }
    }

    [Fact]
    public void ASpanWithNeitherValueIsRefused()
    {
        AssertRefused<ArgumentException>("lang", c => c.BeginSpanMarkedContent());
        AssertRefused<ArgumentException>("lang", c => c.BeginSpanMarkedContent(null, null));
    }

    // ── Artifacts ───────────────────────────────────────────────────────────

    private static readonly Dictionary<string, (double[]? Box, string? Written)> Boxes = BuildBoxes();

    private static Dictionary<string, (double[]? Box, string? Written)> BuildBoxes()
    {
        var boxes = new Dictionary<string, (double[]?, string?)>
        {
            ["none"] = (null, null),
            ["valid"] = ([1, 2, 3, 4], "[1 2 3 4]"),
            ["degenerate"] = ([1, 2, 1, 2], "[1 2 1 2]"),
            ["reversedX"] = ([3, 2, 1, 4], null),
            ["reversedY"] = ([1, 4, 3, 2], null),
            ["reversedBoth"] = ([3, 4, 1, 2], null),
        };
        string[] names = ["llx", "lly", "urx", "ury"];
        for (var i = 0; i < 4; i++)
        {
            foreach (var (label, value) in new[]
            {
                ("nan", double.NaN), ("posinf", double.PositiveInfinity), ("neginf", double.NegativeInfinity),
            })
            {
                double[] box = [1, 2, 3, 4];
                box[i] = value;
                boxes[$"{label}-{names[i]}"] = (box, null);
            }
        }

        return boxes;
    }

    // The rule table and the order of the four parameters, written from the design and not from the canvas.
    private static (Type? Exception, string? Parameter, string? Written) Expected(int? type, int? subtype, string box, int attached)
    {
        const int Pagination = 1, Background = 4;
        if (type is 0 or 5)
            return (typeof(ArgumentOutOfRangeException), "type", null);
        if (subtype is 0 or 4)
            return (typeof(ArgumentOutOfRangeException), "subtype", null);
        if (subtype is not null && type != Pagination)
            return (typeof(ArgumentException), "subtype", null);
        var (numbers, written) = Boxes[box];
        if (numbers is null ? type == Background : written is null)
            return (typeof(ArgumentException), "bbox", null);
        if (attached > 15)
            return (typeof(ArgumentOutOfRangeException), "attached", null);
        if (attached != 0 && type != Pagination)
            return (typeof(ArgumentException), "attached", null);

        var entries = new List<string>();
        if (type is not null)
            entries.Add("/Type /" + new[] { "", "Pagination", "Layout", "Page", "Background" }[type.Value]);
        if (subtype is not null)
            entries.Add("/Subtype /" + new[] { "", "Header", "Footer", "Watermark" }[subtype.Value]);
        if (written is not null)
            entries.Add("/BBox " + written);
        if (attached != 0)
        {
            var edges = new List<string>();
            foreach (var (bit, name) in new[] { (1, "/Top"), (2, "/Bottom"), (4, "/Left"), (8, "/Right") })
            {
                if ((attached & bit) != 0)
                    edges.Add(name);
            }

            entries.Add($"/Attached [{string.Join(' ', edges)}]");
        }

        return (null, null, entries.Count == 0 ? "/Artifact BMC\n" : $"/Artifact <<{string.Join(' ', entries)}>> BDC\n");
    }

    [Fact]
    public void TheArtifactMemberFollowsItsRuleTable()
    {
        var failures = new List<string>();
        var cases = 0;
        foreach (var type in new int?[] { null, 1, 2, 3, 4, 0, 5 })
        {
            foreach (var subtype in new int?[] { null, 1, 2, 3, 0, 4 })
            {
                foreach (var box in Boxes.Keys)
                {
                    for (var attached = 0; attached <= 16; attached++)
                    {
                        cases++;
                        var expected = Expected(type, subtype, box, attached);
                        var page = NewPage();
                        var canvas = new PdfCanvas(page);
                        var numbers = Boxes[box].Box;
                        var ex = Record.Exception(() => canvas.BeginArtifactMarkedContent(
                            (PdfArtifactType?)type,
                            (PdfArtifactSubtype?)subtype,
                            numbers is null ? null : new PdfRectangle(numbers[0], numbers[1], numbers[2], numbers[3]),
                            (PdfPageEdges)attached));
                        canvas.Finish();
                        var bytes = Encoding.Latin1.GetString(page.ContentBytes!);
                        var actual = (ex?.GetType(), (ex as ArgumentException)?.ParamName, ex is null ? bytes : null);
                        if (actual != expected || (ex is not null && bytes.Length != 0))
                            failures.Add($"{type}/{subtype}/{box}/{attached}: {actual}, expected {expected}");
                    }
                }
            }
        }

        Assert.Equal(7 * 6 * 18 * 17, cases);
        Assert.Empty(failures.Take(10));
    }

    [Fact]
    public void AnArtifactWithNothingToSayIsTheGenericForm()
    {
        Assert.Equal("/Artifact BMC\n", Draw(c => c.BeginArtifactMarkedContent(null)));
        Assert.Equal("/Artifact BMC\n", Draw(c => c.BeginArtifactMarkedContent(default)));
        Assert.Equal("/Artifact BMC\n", Draw(c => c.BeginArtifactMarkedContent()));
    }

    [Theory]
    [InlineData(10.000001, 0, 10.000004, 1, "[10 0 10 1]")]
    [InlineData(10.000004, 0, 10.000001, 1, "[10 0 10 1]")]
    [InlineData(-1e-6, -0.0, 1, 1, "[0 0 1 1]")]
    [InlineData(0.5, -2.25, 100000, 1e10, "[0.5 -2.25 100000 10000000000.0]")]
    public void ABoxIsJudgedAndWrittenAsFormatted(double llx, double lly, double urx, double ury, string written) =>
        Assert.Equal(
            $"/Artifact <</BBox {written}>> BDC\n",
            Draw(c => c.BeginArtifactMarkedContent(null, bbox: new PdfRectangle(llx, lly, urx, ury))));

    // ── Nesting ─────────────────────────────────────────────────────────────

    public static TheoryData<string> ContentItems => ["old", "new"];

    private static void Open(PdfCanvas canvas, string kind)
    {
        if (kind == "old")
            canvas.BeginMarkedContent("P");
        else if (kind == "new")
            canvas.BeginMarkedContent("P", "en");
        else if (kind == "artifact")
            canvas.BeginArtifactMarkedContent();
        else if (kind == "typed-artifact")
            canvas.BeginArtifactMarkedContent(PdfArtifactType.Layout);
        else
            canvas.BeginSpanMarkedContent("en");
    }

    [Theory]
    [MemberData(nameof(ContentItems))]
    public void ANewContentItemIsRefusedInsideAContentItemAtAnyDepth(string outer)
    {
        foreach (var between in new string?[] { null, "artifact", "typed-artifact", "span" })
        {
            AssertRefusedNesting(c =>
            {
                Open(c, outer);
                if (between is not null)
                    Open(c, between);
            });
        }

        // One of two old content items is still open.
        AssertRefusedNesting(c =>
        {
            c.BeginMarkedContent("P");
            c.BeginMarkedContent("P");
            c.EndMarkedContent();
        });
    }

    private static void AssertRefusedNesting(Action<PdfCanvas> open)
    {
        var page = NewPage();
        var canvas = new PdfCanvas(page);
        open(canvas);
        canvas.Finish();
        var before = Encoding.Latin1.GetString(page.ContentBytes!);
        Assert.Throws<InvalidOperationException>(() => canvas.BeginMarkedContent("P", "en"));
        canvas.Finish();
        Assert.Equal(before, Encoding.Latin1.GetString(page.ContentBytes!));
    }

    [Theory]
    [MemberData(nameof(ContentItems))]
    public void TheOldMemberStillNestsInsideAContentItem(string outer) =>
        Assert.EndsWith(
            "/P <</MCID 1>> BDC\n",
            Draw(c =>
            {
                Open(c, outer);
                Assert.Equal(1, c.BeginMarkedContent("P"));
            }),
            StringComparison.Ordinal);

    [Fact]
    public void AnMcidSequenceInsideATypedArtifactIsAllowed() =>
        Assert.EndsWith(
            "/P <</MCID 0 /Lang (en)>> BDC\n",
            Draw(c =>
            {
                c.BeginArtifactMarkedContent(PdfArtifactType.Layout);
                Assert.Equal(0, c.BeginMarkedContent("P", "en"));
            }),
            StringComparison.Ordinal);

    [Fact]
    public void ANewContentItemIsAcceptedWhereNoContentItemIsOpen()
    {
        Draw(c =>
        {
            c.BeginMarkedContent("P", "en");
            c.EndMarkedContent();
            c.BeginArtifactMarkedContent();
            c.BeginSpanMarkedContent("en");
            c.BeginMarkedContent("P", "en");
            c.EndMarkedContent();
            c.EndMarkedContent();
            c.EndMarkedContent();
            c.EndMarkedContent(); // nothing left open: EMC is still written
            c.BeginMarkedContent("P", "en");
        });
        Assert.Equal("EMC\n", Draw(c => c.EndMarkedContent()));
        Draw(c =>
        {
            Assert.Throws<ArgumentNullException>(() => c.BeginMarkedContent((string)null!));
            c.BeginMarkedContent("P", "en");
        });
    }

    [Fact]
    public void TheOpenSequenceRecordIsReadOncePerClosedSequence()
    {
        var canvas = new PdfCanvas(NewPage());
        for (var i = 0; i < 10_000; i++)
            canvas.BeginArtifactMarkedContent();
        canvas.BeginMarkedContent("P", "en");
        for (var i = 0; i < 10_000; i++)
            Assert.Throws<InvalidOperationException>(() => canvas.BeginMarkedContent("P", "en"));

        Assert.Equal(0, canvas.Sequences.EntryReads);
        for (var i = 0; i < 10_001; i++)
            canvas.EndMarkedContent();
        Assert.Equal(10_001, canvas.Sequences.EntryReads);
        Assert.Equal(0, canvas.Sequences.OpenContentItems);
    }

    // ── Paths ───────────────────────────────────────────────────────────────

    private static readonly Dictionary<string, Action<PdfCanvas>> NewBegins = new()
    {
        ["content"] = c => c.BeginMarkedContent("P", "en"),
        ["span"] = c => c.BeginSpanMarkedContent("en"),
        ["artifact"] = c => c.BeginArtifactMarkedContent(PdfArtifactType.Page),
        ["generic-artifact"] = c => c.BeginArtifactMarkedContent(null),
    };

    private static readonly Dictionary<string, Action<PdfCanvas>> Starts = new()
    {
        ["m"] = c => c.MoveTo(0, 0),
        ["re"] = c => c.Rectangle(0, 0, 1, 1),
    };

    private static readonly Dictionary<string, Action<PdfCanvas>> Continues = new()
    {
        ["nothing"] = _ => { },
        ["l"] = c => c.LineTo(1, 1),
        ["c"] = c => c.CurveTo(1, 1, 2, 2, 3, 3),
        ["arc"] = c => c.AppendArc(0, 0, 1, 0, 1),
        ["h"] = c => c.ClosePath(),
        ["W"] = c => c.Clip(),
        ["W*"] = c => c.ClipEvenOdd(),
        ["empty-arc"] = c => c.AppendArc(0, 0, 0, 0, 1),
    };

    private static readonly Dictionary<string, Action<PdfCanvas>> Ends = new()
    {
        ["S"] = c => c.Stroke(),
        ["f"] = c => c.Fill(),
        ["f*"] = c => c.FillEvenOdd(),
        ["B"] = c => c.FillAndStroke(),
        ["s"] = c => c.CloseAndStroke(),
        ["n"] = c => c.EndPath(),
    };

    [Fact]
    public void ANewSequenceIsRefusedInsideAPathThatMOrReBegan()
    {
        var accepted = new List<string>();
        foreach (var (begin, call) in NewBegins)
        {
            foreach (var (start, first) in Starts)
            {
                foreach (var (next, then) in Continues)
                {
                    var canvas = new PdfCanvas(NewPage());
                    first(canvas);
                    then(canvas);
                    if (Record.Exception(() => call(canvas)) is not InvalidOperationException)
                        accepted.Add($"{begin} after {start} {next}");
                }
            }
        }

        Assert.Empty(accepted);
    }

    [Fact]
    public void ANewSequenceIsAcceptedWhereNoPathWasBegun()
    {
        foreach (var call in NewBegins.Values)
        {
            foreach (var then in Continues.Values)
                Draw(c => { then(c); call(c); }); // a bare l, c, h or W is the earlier call's defect
            foreach (var first in Starts.Values)
            {
                foreach (var end in Ends.Values)
                    Draw(c => { first(c); end(c); call(c); });
            }

            Draw(c => { Assert.Throws<ArgumentException>(() => c.MoveTo(double.NaN, 0)); call(c); });
            Draw(c => { Assert.Throws<ArgumentException>(() => c.Rectangle(0, 0, double.NaN, 0)); call(c); });
            Draw(c => { c.SaveState(); call(c); c.RestoreState(); c.EndMarkedContent(); });
            Draw(c => { c.BeginText(); call(c); c.EndText(); c.EndMarkedContent(); });
        }
    }

    [Fact]
    public void AnOpenPathIsReportedAheadOfAnOpenContentItem() =>
        Draw(c =>
        {
            c.BeginMarkedContent("P");
            c.MoveTo(0, 0);
            var ex = Assert.Throws<InvalidOperationException>(() => c.BeginMarkedContent("P", "en"));
            Assert.Contains("path", ex.Message, StringComparison.Ordinal);
        });

    [Fact]
    public void TheOldMembersIgnoreAnOpenPath() =>
        Draw(c =>
        {
            c.MoveTo(0, 0);
            c.BeginMarkedContent("P");
            c.BeginArtifactMarkedContent();
            c.EndMarkedContent();
        });

    [Fact]
    public void AOneMegabyteActualTextAllocatesInProportion()
    {
        static long Allocated(int length)
        {
            var text = new string('\u00E9', length);
            var canvas = new PdfCanvas(NewPage());
            var before = GC.GetAllocatedBytesForCurrentThread();
            canvas.BeginSpanMarkedContent(actualText: text);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        var one = Allocated(1 << 20);
        Assert.InRange(one, 0, 32L << 20);
        Assert.InRange(Allocated(1 << 22), 0, 5 * one);
    }
}
