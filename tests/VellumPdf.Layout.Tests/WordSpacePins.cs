// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// What the space at the end of a word (#588) leaves alone. The hashes were recorded before it was
/// written: the whole file for a document that is not tagged, and for a tagged one the page count
/// and every <c>Tm</c>, <c>Td</c>, <c>Tw</c> and <c>re</c> operand, without the <c>Tm</c> of a lone
/// space that was a string of its own.
/// </summary>
public sealed partial class WordSpacePins
{
    private const string Words = "alpha beta gamma delta epsilon zeta eta theta iota kappa lambda mu nu xi omicron pi rho";

    private static readonly (string Name, PdfConformance Claim, bool Tagged)[] Modes =
    [
        ("none", PdfConformance.None, false),
        ("2b", PdfConformance.PdfA2b, false),
        ("2u", PdfConformance.PdfA2u, false),
        ("tagged", PdfConformance.None, true),
        ("2a", PdfConformance.PdfA2a, false),
        ("ua1", PdfConformance.PdfUA1, false),
    ];

    private static void Build(Document doc, string shape)
    {
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        var plain = new TextStyle { FontRef = font, FontSize = 11 };
        var large = new TextStyle { FontRef = font, FontSize = 15 };
        switch (shape)
        {
            case "wrapped":
                doc.Add(new Paragraph(Words + "\nsecond line\n\nfourth line", plain));
                break;
            case "justified":
                doc.Add(new Paragraph([new TextRun(Words + " ", plain), new TextRun("large words here ", large), new TextRun(Words, plain)]) { Alignment = HorizontalAlignment.Justify });
                break;
            case "justified-standard14":
                doc.Add(new Paragraph(Words + " " + Words) { Alignment = HorizontalAlignment.Justify });
                break;
            case "cut":
                doc.Add(new Paragraph("supercalifragilisticexpialidociousness next " + new string('d', 40) + "-eeeee/ffff last", plain));
                break;
            case "centred":
                doc.Add(new Paragraph(Words, plain) { Alignment = HorizontalAlignment.Center });
                doc.Add(new Paragraph(Words, plain) { Alignment = HorizontalAlignment.Right });
                break;
            case "heading":
                doc.Add(new Heading(Words, plain) { Level = 0 });
                break;
            case "list":
                var list = new ListElement(ListStyle.OrderedDecimal);
                list.Add(new ListItem(Words, plain));
                list.Add(new ListItem("short", plain));
                doc.Add(list);
                break;
            case "note":
                doc.Add(new NoteBlock().Add(new Paragraph(Words, plain)));
                break;
            case "contents":
                doc.Add(new TableOfContents { EntryStyle = plain });
                doc.Add(new Heading("chapter one with a title that is long enough to wrap onto another line", plain) { Level = 0 });
                break;
            case "tabs":
                doc.Add(new Paragraph("title\t12\nalpha\tbeta gamma", plain) { TabStops = [new TabStop(120, TabAlignment.Right, TabLeader.Dots)] });
                break;
            case "cell":
                var table = new TableElement { DefaultCellStyle = plain }.SetColumnWidths(90, 90);
                table.AddRow(isHeader: true).AddCell("a header of several words").AddCell("supercalifragilisticexpialidocious");
                table.AddRow().AddCell(Words).AddCell(new Cell("centred " + Words) { Alignment = HorizontalAlignment.Center });
                doc.Add(table);
                break;
            case "cell-runs":
                var runs = new TableElement { DefaultCellStyle = plain }.SetColumnWidths(120);
                runs.AddRow().AddCell(new Cell([new TextRun(Words + " ", plain), new TextRun("large words here ", large), new TextRun(Words, plain)]));
                doc.Add(runs);
                break;
            case "preformatted":
                // No space in the long line: under 2a a cut just before one moves the next line.
                doc.Add(new Preformatted(Words.Replace(' ', '-') + "\n  indented line  \n\nlast " + string.Concat(Enumerable.Repeat("abcdefghij\n", 30)), plain));
                break;
            case "pages":
                for (var i = 0; i < 6; i++)
                    doc.Add(new Paragraph(Words + " " + Words, plain) { Alignment = i % 2 == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Justify });
                break;
        }
    }

    private static byte[] Render(string shape, PdfConformance claim, bool tagged)
    {
        using var doc = NewDocument(claim);
        if (tagged) doc.Tagged = true;
        doc.PageSize = new PdfRectangle(0, 0, 220, 300);
        doc.Margins = new EdgeInsets(20);
        Build(doc, shape);
        return Save(doc);
    }

    private static string Positions(byte[] pdf)
    {
        var lines = PdfTestUtil.DecompressAllFlatStreams(pdf).Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        var kept = new List<string>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (!Positioning().IsMatch(lines[i])) continue;
            var next = i + 1 < lines.Count ? lines[i + 1] : string.Empty;
            if (lines[i].EndsWith(" Tm", StringComparison.Ordinal) && next is "<0003> Tj" or "( ) Tj") continue;
            kept.Add(lines[i]);
        }

