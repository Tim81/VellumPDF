// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Layout;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.TestSupport;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG2Support;
using LayoutDocument = VellumPdf.Layout.Document;
using TextRun = VellumPdf.Layout.Elements.TextRun;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// What the structure and artifact audit (G3) reads back from a saved file: the structure tree
/// walked from the root by its own keys, the marked-content sequences of every page, the parent
/// tree, and the documents the clause tests are run against. The file is opened with
/// <c>VellumPdf.Reader</c>, which builds on the Kernel's object model, so objects are the Kernel's own types.
/// The structure walk, the content-stream tokenizer, the sequence scan and the matching of content to
/// structure are the test's own and share no code with the writer, so a structure element and the content
/// it describes are matched by what the file says. The scan reads each page's content streams only: it
/// does not descend into form XObjects or annotation appearance streams (ISO 32000-1 14.8.2.1 counts both
/// as page content), and none of these fixtures writes either: the logo of a band is an image XObject.
/// </summary>
internal static class ConformanceAuditG3Support
{
    // ── The structure tree ───────────────────────────────────────────────────────────────────

    /// <summary>One kid of a structure element, as <c>/K</c> holds it.</summary>
    internal sealed record Kid(string Kind, int Mcid, int? Page, int Object);

    /// <summary>One structure element as the file holds it.</summary>
    internal sealed class Elem
    {
        internal int Object { get; init; }

        internal PdfDictionary Dict { get; init; } = new();

        internal string Type { get; init; } = "";

        internal Elem? Parent { get; set; }

        internal int? Page { get; init; }

        internal int Depth { get; set; }

        internal List<Kid> Kids { get; } = [];

        internal List<Elem> Children { get; } = [];

        internal IEnumerable<int> Mcids => Kids.Where(k => k.Kind == "MCID").Select(k => k.Mcid);

        internal string Path
        {
            get
            {
                var parts = new List<string>();
                for (var e = this; e is not null; e = e.Parent)
                    parts.Add(e.Type);
                parts.Reverse();
                return string.Join(">", parts);
            }
        }
    }

    internal sealed class Structure
    {
        internal PdfDictionary Root { get; init; } = new();

        internal Elem Document { get; init; } = null!;

        /// <summary>Every element in pre-order, the Document element first.</summary>
        internal List<Elem> All { get; } = [];

        internal Dictionary<int, Elem> ByObject { get; } = [];

        internal IEnumerable<Elem> OfType(string type) => All.Where(e => e.Type == type);
    }

    /// <summary>
    /// Walks the tree from <c>/StructTreeRoot</c> with an explicit stack (so a deep tree cannot overflow the
    /// test), asserting on the way that each element's <c>/P</c> is the element or root it was reached
    /// from and that every kid is an integer, an element, an MCR or an OBJR.
    /// </summary>
    internal static Structure ReadStructure(Pdf pdf)
    {
        var rootRef = Assert.IsType<PdfIndirectReference>(pdf.Catalog.Get(N("StructTreeRoot")));
        var root = pdf.Dict(rootRef);
        Assert.Equal("StructTreeRoot", Assert.IsType<PdfName>(root.Get(PdfName.Type)).Value);
        var pageOf = Enumerable.Range(0, pdf.Reader.PageCount).ToDictionary(i => pdf.PageObjectNumber(i), i => i);
        var rootKid = Assert.IsType<PdfIndirectReference>(root.Get(N("K")));
        var all = new List<Elem>();
        var byObject = new Dictionary<int, Elem>();
        var stack = new Stack<(PdfIndirectReference Ref, Elem? Parent, PdfIndirectReference ParentRef)>();
        stack.Push((rootKid, null, rootRef));
        Elem? document = null;
        while (stack.Count > 0)
        {
            var (reference, parent, parentRef) = stack.Pop();
            Assert.False(byObject.ContainsKey(reference.ObjectNumber), "an element is reached once");
            var dict = pdf.Dict(reference);
            Assert.Equal("StructElem", Assert.IsType<PdfName>(dict.Get(PdfName.Type)).Value);
            Assert.Equal(parentRef, Assert.IsType<PdfIndirectReference>(dict.Get(N("P"))));
            int? page = dict.Get(N("Pg")) is PdfIndirectReference pg ? pageOf[pg.ObjectNumber] : null;
            var elem = new Elem
            {
                Object = reference.ObjectNumber,
                Dict = dict,
                Type = Assert.IsType<PdfName>(dict.Get(N("S"))).Value,
                Parent = parent,
                Page = page,
                Depth = parent is null ? 0 : parent.Depth + 1,
            };
            parent?.Children.Add(elem);
            all.Add(elem);
            byObject[elem.Object] = elem;
            document ??= elem;

            var children = new List<PdfIndirectReference>();
            if (dict.Get(N("K")) is { } k)
            {
                var items = pdf.Resolve(k) is PdfArray array ? array.Items().ToList() : [k];
                foreach (var item in items)
                {
                    switch (item)
                    {
                        case PdfInteger mcid:
                            elem.Kids.Add(new Kid("MCID", (int)mcid.Value, page, 0));
                            break;
                        case PdfIndirectReference r:
                            Assert.IsType<PdfDictionary>(pdf.Resolve(r));
                            children.Add(r);
                            elem.Kids.Add(new Kid("ELEM", -1, null, r.ObjectNumber));
                            break;
                        case PdfDictionary d:
                            var kind = Assert.IsType<PdfName>(d.Get(PdfName.Type)).Value;
                            Assert.True(kind is "MCR" or "OBJR", "a direct dictionary kid is an MCR or an OBJR");
                            elem.Kids.Add(new Kid(kind, d.Get(N("MCID")) is PdfInteger m ? (int)m.Value : -1,
                                d.Get(N("Pg")) is PdfIndirectReference mp ? pageOf[mp.ObjectNumber] : null, 0));
                            break;
                        default:
                            Assert.Fail("a /K entry is an integer, a reference or a dictionary: " + item);
                            break;
                    }
                }
            }

            // Pushed in reverse so the pop order is document order.
            for (var i = children.Count - 1; i >= 0; i--)
                stack.Push((children[i], elem, reference));
        }

        var structure = new Structure { Root = root, Document = document! };
        // The loop above builds `all` in pop order, which is pre-order.
        structure.All.AddRange(all);
        foreach (var (key, value) in byObject)
            structure.ByObject[key] = value;
        return structure;
    }

