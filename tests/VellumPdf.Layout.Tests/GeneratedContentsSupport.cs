// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Reader;
using VellumPdf.TestSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// What the table of contents and index tests read back from a saved file: the named destinations
/// with their pages, the link annotations with the page that holds them, and the text of each page.
/// </summary>
internal static class GeneratedContentsSupport
{
    internal static readonly TextStyle Entry = new() { Font = Standard14.Helvetica, FontSize = 11 };

    internal static TextStyle Helv(double size) => new() { Font = Standard14.Helvetica, FontSize = size };

    /// <summary>A 300 x 400 page with 10 pt margins: a content area 280 x 380 pt.</summary>
    internal static Document Page() => new()
    {
        PageSize = new PdfRectangle(0, 0, 300, 400),
        Margins = new EdgeInsets(10),
        Timestamp = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero),
        DocumentId = new byte[16],
    };

    internal static byte[] Save(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>The text of each page, with runs of white space as one space.</summary>
    internal static string[] PageTexts(byte[] pdf)
    {
        using var reader = PdfReader.Open(pdf);
        var result = new string[reader.PageCount];
        for (var i = 0; i < result.Length; i++)
            result[i] = Regex.Replace(reader.GetPage(i).ExtractText().Text, @"\s+", " ").Trim();
        return result;
    }

    private static string Flat(byte[] pdf) => Regex.Replace(Encoding.Latin1.GetString(pdf), @"\s+", " ");

    private static Dictionary<int, int> PageObjects(string text)
    {
        var kids = Regex.Match(text, @"/Kids \[([^\]]*)\]").Groups[1].Value;
        var pageOf = new Dictionary<int, int>();
        foreach (Match kid in Regex.Matches(kids, @"(\d+) 0 R"))
            pageOf[int.Parse(kid.Groups[1].Value, CultureInfo.InvariantCulture)] = pageOf.Count;
        return pageOf;
    }

    /// <summary>Each named destination and the 0-based page it is on, read from the file text.</summary>
    internal static Dictionary<string, int> Dests(byte[] pdf)
    {
        var text = Flat(pdf);
        var pageOf = PageObjects(text);
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        var names = Regex.Match(text, @"/Dests << /Names \[(.*?)\]").Groups[1].Value;
        foreach (Match pair in Regex.Matches(names, @"\(([^)]*)\) (\d+) 0 R"))
        {
            var obj = Regex.Match(
                text, @"(?<![0-9])" + pair.Groups[2].Value + @" 0 obj \[(\d+) 0 R /XYZ (\S+) (\S+) null\] endobj");
            Assert.True(obj.Success, $"destination object {pair.Groups[2].Value} for '{pair.Groups[1].Value}'");
            result[pair.Groups[1].Value] = pageOf[int.Parse(obj.Groups[1].Value, CultureInfo.InvariantCulture)];
        }

        return result;
    }

    /// <summary>
    /// Each link annotation's named destination, with the 0-based page whose <c>/Annots</c> holds it
    /// and its left edge, in page order.
    /// </summary>
    internal static List<(int Page, string Dest, double X0)> PageLinks(byte[] pdf)
    {
        var text = Flat(pdf);
        var pageOf = PageObjects(text);
        var links = new Dictionary<int, (string Dest, double X0)>();
        foreach (Match obj in Regex.Matches(text, @"(?<![0-9])(\d+) 0 obj (<<.*?>>) endobj"))
        {
            var body = obj.Groups[2].Value;
            if (!body.Contains("/Subtype /Link", StringComparison.Ordinal)) continue;
            var dest = Regex.Match(body, @"/Dest \((?<d>[^)]*)\)");
            var rect = Regex.Match(body, @"/Rect \[(?<x0>-?[\d.]+) ");
            if (!dest.Success || !rect.Success) continue;
            links[int.Parse(obj.Groups[1].Value, CultureInfo.InvariantCulture)] = (
                dest.Groups["d"].Value, double.Parse(rect.Groups["x0"].Value, CultureInfo.InvariantCulture));
        }

        var result = new List<(int, string, double)>();
        foreach (Match page in Regex.Matches(text, @"(?<![0-9])(\d+) 0 obj << /Type /Page /Parent (?:(?!endobj).)*?/Annots \[(?<annots>[^\]]*)\]"))
        {
            var number = int.Parse(page.Groups[1].Value, CultureInfo.InvariantCulture);
            if (!pageOf.TryGetValue(number, out var index)) continue;
            foreach (Match annot in Regex.Matches(page.Groups["annots"].Value, @"(\d+) 0 R"))
                if (links.TryGetValue(int.Parse(annot.Groups[1].Value, CultureInfo.InvariantCulture), out var link))
                    result.Add((index, link.Dest, link.X0));
        }

        return [.. result.OrderBy(l => l.Item1)];
    }

    /// <summary>The page, 0-based, whose text holds <paramref name="needle"/> first.</summary>
    internal static int PageHolding(string[] pages, string needle)
    {
        for (var i = 0; i < pages.Length; i++)
            if (pages[i].Contains(needle, StringComparison.Ordinal)) return i;
        throw new Xunit.Sdk.XunitException($"no page holds '{needle}': {string.Join(" | ", pages)}");
    }

    /// <summary>
    /// What <c>qpdf --json</c> says about the links of a saved file: each link annotation's page
    /// (0-based, in page order) and the page its named destination is on. Skips the test when
    /// qpdf is unavailable and no gate demands it.
    /// </summary>
    internal static List<(int Page, string Name, int DestPage)> QpdfLinkTargets(byte[] pdf)
    {
        using var dir = new FontReportSupport.TempDir();
        var path = dir.Path("links.pdf");
        File.WriteAllBytes(path, pdf);
        if (!ExternalTool.TryRun(
                "qpdf", ["--json=latest", "--json-key=qpdf", "--json-key=pages", path],
                out var exit, out var stdout, out var stderr, out var timedOut))
            OracleGate.Unavailable("qpdf");
        Assert.False(timedOut);
        Assert.True(exit == 0, $"qpdf --json exit {exit}: {stderr}");

        using var json = JsonDocument.Parse(stdout);
        var objects = json.RootElement.GetProperty("qpdf")[1];
        JsonElement Value(string reference) => objects.GetProperty($"obj:{reference}").GetProperty("value");

        var pageRefs = json.RootElement.GetProperty("pages").EnumerateArray()
            .Select(p => p.GetProperty("object").GetString()!).ToList();
        var root = Value(objects.GetProperty("trailer").GetProperty("value").GetProperty("/Root").GetString()!);
        var names = root.GetProperty("/Names").GetProperty("/Dests").GetProperty("/Names").EnumerateArray().ToList();
        var destPage = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i + 1 < names.Count; i += 2)
        {
            var destination = Value(names[i + 1].GetString()!);
            destPage[names[i].GetString()!.Substring(2)] = pageRefs.IndexOf(destination[0].GetString()!);
        }

        var result = new List<(int, string, int)>();
        for (var page = 0; page < pageRefs.Count; page++)
        {
            if (!Value(pageRefs[page]).TryGetProperty("/Annots", out var annots)) continue;
            foreach (var annot in annots.EnumerateArray())
            {
                var value = Value(annot.GetString()!);
                if (value.GetProperty("/Subtype").GetString() != "/Link") continue;
                var name = value.GetProperty("/Dest").GetString()!.Substring(2);
                result.Add((page, name, destPage[name]));
            }
        }

        return result;
    }
}