        var pages = Page().Count(System.Text.Encoding.Latin1.GetString(pdf));
        return pages + "\n" + string.Join('\n', kept);
    }

    [Theory]
    [InlineData("wrapped")]
    [InlineData("justified")]
    [InlineData("justified-standard14")]
    [InlineData("cut")]
    [InlineData("centred")]
    [InlineData("heading")]
    [InlineData("list")]
    [InlineData("note")]
    [InlineData("contents")]
    [InlineData("tabs")]
    [InlineData("pages")]
    [InlineData("cell")]
    [InlineData("cell-runs")]
    [InlineData("preformatted")]
    public void TheSpaceAtTheEndOfAWordMovesNothing(string shape)
    {
        var actual = new System.Text.StringBuilder();
        foreach (var (name, claim, tagged) in Modes)
        {
            // PDF/UA-1 refuses a generated table of contents.
            if (shape == "contents" && claim == PdfConformance.PdfUA1) continue;

            var pdf = Render(shape, claim, tagged);
            var hash = tagged || claim is PdfConformance.PdfA2a or PdfConformance.PdfUA1
                ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.Latin1.GetBytes(Positions(pdf))))
                : PlacementLoopSupport.NormalisedSha256(pdf, foldToUnicodeLineEnds: true);
            actual.Append(name).Append(' ').Append(hash[..16]).Append(';');
        }

        Assert.True(Pins.TryGetValue(shape, out var pinned) && pinned == actual.ToString(), $"computed [\"{shape}\"] = \"{actual}\",");
    }

    [GeneratedRegex(@" (Tm|Td|TD|Tw|re)$")]
    private static partial Regex Positioning();

    [GeneratedRegex(@"/Type /Page\b")]
    private static partial Regex Page();

    private static readonly Dictionary<string, string> Pins = new(StringComparer.Ordinal)
    {
        ["preformatted"] = "none 5C0ABE373553E998;2b D9C991EE2A6A7624;2u 034108E821768D6A;tagged F02607FC7B2CAF8F;2a F02607FC7B2CAF8F;ua1 F02607FC7B2CAF8F;",
        ["wrapped"] = "none 00F6B86E0159BB00;2b 67443A8BDA8BE23F;2u 9B69E07F7D76148D;tagged E9EBCD0D065D71B1;2a E9EBCD0D065D71B1;ua1 E9EBCD0D065D71B1;",
        ["justified"] = "none EBF3E17EC943958C;2b 65D3413B60AABBF5;2u 3EBD0B43AE98261E;tagged 6BD530C5632FE564;2a 6BD530C5632FE564;ua1 6BD530C5632FE564;",
        ["justified-standard14"] = "none E36B8EBF935A1056;2b 4633022CE6668E7F;2u 2BA271DDE3B33BAF;tagged 5E7BD2A34910BA6C;2a 5E7BD2A34910BA6C;ua1 5E7BD2A34910BA6C;",
        ["cut"] = "none FEAEC6A503011E5D;2b 2FF8DE69ADBD48C0;2u 56A12E83B5959DE2;tagged EC58AC49E5E97DAC;2a EC58AC49E5E97DAC;ua1 EC58AC49E5E97DAC;",
        ["centred"] = "none 99A0B4E9F9DDDE10;2b 04DE94E7FA2318FD;2u 8A0C739EB26C2895;tagged B413B5A5A827CC07;2a B413B5A5A827CC07;ua1 B413B5A5A827CC07;",
        ["heading"] = "none 4F90E8265DA745FC;2b F1BE57C13D6D34A1;2u 91600DD30063A138;tagged 8FA3BFF7EC8F09B9;2a 8FA3BFF7EC8F09B9;ua1 8FA3BFF7EC8F09B9;",
        ["list"] = "none 837CA3D3C967BA9B;2b 34030AABC00E520C;2u FD7F914A4F641C36;tagged CB6AF8239881686E;2a CB6AF8239881686E;ua1 CB6AF8239881686E;",
        ["note"] = "none 6D5B0C23A6E3B3B5;2b D7752004D69E239D;2u 070122D8737F103C;tagged 8FA3BFF7EC8F09B9;2a 8FA3BFF7EC8F09B9;ua1 8FA3BFF7EC8F09B9;",
        ["contents"] = "none B146D231009AB5C4;2b 80BFA30E3E3BE052;2u 652FEF4CBF58DB73;tagged 1FDE0996A37A1815;2a 1FDE0996A37A1815;",
        ["tabs"] = "none 551B07A4DA511E3F;2b 24FE239D184688C6;2u D3FDAC130DABBA00;tagged 9EC930CC869FE2A7;2a 9EC930CC869FE2A7;ua1 9EC930CC869FE2A7;",
        ["cell"] = "none 9034C9AB0351CB4B;2b C8C7187384F5110D;2u 105B9CF84DC8122F;tagged 5F3F33402FCCD5F8;2a 5F3F33402FCCD5F8;ua1 5F3F33402FCCD5F8;",
        ["cell-runs"] = "none 6BCE3011CE1CDBAB;2b B8E9EEF8C737AB6F;2u D440E598082C878D;tagged 14030B7DC2535FF5;2a 14030B7DC2535FF5;ua1 14030B7DC2535FF5;",
        ["pages"] = "none 9D83D999F9268458;2b C6B0B65FBE37E489;2u FC5C6DFC7C6694C6;tagged C699EC1B5FAA12D2;2a C699EC1B5FAA12D2;ua1 C699EC1B5FAA12D2;",
    };
}
