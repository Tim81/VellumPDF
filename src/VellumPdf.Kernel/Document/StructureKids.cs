// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Annotations;
using VellumPdf.Core;
using VellumPdf.Forms;
using VellumPdf.IO;

namespace VellumPdf.Document;

/// <summary>What one entry of a structure element's <c>/K</c> is (ISO 32000-1, 14.7.4.1).</summary>
internal enum StructKidKind
{
    /// <summary>A child structure element.</summary>
    Element,

    /// <summary>A marked-content sequence on a page, by MCID (14.7.4.2).</summary>
    MarkedContent,

    /// <summary>A link annotation, written as an object reference (14.7.4.3).</summary>
    Link,

    /// <summary>A form field widget, written as an object reference (14.7.4.3).</summary>
    FormField,
}

/// <summary>
/// One entry of a structure element's ordered kid list. Element kids are entered through
/// <c>AddChild</c> and keep their place among the content kids, so <c>/K</c> is written in call order.
/// </summary>
internal readonly struct StructKid
{
    private StructKid(
        StructKidKind kind,
        PdfStructElem? element,
        PdfPage? page,
        int mcid,
        PdfLinkAnnotation? link,
        string? fieldName,
        string? exportValue)
    {
        Kind = kind;
        Element = element;
        Page = page;
        Mcid = mcid;
        Link = link;
        FieldName = fieldName;
        ExportValue = exportValue;
    }

    internal StructKidKind Kind { get; }

    /// <summary>The child element; <see langword="null"/> for a null child that <c>AddChild</c> stored.</summary>
    internal PdfStructElem? Element { get; }

    /// <summary>The page of a marked-content or link kid.</summary>
    internal PdfPage? Page { get; }

    internal int Mcid { get; }

    internal PdfLinkAnnotation? Link { get; }

    /// <summary>The name of the field a form kid references; its widget is chosen by <see cref="ExportValue"/> for a radio group.</summary>
    internal string? FieldName { get; }

    internal string? ExportValue { get; }

    internal static StructKid OfElement(PdfStructElem? element) =>
        new(StructKidKind.Element, element, null, -1, null, null, null);

    internal static StructKid OfMarkedContent(PdfPage page, int mcid) =>
        new(StructKidKind.MarkedContent, null, page, mcid, null, null, null);

    internal static StructKid OfLink(PdfPage page, PdfLinkAnnotation link) =>
        new(StructKidKind.Link, null, page, -1, link, null, null);

    internal static StructKid OfFormField(string fieldName, string? exportValue) =>
        new(StructKidKind.FormField, null, null, -1, null, fieldName, exportValue);
}

/// <summary>
/// What a save tells the structure tree about the annotations it can reference, and what the tree
/// tells the save back: the keys it gave them. The link and widget objects are built before and
/// after <see cref="PdfStructureTree.Build(PdfObjectRegistry, Dictionary{PdfPage, PdfIndirectReference}, StructureAnnotationPlan?, out Dictionary{PdfPage, int})"/>
/// respectively, and their object numbers must not move, so the tree writes each object reference
/// as a direct dictionary and the save adds <c>/StructParent</c> to the annotation dictionaries
/// afterwards. A document that references no annotation never reads any of it.
/// </summary>
internal sealed class StructureAnnotationPlan
{
    // ── Filled by the save before the tree is built ─────────────────────────────────────────

    /// <summary>Every link the save wrote, with its reference and its dictionary, by the page it is on.</summary>
    internal Dictionary<(PdfPage Page, PdfLinkAnnotation Link), (PdfIndirectReference Ref, PdfDictionary Dict)> Links { get; } = [];

    /// <summary>The page of each widget a form field writes: (name, null), or (name, export value) for a radio button.</summary>
    internal Dictionary<(string Name, string? Export), PdfPage> WidgetPages { get; } = [];

    // ── Filled by the tree ──────────────────────────────────────────────────────────────────

    private readonly Dictionary<(PdfPage Page, PdfLinkAnnotation Link), int> _linkKeys = [];
    private readonly Dictionary<(string Name, string? Export), int> _fieldKeys = [];
    private readonly List<(PdfDictionary Objr, (string Name, string? Export) Field)> _pendingWidgets = [];
    private readonly Dictionary<(string Name, string? Export), PdfIndirectReference> _widgetRefs = [];

    /// <summary>The number of annotation keys the tree gave out.</summary>
    internal int KeyCount => _linkKeys.Count + _fieldKeys.Count;

    internal void AddLinkKey(PdfPage page, PdfLinkAnnotation link, int key)
    {
        if (!_linkKeys.TryAdd((page, link), key))
            throw new InvalidOperationException(
                "A link annotation is referenced from more than one place in the structure tree, but it has one /StructParent.");
    }

    internal void AddFieldKey(string name, string? export, int key, PdfDictionary objr)
    {
        if (!_fieldKeys.TryAdd((name, export), key))
            throw new InvalidOperationException(
                $"The form field '{name}' is referenced from more than one place in the structure tree, but its widget has one /StructParent.");
        _pendingWidgets.Add((objr, (name, export)));
    }

    /// <summary>Whether the save wrote a widget for <paramref name="name"/> and <paramref name="export"/> that the tree gave a key to.</summary>
    internal bool HasFieldKey(string name, string? export) => _fieldKeys.ContainsKey((name, export));

    /// <summary>Appends <c>/StructParent</c> to every link dictionary the tree referenced.</summary>
    internal void WriteLinkKeys()
    {
        foreach (var (key, structParent) in _linkKeys)
            Links[key].Dict.Set(new PdfName("StructParent"), structParent);
    }

