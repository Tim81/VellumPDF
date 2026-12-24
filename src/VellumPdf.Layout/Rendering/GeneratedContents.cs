// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// Builds what the generated elements print from the elements of the document, and refuses before
/// any layout what those elements alone decide. A table of contents is made from the headings of
/// the document, so it can only be built once every element has been added; the save does that here,
/// before the navigation walk, which then reads the lines like any paragraph.
/// </summary>
/// <remarks>
/// The walk is repeatable: a save refused after this ran leaves the document saveable, and the next
/// save builds the lines again from what the document holds then. A document that adds neither
/// element costs one pass over its renderers.
/// </remarks>
internal static class GeneratedContents
{
    /// <summary>
    /// Refuses a generated element under a PDF/UA-1 claim, then builds the lines of each table of
    /// contents and index, and names a destination for each heading a table lists. Throws
    /// <see cref="InvalidOperationException"/>, naming the element, for the refusals the elements
    /// document. With <paramref name="numbering"/>, a line of a table of contents prints its
    /// heading's number.
    /// </summary>
    internal static void Prepare(
        IReadOnlyList<IRenderer> renderers, LayoutBox contentArea, PdfConformance claim,
        HeadingNumbering? numbering = null)
    {
        var any = false;
        for (var i = 0; i < renderers.Count && !any; i++)
            any = renderers[i] is TableOfContentsRenderer or IndexRenderer;
        if (!any) return;

        // Before every other refusal, so the message names the claim and not a symptom: the links
        // of the lines would be refused anyway, and with a message about a paragraph the caller
        // never added.
        if (claim == PdfConformance.PdfUA1)
        {
            for (var i = 0; i < renderers.Count; i++)
            {
                if (renderers[i] is TableOfContentsRenderer)
                    throw UnderUa(new ElementSite(LayoutElementKind.TableOfContents, i), "table of contents");
                if (renderers[i] is IndexRenderer)
                    throw UnderUa(new ElementSite(LayoutElementKind.Index, i), "index");
            }
        }

        // A table lists the headings of the whole document, so every placement's name is reset
        // before any table assigns one.
        foreach (var renderer in renderers)
            if (renderer is HeadingRenderer heading)
                heading.GeneratedAnchor = null;

        // The navigation walk assigns the numbers, after this and reading the lines built here, so a
        // line cannot read them. They are counted here from the elements, once for each save, and
        // held in a local: a save that fails leaves nothing behind, and the next one counts again.
        string?[]? prefixes = null;
        for (var i = 0; i < renderers.Count; i++)
        {
            switch (renderers[i])
            {
                case TableOfContentsRenderer toc:
                    if (numbering is not null) prefixes ??= NumberPrefixes(renderers, numbering);
                    PrepareContents(
                        toc, new ElementSite(LayoutElementKind.TableOfContents, i), renderers, contentArea, prefixes);
                    break;
                case IndexRenderer index:
                    PrepareIndex(index, new ElementSite(LayoutElementKind.Index, i));
                    break;
            }
        }
    }

    private static InvalidOperationException UnderUa(ElementSite site, string what) =>
        new($"{site} is a generated {what}, which a PDF/UA-1 claim refuses: every link in it would be " +
            "untagged, ISO 14289-1, 7.18.5 does not allow that, and the library does not write the " +
            "structure of a " + what + " yet; that and the tagging of its links are planned for v2.5. " +
            "Nothing has been laid out, so the document can be saved once the element is removed or the " +
            "claim changed.");

    // What the heading at each position draws before its text, or null for a heading that has no
    // number. It repeats the counting NavigationPlan does for the same elements, and a numbered
    // heading the navigation walk refuses (a level below 0 or above 5) is left out here, because
    // that walk raises its refusal.
    private static string?[] NumberPrefixes(IReadOnlyList<IRenderer> renderers, HeadingNumbering numbering)
    {
        var table = new HeadingNumberTable(numbering);
        var prefixes = new string?[renderers.Count];
        for (var i = 0; i < renderers.Count; i++)
        {
            if (renderers[i] is not HeadingRenderer { Element: { Numbered: true, Level: >= 0 and <= 5 } heading })
                continue;
            var number = table.Assign(
                heading.Level, NavigationPlan.Describe(heading, new ElementSite(LayoutElementKind.Heading, i)), heading.Numbering);
            prefixes[i] = table.PrefixOf(number, heading.Level);
        }

        return prefixes;
    }

