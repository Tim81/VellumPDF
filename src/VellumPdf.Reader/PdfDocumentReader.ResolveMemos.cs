// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Text;
using VellumPdf.Core;
using VellumPdf.Encryption;

namespace VellumPdf.Reader;

// What the reader remembers about resolves that did not end in a cached value (#633): a container or
// an object that failed to parse, a header that names another object than the entry asking, and one
// loaded object stream for every container number that leads to it. None of it changes an answer. A
// remembered run is used only where running it again would give the same one.
//
// A run depends on the path to it through three guards: the depth cap, the /Length cycle guard and
// the object-stream re-entry guard. A run in which one of them fired is not remembered, and neither
// is one that answered null to a reference whose generation differs from the one only the object's
// header records: the same request is reported once that object is cached. The depth a run reached is stored with it, and it is not used where running it again would pass the cap. Its
// suppressed diagnostics are stored too and counted again. A run that had any is not used while a
// /Length is being resolved, since it can then take another path.
//
// Offsets are compared by the header that follows them, so that entries pointing into the white space
// or the leading zeros in front of one "obj" share what was learnt.
public sealed partial class PdfDocumentReader
{
    // The generation part of a container's key where no key is derived from the generation.
    private const int AnyGeneration = int.MinValue;

    private readonly Dictionary<(HeaderKey Header, int Generation), ObjStmEntry> _objStmByHeader = new();
    private readonly Dictionary<(HeaderKey Header, int Generation), ContainerFailure> _containerFailures = new();
    private readonly Dictionary<HeaderKey, PlainOutcome> _plainOutcomes = new();

    private int _guardTrips;
    private int _deepest;
    // Suppressed reports made inside a nested resolve whose answer was then cached: a second run does
    // not make them again.
    private int _excludedSuppressed;
    private bool _inPhaseB;

    // The exception LoadObjectStreamCore raised for its own container, whose message names it.
    private (InvalidDataException Exception, int Container, string Template)? _containerFault;

    /// <param name="Position">The offset just past <c>obj</c>, or of the first token where there is no header.</param>
    /// <param name="Number">The object number in the header, or -1.</param>
    /// <param name="Generation">The generation in the header, or -1.</param>
    private readonly record struct HeaderKey(long Position, long Number, long Generation);

    private readonly record struct RunMark(int Depth, int Deepest, int Suppressed, int Excluded, int Trips);

    private readonly record struct RunCost(int ExtraDepth, int Suppressed);

    private readonly record struct MemberFailure(string Message, Exception? Inner);

    private readonly record struct ContainerFailure(string? Template, string Message, Exception? Inner, RunCost Cost);

    private readonly record struct PlainOutcome(string? Message, Exception? Inner, int HeaderNumber, RunCost Cost);

    private sealed partial class ObjStmEntry(byte[] body, int first, int n, Dictionary<int, int> offsetMap)
    {
        internal byte[] Body { get; } = body;
        internal int First { get; } = first;
        internal Dictionary<int, int> OffsetMap { get; } = offsetMap;
        internal int N { get; } = n;
        internal RunCost Cost { get; set; }
        internal Dictionary<int, MemberFailure>? MemberFailures { get; set; }

        internal void Deconstruct(out byte[] body, out int first, out int n, out Dictionary<int, int> offsetMap)
        {
            body = Body;
            first = First;
            n = N;
            offsetMap = OffsetMap;
        }
    }

    private bool Remembering => !_limits.DisableResolveMemos && !_inPhaseB;

    private RunMark Mark()
    {
        var mark = new RunMark(_resolveDepth, _deepest, _diagnostics.SuppressedCount, _excludedSuppressed, _guardTrips);
        _deepest = _resolveDepth;
        return mark;
    }

    private void Close(RunMark mark) => _deepest = Math.Max(mark.Deepest, _deepest);

    private RunCost CostSince(RunMark mark) => new(
        _deepest - mark.Depth,
        _diagnostics.SuppressedCount - mark.Suppressed - (_excludedSuppressed - mark.Excluded));

    // The answer since the mark is cached, so none of what it suppressed comes again.
    private void Exclude(RunMark mark) =>
        _excludedSuppressed = mark.Excluded + (_diagnostics.SuppressedCount - mark.Suppressed);

    private bool CanRecord(RunMark mark) => Remembering && _guardTrips == mark.Trips;