    /// <summary>The parent tree as the file holds it: structure parent key to the elements by MCID.</summary>
    internal static Dictionary<long, PdfObject?[]> ReadParentTree(Pdf pdf, Structure structure)
    {
        var tree = Walk(pdf, pdf.Dict(structure.Root.Get(N("ParentTree"))), nameTree: false);
        var result = new Dictionary<long, PdfObject?[]>();
        foreach (var entry in tree.Entries)
        {
            // An annotation's entry is one element, not an array by MCID (ISO 32000-1, 14.7.4.4).
            if (pdf.Resolve(entry.Value) is not PdfArray array)
                continue;

            result[entry.NumberKey] = [.. array.Items().Select(i => i is PdfNull ? null : i)];
        }

        return result;
    }

    // ── Marked content in a page's content stream ────────────────────────────────────────────

    /// <summary>One marked-content sequence: <c>BDC</c> or <c>BMC</c> to its <c>EMC</c>.</summary>
    internal sealed class Seq
    {
        internal int Page { get; init; }

        internal string Tag { get; init; } = "";

        internal bool IsBdc { get; init; }

        /// <summary>The property list as written between the tag and BDC, or empty for BMC.</summary>
        internal string Properties { get; init; } = "";

        internal int? Mcid { get; init; }

        internal int Depth { get; init; }

        internal Seq? Parent { get; init; }

        internal bool Artifact => Tag == "Artifact";

        /// <summary>The y of the text matrix at the first string the sequence shows, if it shows one.</summary>
        internal double? FirstY { get; set; }

        /// <summary>The operators directly inside the sequence, nested ones not included.</summary>
        internal List<string> Ops { get; } = [];

        internal List<Shown> Shown { get; } = [];

        internal bool Paints => Ops.Any(PaintingOps.Contains);

        internal bool ShowsText => Shown.Count > 0;
    }

    internal static readonly HashSet<string> PaintingOps =
        ["Tj", "TJ", "'", "\"", "S", "s", "f", "F", "f*", "B", "B*", "b", "b*", "sh", "Do", "BI"];

    internal sealed record Scan(List<Seq> Sequences, List<(int Page, string Op)> Unmarked, List<string> Problems);

    /// <summary>The decoded content streams of page <paramref name="index"/>, one string each.</summary>
    internal static List<string> ContentStreams(Pdf pdf, int index)
    {
        var contents = pdf.Reader.GetPage(index).Dictionary.Get(PdfName.Contents);
        var refs = pdf.Resolve(contents) is PdfArray array ? array.Items().ToList() : [contents!];
        return [.. refs.Select(r => Encoding.Latin1.GetString(
            pdf.Reader.GetDecodedStreamData(pdf.Reader.ResolveStream(Assert.IsType<PdfIndirectReference>(r))!)!))];
    }

