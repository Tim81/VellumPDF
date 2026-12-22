// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Documents whose save the claim reports (#767, #748, #749) must not change, and the way a test
/// reads what a save did: the SHA-256 of the bytes it wrote, or the exception it threw. The
/// expected outcome of each was recorded on a detached checkout of 7c873852, before the reports
/// existed, with these two files copied in unchanged.
/// </summary>
internal static class ClaimReportBaseCases
{
    internal const int ChainLength = 100_000;
    internal const int SharedLevels = 40;

    internal static string Outcome(Document doc)
    {
        try
        {
            return "saved " + ClaimReportSupport.Sha256(ClaimReportSupport.Save(doc));
        }
        catch (Exception ex)
        {
            var text = ex.Message.Length > 100 ? ex.Message[..100] : ex.Message;
            return $"{ex.GetType().Name}: {text}";
        }
    }

    private static Document With(PdfConformance claim, string? language, string? subject, bool nested, Action<Document, TextStyle> add)
    {
        var (doc, style) = ClaimReportSupport.Headings(claim);
        doc.Language = language;
        doc.Info.Subject = subject;
        doc.DrawNestedListLevels = nested;
        add(doc, style);
        return doc;
    }

    internal static Document Build(string name, PdfConformance claim, bool nested) => name switch
    {
        "item that is its own child" => With(claim, "en-US", null, nested, (d, s) =>
        {
            var item = new ListItem("a", s) { Language = "en" };
            item.AddChild(item);
            d.Add(new ListElement(ListStyle.Unordered, [item]) { DefaultStyle = s });
        }),
        "two items that are each other's child" => With(claim, "en-US", null, nested, (d, s) =>
        {
            var a = new ListItem("a", s) { Language = "en" };
            var b = new ListItem("b", s) { Language = "en" };
            a.AddChild(b);
            b.AddChild(a);
            d.Add(new ListElement(ListStyle.Unordered, [a]) { DefaultStyle = s });
        }),
        "chain of 100000 items" => With(claim, "en-US", null, nested, (d, s) =>
        {
            var top = new ListItem("0", s) { Language = "en" };
            var last = top;
            for (var i = 1; i < ChainLength; i++)
            {
                var next = new ListItem("n", s) { Language = "en" };
                last.AddChild(next);
                last = next;
            }

            d.Add(new ListElement(ListStyle.Unordered, [top]) { DefaultStyle = s });
        }),
        "40 levels of two items sharing both children" => With(claim, "en-US", null, nested, (d, s) =>
        {
            var level = new[] { new ListItem("a", s) { Language = "en" }, new ListItem("b", s) { Language = "en" } };
            var top = level;
            for (var l = 1; l < SharedLevels; l++)
            {
                var next = new[] { new ListItem("a", s) { Language = "en" }, new ListItem("b", s) { Language = "en" } };
                foreach (var parent in level)
                {
                    foreach (var child in next)
                        parent.AddChild(child);
                }

                level = next;
            }

            d.Add(new ListElement(ListStyle.Unordered, top) { DefaultStyle = s });
        }),
        "list item with a language that is not a tag" => With(claim, "en-US", null, nested, (d, s) =>
            d.Add(new ListElement(ListStyle.Unordered, [new ListItem("i", s) { Language = "en_US" }]) { DefaultStyle = s })),
        "list item, no document language" => With(claim, null, null, nested, (d, s) =>
            d.Add(new ListElement(ListStyle.Unordered, [new ListItem("i", s)]) { DefaultStyle = s })),
        "cell with a language that is not a tag" => With(claim, "en-US", null, nested, (d, s) =>
        {
            var t = new TableElement { DefaultCellStyle = s }.SetColumnWidths(100);
            t.AddRow().AddCell(new Cell("c") { Language = "x y" });
            d.Add(t);
        }),
        "note paragraph with a language that is not a tag" => With(claim, "en-US", null, nested, (d, s) =>
            d.Add(new NoteBlock().Add(new Paragraph("n", s) { Language = "en-" }))),
        "anchored paragraph with a language that is not a tag" => With(claim, "en-US", null, nested, (d, s) =>
            d.Add(new AnchoredBlock(100).Add(new Paragraph("a", s) { Language = "abcdefghi" }))),
        "image with alternate text and a subject, no document language" => With(claim, null, "A subject", nested, (d, s) =>
            d.Add(new LayoutImage(ImageFixtures.Png()) { AltText = "a red square" })),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };
}