    private bool Usable(RunCost cost) =>
        _resolveDepth + cost.ExtraDepth <= MaxResolveDepth
        && (cost.Suppressed == 0 || _resolvingLength.Count == 0);

    private void Take(RunCost cost)
    {
        _deepest = Math.Max(_deepest, _resolveDepth + cost.ExtraDepth);
        _diagnostics.CountSuppressed(cost.Suppressed);
    }

    private void ForgetResolves()
    {
        _plainOutcomes.Clear();
        ForgetObjectStreams();
    }

    private void ForgetObjectStreams()
    {
        _objStmByHeader.Clear();
        _containerFailures.Clear();
    }

    private HeaderKey KeyOf(int offset)
    {
        var lexer = new PdfLexer(Bytes, offset);
        lexer.SkipWhitespaceAndComments();
        var start = lexer.Position;
        try
        {
            // Each token is read only after the one before it has passed, so that a bad one costs no
            // more here than in the parser, which stops at it: a long run may follow.
            if (IsHeaderNumber(lexer.NextToken(), out var n) && IsHeaderNumber(lexer.NextToken(), out var g)
                && lexer.NextToken() is { Kind: TokenKind.Keyword } keyword && keyword.Raw.Span.SequenceEqual("obj"u8))
            {
                return new HeaderKey(lexer.Position, n, g);
            }
        }
        catch (InvalidDataException)
        {
            // No header here: the parse fails too, and is keyed by where it starts.
        }
        finally
        {
            Work.HeaderBytes += lexer.Position - offset;
        }

        return new HeaderKey(start, -1, -1);
    }

    // Only a number the parser accepts: a refused one is quoted in the message as it is written, so
    // two spellings of it must not share a key.
    private static bool IsHeaderNumber(Token token, out int value)
    {
        value = 0;
        return token.Kind == TokenKind.Integer
            && Utf8Parser.TryParse(token.Raw.Span, out value, out var read) && read == token.Raw.Length
            && value >= 0;
    }

    // Set once a plain object, a member or a container of this document has failed to parse, and
    // never cleared. From then on the four parsers that resolve objects (plain object, member, and
    // an object stream's dictionary and header) check an array or a dictionary before building it
    // (#617); until then none of the four is set to check. Content-stream operands and the
    // cross-reference parsers are never set to check. Each Remember method sets the flag from its
    // exception filter, which runs before any caller's catch. A parser already under way when it is
    // set was made without the check; what it does after a nested failure is past its array or
    // dictionary. So after the first failure none of the four builds an array or a dictionary and
    // then abandons it at its own fault; a value whose fault comes after it is still built first.
    private bool _parseHasFailed;

    // Parses the object at an uncompressed entry. Null where an earlier run has shown that the header
    // there names another object, which is then headerNumber.
    private IndirectObjectResult? ParseAt(int objectNumber, XrefEntry entry, out int headerNumber)
    {
        var offset = CheckedOffset(entry.Offset);
        if (_plainOutcomes.Count > 0
            && _plainOutcomes.TryGetValue(KeyOf(offset), out var known)
            && (known.Message is not null || known.HeaderNumber != objectNumber)
            && Usable(known.Cost))
        {
            Take(known.Cost);
            if (known.Message is not null)
                throw new InvalidDataException(known.Message, known.Inner);
            headerNumber = known.HeaderNumber;
            return null;
        }

        var mark = Mark();
        var parser = new PdfObjectParser(Bytes, offset, ResolveLength)
        {
            NormalizeEndOfLine = _normalizeEndOfLine,
            CheapRefusal = _parseHasFailed,
        };
        try
        {
            var result = parser.ParseIndirectObject();
            headerNumber = result.ObjectNumber;
            // Kept only for an entry that does not match, so a valid document adds nothing here.
            if (headerNumber != objectNumber && CanRecord(mark))
                _plainOutcomes[KeyOf(offset)] = new PlainOutcome(null, null, headerNumber, CostSince(mark));
            return result;
        }
        catch (InvalidDataException ex) when (RememberPlain(offset, ex, mark))
        {
            throw;
        }
        finally
        {
            Work.Recognitions += parser.Recognitions;
            Work.PlainParses += parser.RefusedCheaply ? 0 : 1;
            Close(mark);
        }
    }

