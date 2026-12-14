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
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "DBBB7C9F39551DA1B0479B815AF02842A857B91A05AC7040049EEFCA7311DEF0",
        ["after-depth3"] =
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "B5E118EAAD6F03D66353248A6DD93912A3766A4D39C9149145234ECCE5BA7776",
        ["depth1"] =
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "0D140192E097480222F02B4C96831B40B7D978E064F9B9516B46B1F67B7FB6B0",
        ["depth2"] =
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "4A0149999859D4137DA91180AD9B415A67B70B8463EE708CE765CF5779CC0A57",
        ["bookmark-title"] =
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "5450523393F42DDD529F0D7792624CEA827E7EF9BDC66722AE215BD930F0F8B2",
        ["in-contents-false"] =
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "FB711B755EBDD78914E1D70F00722A2F5A7B06B93F35641B1E514B613A89F4CF",
        ["added-twice"] =
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "DFBEDFAEFC8AB1AE76792C2DF361C034FF017FFD30B99DA1DB8AAF0A68CE09AA",
        ["level-styles"] =
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "890F45011D54196205DD31A0856C02497DD491E595172EFA91054EB1E9BE3F75",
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