    private static void PrepareContents(
        TableOfContentsRenderer toc, ElementSite site, IReadOnlyList<IRenderer> renderers, LayoutBox contentArea,
        string?[]? prefixes)
    {
        var element = toc.Element;
        var depth = element.Depth;
        var width = contentArea.Width;
        var listed = new List<(int Index, HeadingRenderer Heading)>();
        for (var j = 0; j < renderers.Count; j++)
        {
            if (renderers[j] is HeadingRenderer { Element: { InContents: true } h } renderer
                && h.Level >= 0 && h.Level < depth)
                listed.Add((j, renderer));
        }

        if (listed.Count == 0)
            throw new InvalidOperationException(
                $"{site} lists no heading: no heading of the document has InContents set and a Level from 0 " +
                $"to {(depth - 1).ToString(CultureInfo.InvariantCulture)} (its Depth is " +
                $"{depth.ToString(CultureInfo.InvariantCulture)}). Nothing has been laid out, so the document " +
                "can be saved once a heading is added or the depth raised.");

        // The styles are checked before the lines are built, so a refusal names the property.
        NoLink(element.EntryStyle, site, "EntryStyle");
        if (element.LevelStyles is { } levelStyles)
            for (var l = 0; l < levelStyles.Count; l++)
                NoLink(levelStyles[l], site, $"LevelStyles[{l.ToString(CultureInfo.InvariantCulture)}]");

        var deepest = (depth - 1) * element.IndentPerLevel;
        if (!(width - deepest > 0))
            throw new InvalidOperationException(
                $"{site} indents the deepest of its {depth.ToString(CultureInfo.InvariantCulture)} levels by " +
                $"{deepest.ToString("0.##", CultureInfo.InvariantCulture)}pt, which leaves its lines no width in a " +
                $"content area {width.ToString("0.##", CultureInfo.InvariantCulture)}pt wide. Nothing has been laid " +
                "out, so the document can be saved once IndentPerLevel is lowered or the page widened.");

        var paragraphs = new Paragraph[listed.Count];
        var titles = new string[listed.Count];
        var anchors = new string[listed.Count];
        var generated = new bool[listed.Count];
        for (var n = 0; n < listed.Count; n++)
        {
            var (index, heading) = listed[n];
            var h = heading.Element;
            var title = LayoutText.ControlSpacesToSpaces(h.ResolvedBookmarkTitle);
            if (string.IsNullOrWhiteSpace(title))
                throw new InvalidOperationException(
                    $"{site} would list {new ElementSite(LayoutElementKind.Heading, index)} with an empty title: " +
                    "its BookmarkTitle, or its Text, is empty or only white space, so the line would have no " +
                    "title. Nothing has been laid out, so the document can be saved once the title is " +
                    "set or the heading's InContents is false.");

            // A heading with an anchor of its own is the target of its lines; one without is given a
            // name made for this placement, which only this walk assigns.
            var anchor = h.Anchor;
            if (anchor is null)
            {
                anchor = heading.GeneratedAnchor ??= AnchorNames.ForHeading(index);
                generated[n] = true;
            }

            // The number the heading draws goes in front of the title, inside the link. A control
            // white space in it is read as a space, as the title's is, so a tab in a separator does
            // not reach the line's tab stop.
            var number = prefixes?[index] is { } prefix ? LayoutText.ControlSpacesToSpaces(prefix) : string.Empty;

            var level = h.Level;
            var style = StyleOf(element, level);
            var indent = level * element.IndentPerLevel;
            // The space before the leader is in the title's style, so that it joins the title and
            // its link also with KeepSpacesInTheirRun.
            var titleStyle = style.WithLinkAnchor(anchor);
            var paragraph = new Paragraph(
            [
                .. h.TitleRuns(number, titleStyle),
                new TextRun(" ", titleStyle),
                new TextRun("\t", style),
                TextRun.PageReference(anchor, style),
            ])
            {
                Margins = new EdgeInsets(0, 0, 0, indent),
                TabStops = [new TabStop(width - indent, TabAlignment.Right, element.Leader)],
            };

            // The leader's size is checked for a paragraph the document lays out; the message names
            // the run, so it is prefixed with the element the caller added.
            try
            {
                LayoutValidation.ValidateLeaderSizes(paragraph);
            }
            catch (InvalidOperationException ex)
            {
                throw new InvalidOperationException(
                    $"{site}: {ex.Message} Nothing has been laid out, so the document can be saved once the " +
                    "style is changed or the leader is set to None.", ex);
            }

            paragraphs[n] = paragraph;
            titles[n] = title;
            anchors[n] = anchor;
        }

        toc.SetEntries(paragraphs, titles, anchors, generated, [.. listed.Select(l => l.Heading.Element.Level)]);
    }

    private static TextStyle StyleOf(TableOfContents element, int level) =>
        element.LevelStyles is { } styles && level < styles.Count
            ? styles[level]
            : element.EntryStyle ?? TextStyle.Default;

    private static void PrepareIndex(IndexRenderer index, ElementSite site)
    {
        var element = index.Element;
        if (element.Entries.Count == 0)
            throw new InvalidOperationException(
                $"{site} holds no entry. Nothing has been laid out, so the document can be saved once an entry " +
                "is added or the index removed.");

        NoLink(element.EntryStyle, site, "EntryStyle");
        index.Prepare(element.EntryStyle ?? TextStyle.Default);
    }

    private static void NoLink(TextStyle? style, ElementSite site, string property)
    {
        if (style is null || (style.LinkUri is null && style.LinkAnchor is null)) return;
        throw new InvalidOperationException(
            $"The {property} of {site} sets {(style.LinkUri is not null ? "LinkUri" : "LinkAnchor")}, and a line " +
            "is a link to its own target already, which a link has one of. Nothing has been laid out, so the " +
            "document can be saved once the link is removed from the style.");
    }
}