    // The Remember methods run as exception filters and answer false: the exception is never caught,
    // so it reaches the caller with the stack trace it was thrown with.
    private bool RememberPlain(int offset, InvalidDataException ex, RunMark mark)
    {
        _parseHasFailed = true;
        if (CanRecord(mark))
            _plainOutcomes[KeyOf(offset)] = new PlainOutcome(ex.Message, ex.InnerException, -1, CostSince(mark));
        Close(mark);
        return false;
    }

    // A cached object stream for this container number, from the number or the bytes it leads to.
    private ObjStmEntry SharedObjectStream(int containerObjNum, XrefEntry containerEntry)
    {
        var offset = CheckedOffset(containerEntry.Offset);
        var mark = Mark();
        try
        {
            if (_objStmByHeader.Count > 0 || _containerFailures.Count > 0)
            {
                var header = KeyOf(offset);
                foreach (var generation in (ReadOnlySpan<int>)[AnyGeneration, containerEntry.Generation])
                {
                    if (_objStmByHeader.TryGetValue((header, generation), out var shared) && Usable(shared.Cost))
                    {
                        Take(shared.Cost);
                        _objStmCache[containerObjNum] = shared;
                        Exclude(mark);
                        return shared;
                    }

                    if (_containerFailures.TryGetValue((header, generation), out var failed) && Usable(failed.Cost))
                    {
                        Take(failed.Cost);
                        // Before the throw: an enclosing run's filter reads _deepest ahead of the finally.
                        Close(mark);
                        throw new InvalidDataException(
                            failed.Template is null ? failed.Message : Fill(failed.Template, containerObjNum, containerEntry),
                            failed.Inner);
                    }
                }
            }

            var byGeneration = false;
            try
            {
                var entry = LoadObjectStreamCore(containerObjNum, containerEntry, ref byGeneration);
                entry.Cost = CostSince(mark);
                _objStmCache[containerObjNum] = entry;
                if (CanRecord(mark))
                    _objStmByHeader[(KeyOf(offset), byGeneration ? containerEntry.Generation : AnyGeneration)] = entry;
                Exclude(mark);
                return entry;
            }
            catch (InvalidDataException ex)
                when (RememberContainer(offset, containerObjNum, byGeneration ? containerEntry.Generation : AnyGeneration, ex, mark))
            {
                throw;
            }
        }
        finally
        {
            Close(mark);
        }
    }

    private bool RememberContainer(
        int offset, int containerObjNum, int generation, InvalidDataException ex, RunMark mark)
    {
        _parseHasFailed = true;
        if (CanRecord(mark))
        {
            var template = _containerFault is { } fault
                && ReferenceEquals(fault.Exception, ex) && fault.Container == containerObjNum
                    ? fault.Template
                    : null;
            _containerFailures[(KeyOf(offset), generation)] =
                new ContainerFailure(template, ex.Message, ex.InnerException, CostSince(mark));
        }

        Close(mark);
        return false;
    }

    // A message of LoadObjectStreamCore about its own container. "\0n" stands for the container number
    // and "\0o" for the entry's offset, the two parts that differ between entries sharing the failure.
    private InvalidDataException ContainerError(int containerObjNum, XrefEntry containerEntry, string template)
    {
        var exception = new InvalidDataException(Fill(template, containerObjNum, containerEntry));
        _containerFault = (exception, containerObjNum, template);
        return exception;
    }

    private static string Fill(string template, int containerObjNum, XrefEntry containerEntry) => template
        .Replace("\0n", $"{containerObjNum}", StringComparison.Ordinal)
        .Replace("\0o", $"{containerEntry.Offset}", StringComparison.Ordinal);

    // RC4 and AES-128 derive the key of a stream from its object number and generation (ISO 32000-1
    // §7.6.2, Algorithm 1). AES-256 does not use either.
    private static bool KeysByGeneration(CryptFilterMethod method) =>
        method is CryptFilterMethod.Rc4 or CryptFilterMethod.Aes128;

    private bool AnyFilterKeysByGeneration() =>
        KeysByGeneration(_decryptor!.StreamFilter)
        || (_embeddedFileFilter is { } embedded && KeysByGeneration(embedded))
        || _cryptFilterTable.Values.Any(KeysByGeneration);

    private bool RememberMember(ObjStmEntry entry, int absoluteOffset, InvalidDataException ex)
    {
        _parseHasFailed = true;
        if (Remembering)
            (entry.MemberFailures ??= new())[absoluteOffset] = new MemberFailure(ex.Message, ex.InnerException);
        return false;
    }
}
