// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Canvas;

/// <summary>
/// The marked-content sequences a canvas has open, each one a content item (it has an MCID) or not.
/// </summary>
internal sealed class MarkedContentStack
{
    private readonly Stack<bool> _entries = new();

    /// <summary>How many open sequences are content items.</summary>
    internal int OpenContentItems { get; private set; }

    /// <summary>How many entries have been read back, which a test holds to one per closed sequence.</summary>
    internal long EntryReads { get; private set; }

    // Called before the operator is written, so that Push after it cannot fail to allocate.
    internal void Reserve() => _entries.EnsureCapacity(_entries.Count + 1);

    internal void Push(bool contentItem)
    {
        _entries.Push(contentItem);
        if (contentItem)
            OpenContentItems++;
    }

    internal void Pop()
    {
        if (_entries.Count > 0 && ReadEntry())
            OpenContentItems--;
    }

    private bool ReadEntry()
    {
        EntryReads++;
        return _entries.Pop();
    }
}
