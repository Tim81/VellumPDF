// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using VellumPdf.Core;

namespace VellumPdf.Reader;

// Where an object-stream member ends (#846). Members may follow one another with nothing between
// them, and the next member's offset is what ends one (ISO 32000-2, 7.5.7, NOTE 7).
//
// A member is read on from its offset, as it always was, and that answer stands unless it runs past
// the next offset, or fails, while the bytes up to that offset hold exactly one object. The first
// time that happens the whole container is checked: if the bytes of every member hold exactly one
// object, members are read from their own bytes. A wrong offset can cut a member so that it still
// reads, as a shorter number or name, so one member's bytes are not enough to trust the offsets.
// A member that is a bare reference, which 7.5.7 forbids, is always read on.
//
// A failure answered from the member's own bytes is not a failed parse of the document: it does not
// set _parseHasFailed. Each container loaded can have one such failure built and then left, the one
// that has it checked.
public sealed partial class PdfDocumentReader
{
    private PdfObject ReadMember(ObjStmEntry container, int relativeOffset)
    {
        var onwards = container.Body.AsMemory(container.First + relativeOffset);
        if (container.Offsets is null)
            return ParseMember(onwards, _parseHasFailed, out _);

        var own = container.BytesOf(container.Offsets.BinarySearch(relativeOffset));
        if (container.MembersEndAtNextOffset == true)
        {
            // Where its own bytes are not taken, the member is over one of the Reader's limits, or is a
            // bare reference.
            return TryReadOwnBytes(own, out var bounded) ? bounded : ParseMember(onwards, _parseHasFailed, out _);
        }

        PdfObject value;
        PdfObject? cut = null;
        int end;
        try
        {
            value = ParseMember(onwards, _parseHasFailed, out end);
        }
        catch (InvalidDataException) when (TryCut(container, own, out cut))
        {
            return cut!;
        }

        return end > own.Length && TryCut(container, own, out var shorter) ? shorter : value;
    }

    // Checks the container, the first time a member has a use for it, and reads that member from its
    // own bytes where the check passes.
    private bool TryCut(ObjStmEntry container, ReadOnlyMemory<byte> own, [NotNullWhen(true)] out PdfObject? value)
    {
        value = null;
        if (container.MembersEndAtNextOffset is not null || !TryReadOwnBytes(own, out var read))
            return false;

        Work.ContainerChecks++;
        var all = true;
        for (var i = 0; all && i < container.Offsets!.Count; i++)
            all = HoldsOneObject(container.BytesOf(i));
        container.MembersEndAtNextOffset = all;
        if (!all)
            return false;

        value = read;
        return true;
    }

    // Reads bytes that hold exactly one object which the parser accepts and which is not a reference.
    // ISO 32000-2, 7.5.7: an object in an object stream shall not consist solely of one. Taken here,
    // such a member would answer otherwise once the container is checked than before.
    private bool TryReadOwnBytes(ReadOnlyMemory<byte> own, [NotNullWhen(true)] out PdfObject? value)
    {
        value = null;
        if (!new PdfObjectParser(own).TryRecognize(out _) || !HoldsOneObject(own))
            return false;

        var read = ParseMember(own, checkFirst: false, out _);
        if (read is PdfIndirectReference)
            return false;

        value = read;
        return true;
    }

    private PdfObject ParseMember(ReadOnlyMemory<byte> data, bool checkFirst, out int end)
    {
        var parser = new PdfObjectParser(data) { NormalizeEndOfLine = true, CheapRefusal = checkFirst };
        try
        {
            var value = parser.ParseObject();
            end = parser.Position;
            return value;
        }
        finally
        {
            Work.Recognitions += parser.Recognitions;
            Work.MemberParses += parser.RefusedCheaply ? 0 : 1;
        }
    }

    // Exactly one object, with nothing but white space and comments around it, judged by tokens and
    // brackets alone. No limit of the Reader's applies (nesting depth, number range, empty name), so
    // that one member over a limit says nothing about where its neighbours end.
    private static bool HoldsOneObject(ReadOnlyMemory<byte> bytes)
    {
        var lexer = new PdfLexer(bytes);
        var open = new List<bool>(); // one entry per open bracket: true for a dictionary
        var awaitsKey = false;
        var objects = 0;
        try
        {
            while (true)
            {
                var token = lexer.NextToken();
                var inDictionary = open.Count > 0 && open[^1];
                if (token.Kind == TokenKind.EndOfInput)
                    return open.Count == 0 && objects == 1;

                if (inDictionary && awaitsKey)
                {
                    if (token.Kind == TokenKind.Name)
                    {
                        awaitsKey = false;
                        continue;
                    }

                    if (token.Kind != TokenKind.DictEnd)
                        return false;
                }

                switch (token.Kind)
                {
                    case TokenKind.ArrayBegin:
                    case TokenKind.DictBegin:
                        open.Add(token.Kind == TokenKind.DictBegin);
                        awaitsKey = true;
                        continue;
                    case TokenKind.ArrayEnd:
                        if (open.Count == 0 || inDictionary)
                            return false;
                        open.RemoveAt(open.Count - 1);
                        break;
                    case TokenKind.DictEnd:
                        // Only where a key is awaited: a key with no value is not an object.
                        if (!inDictionary || !awaitsKey)
                            return false;
                        open.RemoveAt(open.Count - 1);
                        break;
                    case TokenKind.Keyword:
                        var word = token.Raw.Span;
                        if (!word.SequenceEqual("true"u8) && !word.SequenceEqual("false"u8) && !word.SequenceEqual("null"u8))
                            return false;
                        break;
                    case TokenKind.Integer:
                    case TokenKind.Real:
                        if (token.Raw.Span.IndexOfAnyInRange((byte)'0', (byte)'9') < 0)
                            return false;
                        if (token.Kind == TokenKind.Integer)
                            SkipReferenceTail(lexer);
                        break;
                    case TokenKind.HexString:
                        if (token.Raw.Span[1..^1].IndexOfAnyExcept("0123456789ABCDEFabcdef \t\r\n\f\0"u8) >= 0)
                            return false;
                        break;
                }

                // A value has just ended.
                if (open.Count == 0)
                {
                    if (++objects > 1)
                        return false;
                }
                else
                {
                    awaitsKey = true;
                }
            }
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    // "N G R" is one object. The lexer stays where it was unless both other tokens follow.
    private static void SkipReferenceTail(PdfLexer lexer)
    {
        var after = lexer.Position;
        if (lexer.NextToken().Kind == TokenKind.Integer
            && lexer.NextToken() is { Kind: TokenKind.Keyword } keyword && keyword.Raw.Span.SequenceEqual("R"u8))
        {
            return;
        }

        lexer.Seek(after);
    }

    private sealed partial class ObjStmEntry
    {
        // The members' offsets in header order, or null where they are not strictly increasing or
        // not all inside the body. Such a container is read on from each offset, with no more said.
        internal List<int>? Offsets { get; set; }

        // Whether the bytes of every member hold exactly one object. Null until a member asks.
        internal bool? MembersEndAtNextOffset { get; set; }

        internal ReadOnlyMemory<byte> BytesOf(int index)
        {
            var start = First + Offsets![index];
            var end = index + 1 < Offsets.Count ? First + Offsets[index + 1] : Body.Length;
            return Body.AsMemory(start, end - start);
        }
    }
}
