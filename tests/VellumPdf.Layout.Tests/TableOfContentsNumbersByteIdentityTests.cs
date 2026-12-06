// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A document without <see cref="Document.HeadingNumbering"/> writes the bytes it wrote before a
/// table of contents line printed the heading's number. Each shape below was saved by the build of
/// origin/main at 0d9daf4b, before the change, and its SHA-256 recorded here; the page size,
/// timestamp and document id are fixed by <see cref="GeneratedContentsSupport.Page"/>, so the bytes
/// repeat.
/// </summary>
public sealed class TableOfContentsNumbersByteIdentityTests
{
    private static Document Shape(string name)
    {
        var doc = Page();
        static Heading H(string title, int level, string? bookmark = null, bool inContents = true, string? anchor = null) =>
            new(title, Helv(15)) { Level = level, BookmarkTitle = bookmark, InContents = inContents, Anchor = anchor };

        switch (name)
        {
            case "before-depth3":
                doc.Add(new Heading("Contents", Helv(18)) { InContents = false });
                doc.Add(new TableOfContents { EntryStyle = Entry });
                doc.Add(new PageBreak());
                doc.Add(H("Alpha", 0));
                doc.Add(H("Alpha one", 1));
                doc.Add(H("Alpha one one", 2));
                doc.Add(new PageBreak());
                doc.Add(H("Beta", 0, anchor: "beta"));
                doc.Add(H("Beta four", 3));
                break;
            case "after-depth3":
                doc.Add(H("Alpha", 0));
                doc.Add(H("Alpha one", 1));
                doc.Add(new PageBreak());
                doc.Add(H("Beta", 0));
                doc.Add(new PageBreak());
                doc.Add(new Heading("Contents", Helv(18)) { InContents = false });
                doc.Add(new TableOfContents { EntryStyle = Entry });
                break;
            case "depth1":
                doc.Add(new TableOfContents { Depth = 1, EntryStyle = Entry });
                doc.Add(new PageBreak());
                doc.Add(H("Alpha", 0));
                doc.Add(H("Alpha one", 1));
                doc.Add(H("Beta", 0));
                break;
            case "depth2":
                doc.Add(new TableOfContents { Depth = 2, EntryStyle = Entry });
                doc.Add(new PageBreak());
                doc.Add(H("Alpha", 0));
                doc.Add(H("Alpha one", 1));
                doc.Add(H("Alpha one one", 2));
                doc.Add(H("Beta", 0));
                break;
            case "bookmark-title":
                doc.Add(new TableOfContents { EntryStyle = Entry });
                doc.Add(new PageBreak());
                doc.Add(H("Alpha", 0, bookmark: "Alpha as bookmarked"));
                doc.Add(H("Alpha one", 1));
                doc.Add(H("Beta", 0, bookmark: "Beta as bookmarked"));
                break;
            case "in-contents-false":
                doc.Add(new TableOfContents { EntryStyle = Entry });
                doc.Add(new PageBreak());
                doc.Add(H("Alpha", 0));
                doc.Add(H("Hidden", 1, inContents: false));
                doc.Add(H("Beta", 0));
                break;
            case "added-twice":
                var twice = H("Twice", 0);
                doc.Add(new TableOfContents { EntryStyle = Entry });
                doc.Add(new PageBreak());
                doc.Add(twice);
                doc.Add(new PageBreak());
                doc.Add(H("Other", 0));
                doc.Add(twice);
                break;
            case "level-styles":
                doc.Add(new TableOfContents { LevelStyles = [Helv(13), Helv(11)], IndentPerLevel = 20 });
                doc.Add(new PageBreak());
                doc.Add(H("Alpha", 0));
                doc.Add(H("Alpha one", 1));
                doc.Add(H("Beta", 0));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(name), name, null);
        }

        return doc;
    }

    private static readonly Dictionary<string, string> Recorded = new(StringComparer.Ordinal)
    {
        ["before-depth3"] =
            "6667CD052008B8C46A29E683B6DD753E073DECAE0DA36F4EFA4575D185C2C403",
        ["after-depth3"] =
            "AD74B9CB905FD770E5EDC057AD1C725E95959822AA240D4239F2005BE193A469",
        ["depth1"] =
            "B29553D4853364DB722458939D5247DEC83A78525D586CA8BCA9224D05E5E413",
        ["depth2"] =
            "79C72374D40720EEEDAD028BFB4DF49D2D3A900A34A9548AF3763CFC23D7D388",
        ["bookmark-title"] =
            "A28D2F56D9B0B4BCE7FD5C92F2823C6AEBED45A73524048FA7AC879975058A89",
        ["in-contents-false"] =
            "22FE96BB4E24509C53D928B7140B0C25D173079815F195D815AFAC4430DD6507",
        ["added-twice"] =
            "19E284A55133AFF63CFBA3F3494B6EA682CB0DC15F331201B7082FC73B2F4ABD",
        ["level-styles"] =
            "E31F08575332CE8D0C45C88822040384BE59EBE2C31C03B8CDC7131D91E54697",
    };

    public static TheoryData<string> Names() => [.. Recorded.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public void ADocumentWithoutNumbering_writesTheBytesItWroteBefore(string name)
    {
        using var doc = Shape(name);
        var pdf = Save(doc);

        // The shape holds a table of contents with lines: the file names the destination of a
        // heading, so the hash below is not the hash of a file that dodges the table.
        Assert.Contains("/Dests", System.Text.Encoding.Latin1.GetString(pdf), StringComparison.Ordinal);

        var actual = Convert.ToHexString(SHA256.HashData(pdf));
        Assert.True(Recorded[name] == actual, $"{name}: the file hashes to {actual}, recorded {Recorded[name]}");
    }
}