    /// <summary>
    /// Called by <c>AcroFormBuilder.Build</c> for each widget it wrote: appends <c>/StructParent</c> to the
    /// widget when the tree referenced it, and keeps its reference for <see cref="ResolveWidgetReferences"/>.
    /// </summary>
    internal void TagWidget(PdfObjectRegistry registry, string name, string? export, PdfIndirectReference widgetRef)
    {
        if (!_fieldKeys.TryGetValue((name, export), out var key))
            return;
        if (registry.Peek(widgetRef) is not PdfDictionary dict)
            throw new InvalidOperationException($"The widget of the form field '{name}' is not a dictionary.");
        dict.Set(new PdfName("StructParent"), key);
        _widgetRefs[(name, export)] = widgetRef;
    }

    /// <summary>
    /// Called after <c>AcroFormBuilder.Build</c>: fills the <c>/Obj</c> of each widget's object reference, which the tree
    /// wrote before the widget existed.
    /// </summary>
    internal void ResolveWidgetReferences()
    {
        foreach (var (objr, field) in _pendingWidgets)
        {
            if (!_widgetRefs.TryGetValue(field, out var widgetRef))
                throw new InvalidOperationException(
                    $"The form field '{field.Name}' has no widget in this document.");
            objr.Set(new PdfName("Obj"), widgetRef);
        }
    }
}

/// <summary>
/// What the save checks about the structure tree before it writes anything: the facts only the
/// document knows. Built by <see cref="PdfDocument"/> and read by
/// <see cref="PdfStructureTree.RefuseUnresolvable"/>.
/// </summary>
internal sealed class StructureChecks
{
    internal required PdfConformance Claim { get; init; }

    /// <summary>Whether a page is one of this document's pages.</summary>
    internal required Func<PdfPage, bool> IsOwnPage { get; init; }

    /// <summary>The 1-based number of a page of this document.</summary>
    internal required Func<PdfPage, int> PageNumber { get; init; }

    /// <summary>How many times the link is registered on the page.</summary>
    internal required Func<PdfPage, PdfLinkAnnotation, int> Registrations { get; init; }

    /// <summary>Why the reference to a field does not name a widget, or <see langword="null"/> when it does.</summary>
    internal required Func<string, string?, string?> FieldProblem { get; init; }
}

/// <summary>
/// The lookups the pre-write structure check makes about the document, each in constant time: the 1-based number of a page, how
/// many times a link is registered on a page, a form field by name and a radio button by its export value. The tables are built
/// once, from the document's own lists, a page's link table and a group's button table only when the check first asks about them. <see cref="Steps"/> counts the entries inserted and the
/// lookups made, so a test can assert that the check grows in proportion to the references it resolves.
/// </summary>
internal sealed class StructureLookups
{
    private readonly Dictionary<PdfPage, int> _pageNumbers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PdfPage, List<PdfLinkAnnotation>> _pageAnnotations;
    private readonly Dictionary<PdfPage, Dictionary<PdfLinkAnnotation, int>> _linkCounts = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, PdfFormField> _fields = new(StringComparer.Ordinal);
    private readonly Dictionary<PdfFormField, Dictionary<string, RadioOption>> _buttons = new(ReferenceEqualityComparer.Instance);

    internal StructureLookups(
        IReadOnlyList<PdfPage> pages,
        Dictionary<PdfPage, List<PdfLinkAnnotation>> pageAnnotations,
        IReadOnlyList<PdfFormField> formFields)
    {
        _pageAnnotations = pageAnnotations;
        for (var i = 0; i < pages.Count; i++)
        {
            _pageNumbers.TryAdd(pages[i], i + 1);
            Steps++;
        }

        foreach (var field in formFields)
        {
            _fields.TryAdd(field.Name, field);
            Steps++;
        }
    }

    /// <summary>The entries inserted into the tables and the lookups made on them.</summary>
    internal long Steps { get; private set; }

    internal int PageNumber(PdfPage page)
    {
        Steps++;
        return _pageNumbers.TryGetValue(page, out var number) ? number : 0;
    }

    internal int Registrations(PdfPage page, PdfLinkAnnotation link)
    {
        Steps++;
        if (!_linkCounts.TryGetValue(page, out var counts))
        {
            counts = new Dictionary<PdfLinkAnnotation, int>(ReferenceEqualityComparer.Instance);
            if (_pageAnnotations.TryGetValue(page, out var list))
            {
                foreach (var registered in list)
                {
                    counts[registered] = counts.GetValueOrDefault(registered) + 1;
                    Steps++;
                }
            }

            _linkCounts[page] = counts;
        }

        return counts.GetValueOrDefault(link);
    }

    internal PdfFormField? Field(string name)
    {
        Steps++;
        return _fields.GetValueOrDefault(name);
    }

    /// <summary>The first button of <paramref name="group"/> with <paramref name="exportValue"/>, or null when it has none.</summary>
    internal RadioOption? Button(PdfFormField.RadioGroupField group, string exportValue)
    {
        Steps++;
        if (!_buttons.TryGetValue(group, out var buttons))
        {
            buttons = new Dictionary<string, RadioOption>(StringComparer.Ordinal);
            // By enumeration, as the field builder reads the list.
            foreach (var option in group.RadioOptions)
            {
                // The caller's list can have changed since the call, so a value can be null here.
                if (option.ExportValue is not null)
                    buttons.TryAdd(option.ExportValue, option);
                Steps++;
            }

            _buttons[group] = buttons;
        }

        return buttons.TryGetValue(exportValue, out var found) ? found : null;
    }
}