    /// <summary>
    /// Reads every page's marked-content structure, one content stream at a time (a sequence may not cross a
    /// stream, 14.6.1), and records each painting operator outside any sequence and each place where a sequence
    /// and a text object overlap without nesting.
    /// </summary>
    internal static Scan ScanPages(Pdf pdf)
    {
        var sequences = new List<Seq>();
        var unmarked = new List<(int, string)>();
        var problems = new List<string>();
        for (var page = 0; page < pdf.Reader.PageCount; page++)
        {
            var order = 0;
            foreach (var stream in ContentStreams(pdf, page))
            {
                var open = new Stack<(Seq Seq, bool InText)>();
                var inText = false;
                var font = "";
                var size = 0.0;
                var tm = (X: 0.0, Y: 0.0);
                foreach (var op in Operators(stream))
                {
                    switch (op.Name)
                    {
                        case "BT":
                            inText = true;
                            break;
                        case "ET":
                            inText = false;
                            break;
                        case "Tf":
                            font = op.Operands[0][1..];
                            size = double.Parse(op.Operands[1], CultureInfo.InvariantCulture);
                            break;
                        case "Tm":
                            tm = (double.Parse(op.Operands[4], CultureInfo.InvariantCulture),
                                double.Parse(op.Operands[5], CultureInfo.InvariantCulture));
                            break;
                        case "BMC" or "BDC":
                            {
                                var tag = op.Operands[0][1..];
                                var props = "";
                                int? mcid = null;
                                if (op.Name == "BDC")
                                {
                                    props = string.Join(' ', op.Operands.Skip(1));
                                    var at = op.Operands.IndexOf("/MCID");
                                    if (at >= 0)
                                        mcid = int.Parse(op.Operands[at + 1], CultureInfo.InvariantCulture);
                                }

                                var seq = new Seq
                                {
                                    Page = page,
                                    Tag = tag,
                                    IsBdc = op.Name == "BDC",
                                    Properties = props,
                                    Mcid = mcid,
                                    Depth = open.Count,
                                    Parent = open.Count > 0 ? open.Peek().Seq : null,
                                };
                                sequences.Add(seq);
                                open.Push((seq, inText));
                                break;
                            }

                        case "EMC":
                            if (open.Count == 0)
                            {
                                problems.Add($"page {page}: EMC with no open sequence");
                                break;
                            }

                            var (closed, textAtOpen) = open.Pop();
                            if (textAtOpen != inText)
                                problems.Add($"page {page}: sequence {closed.Tag} opened {(textAtOpen ? "inside" : "outside")} a text object and closed {(inText ? "inside" : "outside")} one");
                            break;
                        default:
                            if (!PaintingOps.Contains(op.Name))
                                break;
                            if (open.Count == 0)
                            {
                                unmarked.Add((page, op.Name));
                                break;
                            }

                            var top = open.Peek().Seq;
                            top.Ops.Add(op.Name);
                            if (top.Shown.Count == 0 && top.FirstY is null && op.Name is "Tj" or "TJ")
                                top.FirstY = tm.Y;
                            if (op.Name is "Tj" or "TJ")
                            {
                                foreach (var piece in op.Name == "Tj"
                                    ? op.Operands.Take(1)
                                    : op.Operands.Where(o => o.StartsWith('<') || o.StartsWith('(')))
                                    top.Shown.Add(new Shown(font, size, StringBytes(piece), tm.X, tm.Y,
                                        [.. open.Select(o => o.Seq.Tag)], order++));
                            }

                            break;
                    }
                }

                if (open.Count > 0)
                    problems.Add($"page {page}: {open.Count} sequence(s) never closed in one content stream");
            }
        }

        return new Scan(sequences, unmarked, problems);
    }

    /// <summary>The text of the structure tree as poppler's <c>pdfinfo -struct-text</c> prints it.</summary>
    internal static string PopplerStructText(byte[] pdf)
    {
        using var dir = new TempDir();
        var path = dir.Path("subject.pdf");
        File.WriteAllBytes(path, pdf);
        if (!ExternalTool.TryRun("pdfinfo", ["-struct-text", path], out var exit, out var text, out var stderr, out var timedOut))
            OracleGate.Unavailable("pdfinfo");
        Assert.True(exit == 0 && !timedOut, $"pdfinfo -struct-text exit {exit}, stderr: {stderr}");
        return text;
    }

    /// <summary>The text one sequence shows, through the fonts' ToUnicode maps.</summary>
    internal static string TextOf(Pdf pdf, Seq seq)
    {
        var fonts = EmbeddedFonts(pdf).ToDictionary(f => f.ResourceName);
        return string.Concat(seq.Shown.Select(s => Decode(s, fonts[s.Resource])));
    }

    // ── Matching the tree to the content ─────────────────────────────────────────────────────

