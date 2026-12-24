// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Samples.Manual;
using VellumPdf.TestSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The sample manual under <c>samples/VellumPdf.Samples.Manual</c>: it saves, it conforms to PDF/A-2u,
/// qpdf finds nothing wrong with it, its named destinations and bookmarks resolve, every internal link
/// lands on the heading it names and every printed page number is the label of that heading's page,
/// its page labels are the ones built, the Dutch passage and the colophon read back, the same inputs
/// give the same bytes, and the sample reaches VellumPdf only through the Layout API.
/// </summary>
/// <remarks>
/// These tests live in the Layout test project rather than a project of their own because the
/// oracle helpers, the target frameworks and the CI coverage bookkeeping are already here. The
/// sample assembly is left out of coverage by <c>coverlet.testconfig.json</c>, so it does not
/// count as a shipping package.
/// </remarks>
public sealed class SampleManualTests : IClassFixture<SampleManualTests.Built>
{
    private readonly Built _built;

    public SampleManualTests(Built built) => _built = built;

    // The headings that references name, with the number the library must give each. A name that is
    // put on another heading, or a heading that moves without its reference, shows here.
    private static readonly Dictionary<string, string> Chapters = new()
    {
        ["introduction"] = "1 Introduction",
        ["safety"] = "2 Veiligheidsinstructies",
        ["installation"] = "3 Installation",
        ["daily-use"] = "4 Daily use",
        ["network"] = "5 Network and service console",
        ["care"] = "6 Care and maintenance",
        ["troubleshooting"] = "7 Troubleshooting",
        ["specifications"] = "8 Specifications and warranty",
    };

    private static readonly Dictionary<string, string> Sections = new()
    {
        ["disposal"] = "2.7 Afvoer",
        ["fitting-filters"] = "3.2 Fitting the filters",
        ["first-start"] = "3.4 First start",
        ["child-lock"] = "4.5 Child lock",
        ["joining-wifi"] = "5.1 Joining a Wi-Fi network",
        ["service-console"] = "5.3 The service console",
        ["cleaning-pre-filter"] = "6.2 Cleaning the pre-filter",
        ["replacing-filters"] = "6.3 Replacing the HEPA and carbon filters",
        ["cleaning-sensors"] = "6.4 Cleaning the sensors",
        ["reading-error-codes"] = "7.2 Error codes",
    };

    // The appendices count in letters, in a run of their own, and their sections follow them.
    private static readonly Dictionary<string, string> Appendices = new()
    {
        ["commands"] = "Appendix A Console command reference",
        ["glossary"] = "Appendix B Glossary",
        ["index"] = "Appendix C Index",
    };

    private static readonly Dictionary<string, string> AppendixSections = new()
    {
        ["settings-commands"] = "A.1 Status and settings",
        ["filter-commands"] = "A.2 Filters and history",
        ["network-commands"] = "A.3 Network and system",
        ["schedule-example"] = "A.4 Example: a weekday schedule",
    };

    /// <summary>The manual built once with pinned inputs, written to a temporary file.</summary>
    public sealed class Built : IDisposable
    {
        private readonly FontReportSupport.TempDir _dir = new();

        public Built()
        {
            using var doc = ManualDocument.Build();
            using var ms = new MemoryStream();
            doc.Save(ms);
            Pdf = ms.ToArray();
            Diagnostics = [.. doc.Diagnostics.Select(d => $"{d.Severity} {d.Code}")];
            BandTruncations = doc.BandTruncations.Count;
            EncodingWarnings = doc.TextEncodingWarnings.Count;
            Path = _dir.Path("manual.pdf");
            File.WriteAllBytes(Path, Pdf);
        }

        public byte[] Pdf { get; }
        public string Path { get; }
        public string[] Diagnostics { get; }
        public int BandTruncations { get; }
        public int EncodingWarnings { get; }

        // The text of the pages, read once. pdftotext ends each page with a form feed.
        public string[] Pages => field ??= Run("pdftotext", "-layout", Path, "-").Split('\f');

        public void Dispose() => _dir.Dispose();
    }

    // ── The oracles ──────────────────────────────────────────────────────────

    private static string Run(string tool, params string[] args)
    {
        if (!ExternalTool.TryRun(tool, args, out var exit, out var stdout, out var stderr, out var timedOut,
                timeoutMs: 120_000, outputEncoding: Encoding.UTF8))
            OracleGate.Unavailable(tool);
        Assert.False(timedOut, $"{tool} timed out.");
        Assert.True(exit == 0, $"{tool} exited {exit}.\n{stdout}\n{stderr}");
        return stdout;
    }

    private string Text(int? page = null) =>
        page is { } p ? _built.Pages[p - 1] : string.Join('\f', _built.Pages);

    private JsonDocument QpdfJson() => JsonDocument.Parse(
        Run("qpdf", "--json", "--json-key=qpdf", "--json-key=pages", "--json-key=outlines",
            "--json-key=pagelabels", _built.Path));

    private static string Squash(string text) => Regex.Replace(text, @"\s+", " ").Trim();

    // The lines of a page, each with its white space squashed, empty ones dropped.
    private IEnumerable<string> Lines(int page) => Text(page)
        .Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
        .Select(Squash)
        .Where(l => l.Length > 0);

    // The objects of qpdf's JSON, keyed "obj:N 0 R", each wrapped as {"value": ...}.
    private static JsonElement Objects(JsonDocument json) => json.RootElement.GetProperty("qpdf")[1];

    private static JsonElement Value(JsonElement objects, string reference) =>
        objects.GetProperty("obj:" + reference).GetProperty("value");

    private static JsonElement RootDictionary(JsonElement objects) =>
        Value(objects, objects.GetProperty("trailer").GetProperty("value").GetProperty("/Root").GetString()!);

    // Walks a name tree of the shape the library writes, a flat /Names array or /Kids of such
    // arrays, and returns each name with the reference its destination is stored under.
    private static Dictionary<string, string> NamedDestinations(JsonElement objects)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var dests = RootDictionary(objects).GetProperty("/Names").GetProperty("/Dests");
        Collect(dests);
        return result;

