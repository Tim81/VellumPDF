// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Collections;

namespace VellumPdf.Document;

/// <summary>
/// The pages of a <see cref="PdfDocument"/>, in order. It counts each page read through it, so that
/// a test can measure how far a check walks the list.
/// </summary>
internal sealed class PageList : IReadOnlyList<PdfPage>
{
    private readonly List<PdfPage> _items = [];

    /// <summary>The pages read so far, by index or by enumeration.</summary>
    internal long Visits { get; private set; }

    public int Count => _items.Count;

    public PdfPage this[int index]
    {
        get
        {
            Visits++;
            return _items[index];
        }
    }

    internal void Add(PdfPage page) => _items.Add(page);

    public IEnumerator<PdfPage> GetEnumerator()
    {
        foreach (var page in _items)
        {
            Visits++;
            yield return page;
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