    /// <summary>
    /// The page's <c>/StructParents</c> keys, the parent tree, the structure elements and the marked content
    /// matched one to one: every tagged sequence has exactly one element with its MCID on its page, of the
    /// type its tag names, and the parent tree sends the MCID to that element. Returns the matched pairs.
    /// </summary>
    internal static List<(Seq Sequence, Elem Element)> MatchContentToStructure(Pdf pdf, Scan scan, Structure structure)
    {
        var parentTree = ReadParentTree(pdf, structure);
        var matched = new List<(Seq, Elem)>();
        var claimed = new HashSet<(int Page, int Mcid)>();
        var tagged = scan.Sequences.Where(s => s.IsBdc && s.Mcid is not null && !s.Artifact).ToList();
        var byKey = new Dictionary<(int, int), List<Elem>>();
        foreach (var elem in structure.All)
        {
            foreach (var kid in elem.Kids.Where(k => k.Kind is "MCID" or "MCR"))
            {
                var page = kid.Page ?? elem.Page ?? throw new InvalidOperationException(
                    $"element {elem.Path} (object {elem.Object}) holds MCID {kid.Mcid} and has no page");
                if (!byKey.TryGetValue((page, kid.Mcid), out var list))
                    byKey[(page, kid.Mcid)] = list = [];
                list.Add(elem);
            }
        }

        foreach (var seq in tagged)
        {
            if (!byKey.TryGetValue((seq.Page, seq.Mcid!.Value), out var owners))
                Assert.Fail($"page {seq.Page} MCID {seq.Mcid} ({seq.Tag}) has no structure element");
            var owner = Assert.Single(owners!);
            if (!claimed.Add((seq.Page, seq.Mcid.Value)))
                Assert.Fail("an MCID is used once per page");
            Assert.Equal(seq.Tag, owner.Type);

            var page = pdf.Reader.GetPage(seq.Page).Dictionary;
            var key = Assert.IsType<PdfInteger>(page.Get(N("StructParents"))).Value;
            if (!parentTree.TryGetValue(key, out var entries))
                Assert.Fail($"page {seq.Page} key {key} is not in the parent tree");
            if (seq.Mcid.Value >= entries!.Length)
                Assert.Fail("the parent tree array does not reach this MCID");
            var target = Assert.IsType<PdfIndirectReference>(entries[seq.Mcid.Value]);
            Assert.Equal(owner.Object, target.ObjectNumber);
            matched.Add((seq, owner));
        }

        // The other direction: every MCID an element holds is in the content of its page.
        foreach (var ((page, mcid), owners) in byKey)
        {
            if (!claimed.Contains((page, mcid)))
                Assert.Fail($"element {owners[0].Path} holds MCID {mcid} on page {page}, which no sequence writes");
        }

        return matched;
    }

    // ── Dump, for reading a fixture by eye ───────────────────────────────────────────────────

    internal static string Dump(Pdf pdf)
    {
        var sb = new StringBuilder();
        var scan = ScanPages(pdf);
        var structure = ReadStructure(pdf);
        sb.AppendLine("== structure ==");
        foreach (var e in structure.All)
        {
            var attrs = new List<string>();
            if (e.Dict.Get(N("Lang")) is { } lang)
                attrs.Add("Lang=" + TextString(lang));
            if (e.Dict.Get(N("Alt")) is { } alt)
                attrs.Add("Alt=" + TextString(alt));
            if (e.Dict.Get(N("A")) is PdfDictionary a)
                attrs.Add("A=" + string.Join(',', a.Entries.Select(x => x.Key.Value + ":" + x.Value)));
            sb.AppendLine($"{new string(' ', Math.Min(e.Depth, 20) * 2)}{e.Type} obj{e.Object} pg={e.Page} kids=[{string.Join(' ', e.Kids.Select(k => k.Kind == "ELEM" ? "E" : $"{k.Kind}{k.Mcid}"))}] {string.Join(' ', attrs)}");
        }

        sb.AppendLine("== content ==");
        foreach (var s in scan.Sequences)
        {
            string text;
            try { text = TextOf(pdf, s); }
            catch (Exception) { text = "?"; }
            sb.AppendLine($"p{s.Page} {new string(' ', s.Depth * 2)}{s.Tag} {s.Properties} mcid={s.Mcid} ops=[{string.Join(' ', s.Ops)}] text='{text}'");
        }

        foreach (var (page, op) in scan.Unmarked)
            sb.AppendLine($"UNMARKED p{page} {op}");
        foreach (var p in scan.Problems)
            sb.AppendLine("PROBLEM " + p);
        for (var i = 0; i < pdf.Reader.PageCount; i++)
        {
            var page = pdf.Reader.GetPage(i).Dictionary;
            sb.AppendLine($"page{i} StructParents={page.Get(N("StructParents"))} Tabs={page.Get(N("Tabs"))} Annots={(page.Get(PdfName.Annots) is null ? 0 : pdf.Array(page.Get(PdfName.Annots)).Count)}");
        }

        return sb.ToString();
    }
}