        void Collect(JsonElement node)
        {
            if (node.TryGetProperty("/Names", out var names))
            {
                var list = names.EnumerateArray().ToArray();
                for (var i = 0; i + 1 < list.Length; i += 2)
                    result.Add(list[i].GetString()!["u:".Length..], list[i + 1].GetString()!);
            }

            if (node.TryGetProperty("/Kids", out var kids))
            {
                foreach (var kid in kids.EnumerateArray())
                    Collect(Value(objects, kid.GetString()!));
            }
        }
    }

    private static int PageIndexOfDestination(JsonDocument json, JsonElement objects, string reference)
    {
        var page = Value(objects, reference)[0].GetString()!;
        var pages = json.RootElement.GetProperty("pages").EnumerateArray().ToArray();
        for (var i = 0; i < pages.Length; i++)
        {
            if (pages[i].GetProperty("object").GetString() == page)
                return i;
        }

        Assert.Fail($"A destination points at {page}, which is not a page of the document.");
        return -1;
    }

    // The link annotations of every page: the page index, the rectangle, and either a named
    // destination or a URI.
    private sealed record PageLink(int Page, double[] Rect, string? Dest, string? Uri);

    private static List<PageLink> AllLinks(JsonDocument json)
    {
        var objects = Objects(json);
        var result = new List<PageLink>();
        var pages = json.RootElement.GetProperty("pages").EnumerateArray().ToArray();
        for (var i = 0; i < pages.Length; i++)
        {
            var page = Value(objects, pages[i].GetProperty("object").GetString()!);
            if (!page.TryGetProperty("/Annots", out var annots))
                continue;
            foreach (var reference in annots.EnumerateArray())
            {
                var annot = Value(objects, reference.GetString()!);
                if (annot.GetProperty("/Subtype").GetString() != "/Link")
                    continue;
                var rect = annot.GetProperty("/Rect").EnumerateArray().Select(n => n.GetDouble()).ToArray();
                string? dest = annot.TryGetProperty("/Dest", out var d) ? d.GetString()!["u:".Length..] : null;
                string? uri = annot.TryGetProperty("/A", out var a) && a.TryGetProperty("/URI", out var u)
                    ? u.GetString()!["u:".Length..]
                    : null;
                result.Add(new PageLink(i, rect, dest, uri));
            }
        }

        return result;
    }

    // The label a page prints, read from the label dictionary that /PageLabels gives it (qpdf
    // resolves the ranges), and not from the page's position.
    private static string LabelOf(JsonDocument json, int pageIndex)
    {
        var label = json.RootElement.GetProperty("pages")[pageIndex].GetProperty("label");
        var number = label.GetProperty("/St").GetInt32();
        var prefix = label.TryGetProperty("/P", out var p) ? p.GetString()!["u:".Length..] : "";
        return prefix + label.GetProperty("/S").GetString() switch
        {
            "/D" => number.ToString(CultureInfo.InvariantCulture),
            "/r" => LowerRoman(number),
            var other => throw new InvalidOperationException($"Unexpected label style {other}."),
        };
    }

    private static string LowerRoman(int n)
    {
        var sb = new StringBuilder();
        foreach (var (value, text) in new[] { (1000, "m"), (900, "cm"), (500, "d"), (400, "cd"), (100, "c"),
                     (90, "xc"), (50, "l"), (40, "xl"), (10, "x"), (9, "ix"), (5, "v"), (4, "iv"), (1, "i") })
        {
            while (n >= value)
            {
                sb.Append(text);
                n -= value;
            }
        }

        return sb.ToString();
    }

    private sealed record Word(double X0, double Y0, double X1, double Y1, string Text);

    // The words of a page with the page's height, from pdftotext -bbox. The y axis runs down.
    private (double Height, List<Word> Words) Words(int page, string? path = null)
    {
        var xml = Run("pdftotext", "-bbox", "-f", page.ToString(CultureInfo.InvariantCulture), "-l",
            page.ToString(CultureInfo.InvariantCulture), path ?? _built.Path, "-");
        var height = double.Parse(
            Regex.Match(xml, "<page width=\"[0-9.]+\" height=\"([0-9.]+)\"").Groups[1].Value,
            CultureInfo.InvariantCulture);
        static double N(string v) => double.Parse(v, CultureInfo.InvariantCulture);
        var words = Regex.Matches(xml,
                "<word xMin=\"([0-9.]+)\" yMin=\"([0-9.]+)\" xMax=\"([0-9.]+)\" yMax=\"([0-9.]+)\">([^<]*)</word>")
            .Select(m => new Word(N(m.Groups[1].Value), N(m.Groups[2].Value), N(m.Groups[3].Value),
                N(m.Groups[4].Value), WebUtility.HtmlDecode(m.Groups[5].Value)))
            .ToList();
        return (height, words);
    }

    // The words whose centre lies inside the link's rectangle: the text the link covers.
    private static string TextUnder(PageLink link, (double Height, List<Word> Words) page)
    {
        var (x0, y0, x1, y1) = (link.Rect[0], page.Height - link.Rect[3], link.Rect[2], page.Height - link.Rect[1]);
        return string.Join(' ', page.Words
            .Where(w => (w.X0 + w.X1) / 2 >= x0 - 1 && (w.X0 + w.X1) / 2 <= x1 + 1
                && (w.Y0 + w.Y1) / 2 >= y0 && (w.Y0 + w.Y1) / 2 <= y1)
            .OrderBy(w => Math.Round(w.Y0)).ThenBy(w => w.X0)
            .Select(w => w.Text));
    }

    // ── The file ─────────────────────────────────────────────────────────────

    [Fact]
    public void TheManual_saves_withNoDiagnostics_andRunsToTheLengthOfAHandbook()
    {
        Assert.Empty(_built.Diagnostics);
        Assert.Equal(0, _built.BandTruncations);
        Assert.Equal(0, _built.EncodingWarnings);

        var pages = int.Parse(Run("qpdf", "--show-npages", _built.Path).Trim(), CultureInfo.InvariantCulture);
        Assert.InRange(pages, 20, 32);
    }

    [Fact]
    public void TheManual_isPdfA2uCompliant()
    {
        var report = FontReportSupport.VeraPdf("2u", _built.Pdf);
        Assert.Empty(FontReportSupport.FailedRules(report));
        Assert.Contains("isCompliant=\"true\"", report, StringComparison.Ordinal);
        Assert.Contains("PDF/A-2u validation profile", report, StringComparison.Ordinal);
    }

    [Fact]
    public void TheManual_passesQpdfCheck()
    {
        var output = Run("qpdf", "--check", _built.Path);
        Assert.Contains("No syntax or stream encoding errors found", output, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryNamedDestination_resolvesToAPage_andTheChapterOnesLandOnTheirChapter()
    {
        using var json = QpdfJson();
        var objects = Objects(json);
        var dests = NamedDestinations(objects);

        // The names below are there, and every named destination lands on a real page.
        foreach (var name in new[] { "contents", "commands", "index", "fig-exploded-view", "legend", "clearances",
                     "firmware-files", "tech-data", "error-codes", "command-table" })
            Assert.True(dests.ContainsKey(name), $"The named destination {name} is missing.");
        Assert.True(dests.Count >= 40, $"Only {dests.Count} named destinations.");
        foreach (var (name, reference) in dests)
            Assert.InRange(PageIndexOfDestination(json, objects, reference), 0, 40);

        // A value-level check: the page a name stands for holds the heading's own line, with the number
        // the library gave it. The running header holds the title alone, beside the product name.
        foreach (var (name, title) in Chapters.Concat(Sections).Concat(Appendices).Concat(AppendixSections))
        {
            var index = PageIndexOfDestination(json, objects, dests[name]);
            // The title of appendix A is too long for one line.
            var lines = Lines(index + 1).ToArray();
            var onPage = name == "commands"
                ? lines.Zip(lines.Skip(1), (first, second) => $"{first} {second}").Count(l => l == title)
                : lines.Count(l => l == title);
            Assert.True(onPage == 1, $"{name} lands on page {index + 1}, where \"{title}\" is the whole of {onPage} lines.");
        }

        // The index follows the glossary on the same page: appendix C starts no page of its own.
        Assert.Equal(
            PageIndexOfDestination(json, objects, dests["glossary"]),
            PageIndexOfDestination(json, objects, dests["index"]));
    }

    [Fact]
    public void EveryBookmark_resolvesToAPage()
    {
        using var json = QpdfJson();

        var count = 0;
        var titles = new List<string>();
        void Walk(JsonElement nodes)
        {
            foreach (var node in nodes.EnumerateArray())
            {
                count++;
                titles.Add(node.GetProperty("title").GetString()!);
                Assert.True(node.GetProperty("destpageposfrom1").ValueKind == JsonValueKind.Number,
                    $"The bookmark {node.GetProperty("title")} does not resolve to a page.");
                Walk(node.GetProperty("kids"));
            }
        }

        Walk(json.RootElement.GetProperty("outlines"));
        Assert.True(count >= 40, $"Only {count} bookmarks.");

        // The other tests read white space as one space, so the no-break space that keeps the word and
        // the letter together is checked here, in the title as the file holds it.
        Assert.Contains("Appendix\u00A0A Console command reference", titles);
    }

    [Fact]
    public void TheOnlyExternalLink_isTheColophonAddress()
    {
        using var json = QpdfJson();
        var external = AllLinks(json).Where(l => l.Uri is not null).ToArray();
        var link = Assert.Single(external);
        Assert.Equal(ManualDocument.ColophonAddress, link.Uri);
        Assert.Equal(1, link.Page);
        Assert.Null(link.Dest);
    }

    [Fact]
    public void ThePageLabels_areRomanForTheFrontMatterAndDecimalFromTheFirstChapter()
    {
        using var json = QpdfJson();
        var objects = Objects(json);
        var labels = json.RootElement.GetProperty("pagelabels").EnumerateArray().ToArray();

        // Two roman ranges: the title page and its reverse, which draw no band, and the contents, which
        // draw a footer. Then the decimal one.
        Assert.Equal(3, labels.Length);
        Assert.Equal([0, 2], labels.Take(2).Select(l => l.GetProperty("index").GetInt32()));
        Assert.All(labels.Take(2), l => Assert.Equal("/r", l.GetProperty("label").GetProperty("/S").GetString()));
        Assert.Equal([1, 3], labels.Take(2).Select(l => l.GetProperty("label").GetProperty("/St").GetInt32()));
        Assert.Equal("/D", labels[2].GetProperty("label").GetProperty("/S").GetString());
        Assert.Equal(1, labels[2].GetProperty("label").GetProperty("/St").GetInt32());

        // The decimal range starts on the page of chapter 1 and on a right-hand (odd) page.
        var chapterOne = PageIndexOfDestination(json, objects, NamedDestinations(objects)["introduction"]);
        Assert.Equal(chapterOne, labels[2].GetProperty("index").GetInt32());
        Assert.Equal(0, chapterOne % 2);
        Assert.Equal(["i", "ii", "iii", "iv", "1"], Enumerable.Range(0, 5).Select(i => LabelOf(json, i == 4 ? chapterOne : i)));

        // The footer prints the label and the count of the pages of the range: "Page 1 of 25" on
        // chapter 1, where 25 is every page after the front matter, and "Page 25 of 25" on the last.
        var pages = json.RootElement.GetProperty("pages").GetArrayLength();
        var bodyPages = pages - chapterOne;
        Assert.Matches($@"Page 1 of {bodyPages}\b", Squash(Text(chapterOne + 1)));
        Assert.Matches($@"Page {bodyPages} of {bodyPages}\b", Squash(Text(pages)));
        Assert.DoesNotContain("Page i", Squash(Text(1)), StringComparison.Ordinal);

        // The header prints the chapter the page is in, the title without its number: the page after
        // the one where chapter 3 starts is still in it. The line holds the product name too, which
        // stands on the outer side of a left-hand page and on the inner side of a right-hand page.
        var chapterThree = PageIndexOfDestination(json, objects, NamedDestinations(objects)["installation"]);
        Assert.Contains(Lines(chapterThree + 2), l => Regex.IsMatch(l, @"^(Aerolith AL-5 Installation|Installation Aerolith AL-5)$"));
        Assert.DoesNotContain(Lines(chapterOne + 1), l => l.Contains("Installation Aerolith", StringComparison.Ordinal)
            || l.Contains("AL-5 Installation", StringComparison.Ordinal));

        // The same holds for an appendix: the header has its title without "Appendix A".
        var appendixA = PageIndexOfDestination(json, objects, NamedDestinations(objects)["commands"]);
        Assert.Equal("Aerolith AL-5 Console command reference", Lines(appendixA + 1).First());
    }

    [Fact]
    public void TheFrontMatter_drawsNoHeaderAndOnlyTheLabelInTheFooter_andTheTitleStandsWhereItWasPlaced()
    {
        // Pages i and ii draw no band at all; page iii, the contents, draws its label alone.
        foreach (var page in new[] { 1, 2 })
        {
            var text = Squash(Text(page));
            Assert.DoesNotContain("Page ", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Aerolith AL-5", text, StringComparison.Ordinal);
        }

        var title = Lines(1).ToArray();
        Assert.Single(title, l => l == "User manual");
        var contents = Lines(3).ToArray();
        Assert.Equal("iii", contents[^1]);
        Assert.Equal("Contents", contents[0]);
        Assert.DoesNotContain(contents, l => l.Contains("Aerolith AL-5", StringComparison.Ordinal));

        // The title block hangs 120 points below the top of the content area, which starts under the
        // room of the header: 70 points of margin and 21 of header, so 211 points down the page. The last
        // block stands on the bottom of the area, which the footer's room sets at 750 points. The blocks
        // took no room in the flow, so both are placed by the anchor.
        var (_, words) = Words(1);
        var first = words.Single(w => w.Text == "AEROLITH");
        Assert.Equal(PageGeometry.Inner, first.X0, 1);
        Assert.InRange(first.Y0, 209, 216);
        Assert.InRange(words.Max(w => w.Y1), 740, 751);
        Assert.Equal(PageGeometry.Inner, words.Min(w => w.X0), 1);
    }

    [Fact]
    public void TheRuleOfTheHeader_standsSixPointsAboveTheTextArea()
    {
        // The error table goes on at the top of the page after the one it starts on, so the top of its
        // header row is the top of the text area.
        using var json = QpdfJson();
        var objects = Objects(json);
        var page = PageIndexOfDestination(json, objects, NamedDestinations(objects)["reading-error-codes"]) + 2;

        using var dir = new FontReportSupport.TempDir();
        var plain = dir.Path("plain.pdf");
        Run("qpdf", "--qdf", "--object-streams=disable", _built.Path, plain);
        var content = Regex.Match(File.ReadAllText(plain, Encoding.Latin1),
            $@"%% Contents for page {page}\n.*?\nstream\n(.*?)endstream", RegexOptions.Singleline).Groups[1].Value;
        static double N(Group g) => double.Parse(g.Value, CultureInfo.InvariantCulture);

        var row = Regex.Match(content, @"^[\d.]+ ([\d.]+) [\d.]+ ([\d.]+) re$", RegexOptions.Multiline);
        Assert.True(row.Success, "The page draws no table.");
        var top = N(row.Groups[1]) + N(row.Groups[2]);

        // The two rules of the page are the lines of half a point: the header's and the footer's.
        var rules = Regex.Matches(content, @"^0\.5 w\n[\d.]+ ([\d.]+) m\n[\d.]+ \1 l\nS$", RegexOptions.Multiline)
            .Select(m => N(m.Groups[1])).ToArray();
        Assert.Equal(2, rules.Length);
        Assert.Equal(6, rules.Max() - (0.5 / 2) - top, 2);
    }

    // ── The text ─────────────────────────────────────────────────────────────

    [Fact]
    public void TheDutchPassage_readsBack_andCarriesItsOwnLanguage()
    {
        var all = Squash(Text());
        Assert.Contains(Safety.FirstSentence, all, StringComparison.Ordinal);
        Assert.Contains("Veiligheidsinstructies", all, StringComparison.Ordinal);

        // The language is on the elements, not only somewhere in the file: the elements that carry
        // nl-NL, by structure type, are every Dutch heading, paragraph, list item (its paragraph),
        // table header and table cell, the note box's paragraph and the paragraphs of the two table
        // captions. The counts are those of chapter 2; a Dutch element left untagged lowers one. One
        // Dutch thing carries none, and the counts show it: the contents lines for the chapter and its
        // seven sections are tagged as English paragraphs (#814), because a contents line cannot be
        // given a language.
        using var json = QpdfJson();
        var objects = Objects(json);
        Assert.Equal("u:en-US", RootDictionary(objects).GetProperty("/Lang").GetString());
        var byType = objects.EnumerateObject()
            .Select(o => o.Value.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.Object ? v : default)
            .Where(v => v.ValueKind == JsonValueKind.Object && v.TryGetProperty("/Lang", out var l)
                && l.GetString() == "u:nl-NL" && v.TryGetProperty("/S", out _))
            .GroupBy(v => v.GetProperty("/S").GetString()!)
            .ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(
            new Dictionary<string, int> { ["/H1"] = 1, ["/H2"] = 7, ["/P"] = 22, ["/TD"] = 20, ["/TH"] = 5 },
            byType);
    }

    [Fact]
    public void TheColophon_isOnTheReverseOfTheTitlePage_andNamesTheAddressOnce()
    {
        Assert.Contains(Squash(ManualDocument.ColophonLine), Squash(Text(2)), StringComparison.Ordinal);

        // The name the colophon credits is read from the colophon line, so it is written once.
        var name = Regex.Match(ManualDocument.ColophonLine, @"courtesy of the (\w+) team").Groups[1].Value;
        Assert.NotEmpty(name);
        Assert.DoesNotContain(name, Squash(Text(1)), StringComparison.Ordinal);

        var all = Text();
        Assert.Single(Regex.Matches(all, name));
        Assert.Single(Regex.Matches(all, Regex.Escape(ManualDocument.ColophonAddress)));
    }

    [Fact]
    public void EveryInternalLink_resolves_andEachEntryAndCrossReferenceLinksToTheSectionItNames()
    {
        using var json = QpdfJson();
        var objects = Objects(json);
        var dests = NamedDestinations(objects);
        var links = AllLinks(json).Where(l => l.Dest is not null).ToArray();
        var pageCache = new Dictionary<int, (double, List<Word>)>();
        (double Height, List<Word> Words) PageWords(int page) =>
            pageCache.TryGetValue(page, out var cached) ? cached : pageCache[page] = Words(page + 1);

        // Every internal link has a destination, and it lands on a page.
        foreach (var link in links)
        {
            Assert.True(dests.ContainsKey(link.Dest!), $"A link on page {link.Page + 1} names {link.Dest}, which is not a named destination.");
            Assert.InRange(PageIndexOfDestination(json, objects, dests[link.Dest!]), 0, 40);
        }

        var bookmarks = new List<(string Title, int Page)>();
        void Walk(JsonElement nodes)
        {
            foreach (var node in nodes.EnumerateArray())
            {
                var title = Squash(node.GetProperty("title").GetString()!);
                if (Regex.IsMatch(title, @"^(\d+(\.\d+)?|[A-Z]\.\d+|Appendix [A-Z]) "))
                    bookmarks.Add((title, node.GetProperty("destpageposfrom1").GetInt32()));
                Walk(node.GetProperty("kids"));
            }
        }

        Walk(json.RootElement.GetProperty("outlines"));

        var indexPage = PageIndexOfDestination(json, objects, dests["index"]);
        var chapterOne = PageIndexOfDestination(json, objects, dests["introduction"]);
        var chapterReferences = 0;
        var contents = new List<(string Title, int Page)>();
        var crossReferences = 0;
        var pageNumbers = 0;
        var figureReferences = 0;
        var indexed = new List<string>();
        var captionReferences = new List<string>();
        var clearanceLabels = new List<string>();
        var appendixLetters = 0;
        var appendixReferences = 0;
        foreach (var link in links)
        {
            var words = PageWords(link.Page);
            // pdftotext keeps the comma or bracket that follows a number in the same word.
            var covered = Squash(TextUnder(link, words)).TrimEnd(',', ')', ';', '.');
            var target = PageIndexOfDestination(json, objects, dests[link.Dest!]);
            if (Regex.IsMatch(covered, @"^[0-9A-Z]+\.\d+$"))
            {
                // The section number of a cross-reference is the number of the section it names.
                Assert.StartsWith(covered + " ", Sections[link.Dest!], StringComparison.Ordinal);
                crossReferences++;
            }
            else if (Regex.Match(covered, @"^(?:(Table|Tabel|Figure) ?)?(\d*)$") is { Success: true } label
                && (label.Groups[1].Success || link.Dest == "clearances"))
            {
                // A reference to a table or a figure prints the number the library drew in front of
                // the caption, which stands on the page the link lands on. In the Dutch text the link
                // to a Dutch table holds the word "Tabel" too, and in the English text the number alone.
                // The label can break after its word, and is two links then.
                if (label.Groups[2].Length > 0)
                {
                    captionReferences.Add(link.Dest!);
                    var kind = link.Dest switch { "fig-exploded-view" => "Figure", "clearances" => "Tabel", _ => "Table" };
                    if (label.Groups[1].Success)
                        Assert.Equal(kind, label.Groups[1].Value);
                    if (link.Dest == "clearances")
                        clearanceLabels.Add(covered);
                    Assert.Contains(Lines(target + 1),
                        l => l.StartsWith($"{kind} {label.Groups[2].Value}. ", StringComparison.Ordinal));
                }
            }
            else if (link.Page >= chapterOne && Chapters.TryGetValue(link.Dest!, out var chapter)
                && chapter.StartsWith(covered + " ", StringComparison.Ordinal))
            {
                // The number of a chapter in the text ("chapter 4") links to that chapter. The front
                // matter's page numbers are never taken for it: they stand before the first chapter.
                chapterReferences++;
            }
            else if (link.Page >= chapterOne && Regex.IsMatch(covered, @"^[A-Z]$"))
            {
                // The letter of an appendix in the text ("appendix A") links to that appendix.
                Assert.StartsWith($"Appendix {covered} ", Appendices[link.Dest!], StringComparison.Ordinal);
                appendixLetters++;
            }
            else if (Regex.IsMatch(covered, @"^(\d+|[ivxlc]+)$"))
            {
                // A printed page number is the label of the page its link lands on.
                Assert.True(LabelOf(json, target) == covered,
                    $"Page {link.Page + 1} prints {covered} for {link.Dest}, whose page is labelled {LabelOf(json, target)}.");
                pageNumbers++;
                if (link.Dest == "fig-exploded-view" && link.Page < indexPage)
                    figureReferences++;
                if (link.Dest == "commands" && link.Page >= chapterOne)
                    appendixReferences++;
                if (link.Page >= indexPage)
                {
                    // On the index page the line's term sits at the left of the line. The place the
                    // number links to must hold that term.
                    var y = (link.Rect[1] + link.Rect[3]) / 2;
                    var term = string.Join(' ', words.Words
                        .Where(w => Math.Abs(words.Height - (w.Y0 + w.Y1) / 2 - y) < 4 && w.X1 < link.Rect[0]
                            && char.IsLetter(w.Text[0]))
                        .OrderBy(w => w.X0).Select(w => w.Text)).TrimEnd(',');
                    if (term.Length > 0)
                    {
                        var onTarget = Squash(Text(target + 1));
                        Assert.True(onTarget.Contains(term, StringComparison.OrdinalIgnoreCase),
                            $"The index entry \"{term}\" links to {link.Dest}, on page {target + 1}, which does not hold the term.");
                        indexed.Add(term);
                    }
                }
            }
            else
            {
                // A contents entry prints the number and the title of a heading, as the heading's
                // own line does on the page the entry links to. A long title takes two lines there.
                // The first line of the page is the header.
                Assert.Contains(covered, string.Join(' ', Lines(target + 1).Skip(1)), StringComparison.Ordinal);
                contents.Add((covered, target + 1));
            }
        }

        // Every numbered bookmark has one contents entry with the same text that links to the same page,
        // and no entry lacks a bookmark.
        Assert.Equal(bookmarks.Order(), contents.Order());
        // The appendices and their sections stand last among them, with the letters of their headings.
        Assert.Equal(
            ["Appendix A Console command reference", "A.1 Status and settings", "A.2 Filters and history",
                "A.3 Network and system", "A.4 Example: a weekday schedule", "Appendix B Glossary", "Appendix C Index"],
            bookmarks.Select(b => b.Title).SkipWhile(b => char.IsDigit(b[0])));
        Assert.True(contents.Count >= 40, $"Only {contents.Count} contents entries.");
        // Every contents entry prints a page number, and each cross-reference prints one after
        // its section number: a page number that is typed and not a reference is not a link, so it
        // is not counted here.
        Assert.True(crossReferences >= 12, $"Only {crossReferences} linked cross-references.");
        // The index holds each term once for each place it was registered on.
        Assert.Equal(
            ["app", "Auto mode", "carbon filter", "child lock", "console", "error codes", "factory reset", "firmware", "firmware",
                "HEPA filter", "Night mode", "pre-filter", "privacy", "service port", "timer", "Wi-Fi"],
            indexed.Order(StringComparer.OrdinalIgnoreCase));
        // Nine chapter numbers in the text: seven in chapter 1's overview, one in the first start
        // steps, one in the Dutch chapter.
        Assert.Equal(9, chapterReferences);
        // The other page numbers in the text are those of the figure and of the command reference.
        Assert.Equal(1, figureReferences);
        Assert.Equal(2, appendixReferences);
        Assert.Equal(2, appendixLetters);
        Assert.Equal(
            ["cleaning-performance", "clearances", "clearances", "error-codes", "fig-exploded-view",
                "fig-exploded-view", "firmware-files", "legend", "tech-data"],
            captionReferences.Order(StringComparer.Ordinal));
        Assert.Equal(["2", "Tabel 2"], clearanceLabels.Order(StringComparer.Ordinal));
        Assert.Equal(contents.Count + crossReferences + indexed.Count + figureReferences + appendixReferences, pageNumbers);
    }

    [Fact]
    public void EveryPrintedCrossReference_namesAHeadingThatExists_andPrintsThePageOfItsAnchor()
    {
        using var json = QpdfJson();
        var objects = Objects(json);
        var dests = NamedDestinations(objects);
        var all = Squash(Text());
        var references = Regex.Matches(all, @"(?:section|paragraaf) (\d+\.\d+), (?:page|pagina) (\w+)");
        Assert.True(references.Count >= 12, $"Only {references.Count} cross-references.");
        foreach (Match m in references)
        {
            var (name, _) = Assert.Single(Sections, s => s.Value.StartsWith(m.Groups[1].Value + " ", StringComparison.Ordinal));
            var page = PageIndexOfDestination(json, objects, dests[name]);
            Assert.Equal(LabelOf(json, page), m.Groups[2].Value);
        }

        // The Dutch chapter's own reference is written in Dutch.
        Assert.Contains("paragraaf 4.5, pagina", all, StringComparison.Ordinal);

        // The two references to the command reference print its letter and its page.
        var commands = LabelOf(json, PageIndexOfDestination(json, objects, dests["commands"]));
        Assert.Equal([$"appendix A, page {commands}", $"appendix A, page {commands}"],
            Regex.Matches(all, @"appendix [A-Z], page \w+").Select(m => m.Value));
    }

    [Fact]
    public void TheErrorTable_spansPages_andRepeatsItsHeaderRow()
    {
        using var json = QpdfJson();
        var objects = Objects(json);
        var first = PageIndexOfDestination(json, objects, NamedDestinations(objects)["error-codes"]);

        Assert.Contains("E101", Text(first + 1), StringComparison.Ordinal);
        var last = first;
        while (!Text(last + 1).Contains("E606", StringComparison.Ordinal))
            last++;
        Assert.InRange(last - first, 1, 3);

        // The header row, drawn again on every page the table continues on.
        for (var page = first; page <= last; page++)
            Assert.Matches(@"Code\s+Meaning\s+What to do", Text(page + 1));

        // All the rows are there, once each: a row starts with its code.
        var codes = Enumerable.Range(first + 1, last - first + 1)
            .SelectMany(p => Lines(p)).Select(l => Regex.Match(l, @"^E[1-6]\d\d ")).Where(m => m.Success)
            .Select(m => m.Value).ToArray();
        Assert.Equal(37, codes.Length);
        Assert.Equal(codes.Distinct(), codes);
    }

    // ── Reproducibility ──────────────────────────────────────────────────────

    [Fact]
    public void TwoRuns_withPinnedTimestampAndId_areByteIdentical()
    {
        var stamp = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var id = Convert.FromHexString("00112233445566778899AABBCCDDEEFF");

        static byte[] Make(DateTimeOffset stamp, byte[] id)
        {
            using var doc = ManualDocument.Build(stamp, id);
            using var ms = new MemoryStream();
            doc.Save(ms);
            return ms.ToArray();
        }

        var one = Make(stamp, id);
        var two = Make(stamp, id);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(one)), Convert.ToHexString(SHA256.HashData(two)));

        // The pinned values are in the file, so the comparison is not between two empty shells; and
        // a different identifier gives different bytes.
        Assert.Contains("00112233445566778899AABBCCDDEEFF", Encoding.ASCII.GetString(one), StringComparison.OrdinalIgnoreCase);
        var other = Make(stamp, Convert.FromHexString("FFEEDDCCBBAA99887766554433221100"));
        Assert.NotEqual(Convert.ToHexString(SHA256.HashData(one)), Convert.ToHexString(SHA256.HashData(other)));
    }

    [Fact]
    public void TwoSeparateProcesses_writeTheBytesOfTheInProcessBuild()
    {
        // The sample's own program, run twice as separate processes, so that a value that differs
        // per process (a randomised string hash, the clock, a process-wide counter) shows. Both
        // files must equal the in-process build with the same default date and identifier.
        var location = typeof(ManualDocument).Assembly.Location;
        var apphost = Path.ChangeExtension(location, OperatingSystem.IsWindows() ? ".exe" : null);
        Assert.True(File.Exists(apphost), $"The sample's launcher {apphost} is not beside its assembly.");

        using var dir = new FontReportSupport.TempDir();
        var hashes = new List<string>();
        for (var i = 0; i < 2; i++)
        {
            var output = dir.Path($"run{i}.pdf");
            using var process = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(apphost, [output])
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                })!;
            // Read beside the wait, so that a child that hangs meets the time limit.
            _ = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            if (!process.WaitForExit(60_000))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail("The sample did not finish.");
            }

            Assert.Equal(0, process.ExitCode);
            hashes.Add(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(output))));
        }

        Assert.Equal(hashes[0], hashes[1]);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(_built.Pdf)), hashes[0]);
    }

    [Fact]
    public void TheMargins_mirror_theInsideIsWiderOnARightHandPage()
    {
        using var json = QpdfJson();
        var objects = Objects(json);
        var chapterOne = PageIndexOfDestination(json, objects, NamedDestinations(objects)["introduction"]) + 1;

        // The left edge of the text on a recto page (odd) is the inner margin and on the verso page
        // after it the outer margin.
        double LeftEdge(int page) => Regex.Matches(
                Run("pdftotext", "-bbox", "-f", page.ToString(CultureInfo.InvariantCulture), "-l",
                    page.ToString(CultureInfo.InvariantCulture), _built.Path, "-"),
                "xMin=\"([0-9.]+)\"")
            .Min(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));

        Assert.Equal(PageGeometry.Inner, LeftEdge(chapterOne), 1);
        Assert.Equal(PageGeometry.Outer, LeftEdge(chapterOne + 1), 1);
    }

    [Fact]
    public void NoPage_holdsAPlaceholder_anIssueNumberOrMarkup()
    {
        // What the library cannot do yet is in the README. A page holds none of it, and no mark of the
        // writer's inline markup that was left unread.
        var all = Squash(Text());
        foreach (var gone in new[] { "laceholder", "orkaround", "[p. ?]", "[[", "]]", "**", "`" })
            Assert.DoesNotContain(gone, all, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"#\d{3}", all);
    }

    [Fact]
    public void ANestedList_drawsItsThreeLevels_eachFurtherIn()
    {
        using var json = QpdfJson();
        var objects = Objects(json);
        var page = PageIndexOfDestination(json, objects, NamedDestinations(objects)["quick-checks"]) + 1;
        var words = Words(page).Words;

        // Where the first word of an item stands, found by the words the item starts with.
        double Left(string start)
        {
            var expected = start.Split(' ');
            var at = Enumerable.Range(0, words.Count - expected.Length + 1)
                .Single(i => words.Skip(i).Take(expected.Length).Select(w => w.Text).SequenceEqual(expected));
            return words[at].X0;
        }

        var levels = new[] { Left("The unit does"), Left("Look at the Filter"), Left("If it blinks,") };
        Assert.Equal(20, levels[1] - levels[0], 1);
        Assert.Equal(20, levels[2] - levels[1], 1);
    }

    [Fact]
    public void TheSpaceAfterACommand_hasTheWidthOfTheTextItIsWrittenIn()
    {
        using var json = QpdfJson();
        var objects = Objects(json);
        var page = PageIndexOfDestination(json, objects, NamedDestinations(objects)["conventions"]) + 1;
        var words = Words(page).Words;

        // "Typewriter text" is set in the 9 point monospace font, where a space is 5.4 points wide. The
        // space after it stands in the body text, whose 10 point font has a space of 2.5 points.
        var at = words.FindIndex(w => w.Text == "Typewriter");
        Assert.Equal(["Typewriter", "text", "is"], words.Skip(at).Take(3).Select(w => w.Text));
        Assert.Equal(5.4, words[at + 1].X0 - words[at].X1, 1);
        Assert.Equal(2.5, words[at + 2].X0 - words[at + 1].X1, 1);
    }

    [Fact]
    public void ALongAddress_isCutAfterASlashOrAHyphen_andReadsBackAsOneWord()
    {
        // Both addresses are wider than their column, so each is cut over lines and written as one word
        // for a reader that extracts the text.
        var addresses = new[] { "aerolith-al-5-firmware-3.3.0-signed.bin", "release-notes.txt" }
            .Select(f => "https://downloads.aerolith.example/al-5/firmware/3.3.0/" + f).ToArray();
        var all = Squash(Text());
        Assert.All(addresses, a => Assert.Contains(a, all, StringComparison.Ordinal));

        // That word hides the cuts from pdftotext. In a copy of the file where the key that holds it has
        // another name of the same length, the pieces show as they are drawn.
        using var json = QpdfJson();
        var objects = Objects(json);
        var page = PageIndexOfDestination(json, objects, NamedDestinations(objects)["firmware-files"]) + 1;
        using var dir = new FontReportSupport.TempDir();
        var plain = dir.Path("plain.pdf");
        Run("qpdf", "--qdf", "--object-streams=disable", _built.Path, plain);
        var file = File.ReadAllText(plain, Encoding.Latin1);
        Assert.Equal(2, Regex.Count(file, "/ActualText"));
        File.WriteAllText(plain, file.Replace("/ActualText", "/PlainText_", StringComparison.Ordinal), Encoding.Latin1);

        var words = Words(page, plain).Words;
        foreach (var address in addresses)
        {
            var pieces = new List<string>();
            foreach (var word in words.Where(w => w.X0 > PageGeometry.Outer + 100))
            {
                if (address.StartsWith(string.Concat(pieces) + word.Text, StringComparison.Ordinal))
                    pieces.Add(word.Text);
            }

            Assert.Equal(address, string.Concat(pieces));
            Assert.True(pieces.Count > 1, $"{address} is not cut.");
            Assert.All(pieces.SkipLast(1), p => Assert.True(p[^1] is '/' or '-', $"\"{p}\" ends at another place."));
        }
    }

    // The code in the documentation is copied from the sample. Each block names the file it is from,
    // and its lines stand there one after another, at any indent.
    [Theory]
    [InlineData("docs/build-a-manual.md", 38)]
    [InlineData("samples/VellumPdf.Samples.Manual/README.md", 1)]
    public void EveryCodeBlockInTheDocumentation_isInTheSample(string document, int count)
    {
        static string[] ReadLines(string path) =>
            File.ReadAllText(Path.Combine(RepositoryRoot, path)).ReplaceLineEndings("\n").Split('\n');

        var lines = ReadLines(document);
        var blocks = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            if (!lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal))
                continue;
            var end = Array.IndexOf(lines, "```", i + 1);
            Assert.True(lines[i] is "```csharp" or "```shell" && end > i, $"{document}, line {i + 1}: an unknown fence.");
            var block = lines[(i + 1)..end];
            var start = i;
            i = end;
            if (lines[start] == "```shell")
                continue;
            var source = Regex.Match(lines[start - 1], @"^<!-- from (\w+\.cs) -->$");
            Assert.True(source.Success, $"{document}, line {start + 1}: the block does not name its file.");
            Assert.NotEmpty(block);
            var code = ReadLines("samples/VellumPdf.Samples.Manual/" + source.Groups[1].Value);
            var found = Enumerable.Range(0, code.Length).Any(at =>
            {
                var indent = code[at].Length - block[0].Length;
                return indent >= 0 && at + block.Length <= code.Length
                    && block.Index().All(l => code[at + l.Index] == (l.Item.Length == 0 ? "" : new string(' ', indent) + l.Item));
            });
            Assert.True(found, $"{document}, line {start + 1}: the block is not in {source.Groups[1].Value}.");
            blocks++;
        }

        Assert.Equal(count, blocks);
    }

    // The page must teach every kind of thing the sample does, so it names each type of Layout that the
    // compiled sample uses.
    [Fact]
    public void TheDocumentationPage_namesEveryLayoutTypeTheSampleUses()
    {
        var page = File.ReadAllText(Path.Combine(RepositoryRoot, "docs/build-a-manual.md"));
        var types = VellumReferences().Where(r => r.Assembly == "VellumPdf.Layout")
            .Select(r => r.Type[(r.Type.LastIndexOf('.') + 1)..]).ToArray();
        Assert.True(types.Length >= 40, $"Only {types.Length} types.");
        Assert.All(types, t => Assert.Matches($@"\b{t}\b", page));
    }

    private static string RepositoryRoot
    {
        get
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(root.FullName, "VellumPdf.slnx")))
                root = root.Parent ?? throw new InvalidOperationException("The repository root was not found.");
            return root.FullName;
        }
    }

    // ── The markup of the sample ─────────────────────────────────────────────

    [Theory]
    [InlineData("Press **Power to start.", "Press **Power to start.")]
    [InlineData("Press *Power to start.", "Press *Power to start.")]
    [InlineData("Type `help to start.", "Type `help to start.")]
    [InlineData("See [[section:first-start.", "See [[section:first-start.")]
    [InlineData("See [[first-start]].", "See [[first-start]].")]
    [InlineData("See [[chapitre:first-start]].", "chapitre")]
    public void MarkupThatIsNotClosedOrNotKnown_isRefused_withTheText(string markup, string named)
    {
        using var doc = new Document();
        var writer = new ManualWriter(doc, new ManualStyles(doc));
        var thrown = Assert.Throws<ArgumentException>(() => writer.P(markup));
        Assert.Contains(named, thrown.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("section")]
    [InlineData("caption")]
    [InlineData("page")]
    public void AReferenceToANameThatNothingHas_isRefusedByTheSave_whichSaysTheName(string kind)
    {
        using var doc = new Document { HeadingNumbering = new HeadingNumbering(), CaptionNumbering = new CaptionNumbering() };
        var writer = new ManualWriter(doc, new ManualStyles(doc));
        writer.Chapter("One", "one");
        writer.P($"See [[{kind}:gone]].");
        var thrown = Assert.Throws<InvalidOperationException>(() => doc.Save(Stream.Null));
        Assert.Contains("\"gone\"", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryCaption_readsInOrder_andStaysNextToWhatItNames()
    {
        // Seventeen tables and one figure, numbered in document order. The two Dutch tables, 2 and 3,
        // have a word of their own and stay in the one count.
        var all = Text();
        var labels = Regex.Matches(all, @"^\s*(Table|Tabel)\s(\d+)\. [A-Z]", RegexOptions.Multiline)
            .Select(m => $"{m.Groups[1].Value} {m.Groups[2].Value}").ToArray();
        Assert.Equal(Enumerable.Range(1, 17).Select(n => $"{(n is 2 or 3 ? "Tabel" : "Table")} {n}"), labels);
        Assert.Contains("Tabel 2. Minimale afstanden", Squash(all), StringComparison.Ordinal);
        Assert.Contains("Tabel 3. Symbolen op het apparaat", Squash(all), StringComparison.Ordinal);
        Assert.Contains("Tabel 2 geeft de minimale afstanden.", Squash(all), StringComparison.Ordinal);
        Assert.Contains("See Table 2.", Squash(all), StringComparison.Ordinal);
        Assert.Contains("Table 1. Legend to Figure 1", Squash(all), StringComparison.Ordinal);
        Assert.Contains("Figure 1. Exploded view of the AL-5", Squash(all), StringComparison.Ordinal);

        // A table's caption stands above its header row on the same page, and the error table, which
        // spans pages, shows it once.
        using var json = QpdfJson();
        var objects = Objects(json);
        var dests = NamedDestinations(objects);
        var errors = PageIndexOfDestination(json, objects, dests["error-codes"]);
        var lines = Lines(errors + 1).ToList();
        Assert.True(lines.FindIndex(l => l.StartsWith("Table 9. Error codes", StringComparison.Ordinal))
            < lines.FindIndex(l => Regex.IsMatch(l, @"^Code Meaning What to do$")));
        Assert.Single(Regex.Matches(all, @"Table\s9\. Error codes"));

        // The figure fills its page: the caption is the one line of body text on it, and it stands
        // below the page's middle and above the footer, so it is not left on a page of its own.
        var figurePage = PageIndexOfDestination(json, objects, dests["fig-exploded-view"]) + 1;
        var (height, words) = Words(figurePage);
        var caption = words.Where(w => w.Text is "Figure" or "1." or "Exploded").ToArray();
        Assert.Equal(3, caption.Length);
        var body = words.Where(w => w.Y0 > 90 && w.Y1 < height - 90).ToArray();
        Assert.Equal(["Figure", "1.", "Exploded", "view", "of", "the", "AL-5"], body.OrderBy(w => w.X0).Select(w => w.Text));
        Assert.All(body, w => Assert.InRange(w.Y0, height * 0.8, height - 90));

        // Tagged: a table's caption is the first child of its Table, and the figure's is the element
        // after the Figure. The error table spans pages and is one Table, so there are seventeen
        // tables with a caption, one figure with one, and eighteen Caption elements in all.
        static string[] Kids(JsonElement v) => !v.TryGetProperty("/K", out var k) ? []
            : (k.ValueKind == JsonValueKind.Array ? k.EnumerateArray().ToArray() : new[] { k })
                .Select(e => e.ValueKind == JsonValueKind.String ? e.GetString()! : "")
                .Where(e => e.EndsWith(" R", StringComparison.Ordinal)).ToArray();
        string Kind(string reference) => Value(objects, reference).GetProperty("/S").GetString()!;
        var tableCaptions = 0;
        var figureCaptions = 0;
        foreach (var entry in objects.EnumerateObject())
        {
            if (!entry.Value.TryGetProperty("value", out var v) || v.ValueKind != JsonValueKind.Object
                || !v.TryGetProperty("/S", out var type))
                continue;
            var kids = Kids(v);
            if (type.GetString() == "/Table" && kids.Length > 0 && Kind(kids[0]) == "/Caption")
                tableCaptions++;
            if (type.GetString() == "/Figure")
            {
                var siblings = Kids(Value(objects, v.GetProperty("/P").GetString()!));
                var at = Array.IndexOf(siblings, entry.Name["obj:".Length..]);
                Assert.True(at >= 0 && at + 1 < siblings.Length && Kind(siblings[at + 1]) == "/Caption",
                    "The element after the Figure is not its Caption.");
                figureCaptions++;
            }
        }

        Assert.Equal(17, tableCaptions);
        Assert.Equal(1, figureCaptions);
        Assert.Equal(17, CountStructure(objects, "/Table"));
        Assert.Equal(18, CountStructure(objects, "/Caption"));

        // The two Dutch captions are those of tables 2 and 3: read in the order of the tag tree, the
        // paragraph in the caption of these two declares nl-NL, and no other does.
        var captionLanguages = new List<string?>();
        ReadCaptionLanguages(RootDictionary(objects).GetProperty("/StructTreeRoot").GetString()!);
        Assert.Equal(Enumerable.Range(1, 17).Select(n => n is 2 or 3 ? "u:nl-NL" : null), captionLanguages);

        void ReadCaptionLanguages(string reference)
        {
            var element = Value(objects, reference);
            if (element.TryGetProperty("/S", out var elementType) && elementType.GetString() == "/Table")
            {
                var paragraph = Assert.Single(Kids(Value(objects, Kids(element)[0])));
                Assert.Equal("/P", Kind(paragraph));
                captionLanguages.Add(Value(objects, paragraph).TryGetProperty("/Lang", out var language)
                    ? language.GetString()
                    : null);
            }

            foreach (var kid in Kids(element))
                ReadCaptionLanguages(kid);
        }
    }

    private static int CountStructure(JsonElement objects, string type) => objects.EnumerateObject()
        .Count(o => o.Value.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.Object
            && v.TryGetProperty("/S", out var s) && s.GetString() == type);

    // ── The sample reaches VellumPdf through the Layout API only ─────────────

    // Read from the compiled assembly, not the source. A using alias, a global using, a type named
    // through var and code that a source generator wrote all leave a type reference in the
    // metadata, where a search of the source for a name would miss them or match a comment.
    private static HashSet<(string Assembly, string Type)> VellumReferences()
    {
        using var stream = File.OpenRead(typeof(ManualDocument).Assembly.Location);
        using var pe = new PEReader(stream);
        var md = pe.GetMetadataReader();
        var set = new HashSet<(string, string)>();
        foreach (var handle in md.TypeReferences)
        {
            var reference = md.GetTypeReference(handle);
            if (reference.ResolutionScope.Kind != HandleKind.AssemblyReference)
                continue;
            var assembly = md.GetString(md.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope).Name);
            if (!assembly.StartsWith("VellumPdf", StringComparison.Ordinal))
                continue;
            set.Add((assembly, md.GetString(reference.Namespace) + "." + md.GetString(reference.Name)));
        }

        return set;
    }

    [Fact]
    public void TheSample_namesNoRendererCanvasOrPdfDocument()
    {
        var refs = VellumReferences();
        Assert.Equal(
            ["VellumPdf.Fonts.Standard14", "VellumPdf.Kernel", "VellumPdf.Layout"],
            refs.Select(r => r.Assembly).Distinct().Order(StringComparer.Ordinal));

        // Those three are how the sample would leave the Layout API. IRenderer is how it would add
        // an element Layout does not have, PdfCanvas how it would draw one, PdfDocument how it
        // would build the file without Layout. Nothing in the Rendering namespace is a type to name
        // either: those are the renderers behind the elements.
        string?[] types = [typeof(IRenderer).FullName, typeof(PdfCanvas).FullName, typeof(PdfDocument).FullName,
            typeof(DrawContext).FullName, typeof(LayoutContext).FullName];
        var forbidden = refs.Where(r =>
            types.Contains(r.Type)
            || r.Type.StartsWith("VellumPdf.Layout.Rendering.", StringComparison.Ordinal)).ToArray();
        Assert.Empty(forbidden);

        // No type of the sample implements an interface of the Layout.Core namespace.
        var sample = typeof(ManualDocument).Assembly;
        Assert.DoesNotContain(sample.GetTypes(), t => t.GetInterfaces()
            .Any(i => i.Namespace == "VellumPdf.Layout.Core"));
    }

    [Fact]
    public void TheKernelTypesTheSampleTouches_arePinned()
    {
        // Five are types Layout's own public members take or return: PdfConformance,
        // PdfDocumentInfo, PdfRectangle, PdfPageLabelStyle and EmbeddedFontHandle. PageSize (the A4
        // value) and Standard14 (which bundled face to ask for) make values for them. A change to
        // this list is a change to what a Layout-only program must reach for (#706).
        var kernel = VellumReferences()
            .Where(r => r.Assembly == "VellumPdf.Kernel")
            .Select(r => r.Type)
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
            [
                "VellumPdf.Document.PageSize",
                "VellumPdf.Document.PdfConformance",
                "VellumPdf.Document.PdfDocumentInfo",
                "VellumPdf.Document.PdfPageLabelStyle",
                "VellumPdf.Document.PdfRectangle",
                "VellumPdf.Fonts.EmbeddedFontHandle",
                "VellumPdf.Fonts.Standard14",
            ],
            kernel);
    }
}
