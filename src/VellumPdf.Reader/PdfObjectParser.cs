// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Core;

namespace VellumPdf.Reader;

/// <summary>
/// Parses PDF objects from a raw byte buffer per ISO 32000-2 §7.3.
/// Works over a <see cref="PdfLexer"/>; can parse a single primitive object,
/// a top-level indirect object (<c>N G obj … endobj</c>), or a stream.
/// </summary>
internal sealed class PdfObjectParser
{
    private readonly PdfLexer _lexer;

    // Optional resolver for an indirect /Length (/Length N 0 R), supplied by the document reader
    // which owns the xref. Without it, an indirect /Length falls back to the endstream scan.
    private readonly Func<PdfIndirectReference, long?>? _resolveLength;

    // Guards against unbounded recursion on hostile input (e.g. deeply nested
    // "[[[[…" or "<</a<</a…"). A StackOverflowException is uncatchable in .NET, so
    // we cap the array/dictionary nesting depth and throw a recoverable exception.
    private const int MaxNestingDepth = 256;
    private int _depth;

    // Scan mode (#610), used only by the cross-reference reconstruction walk. A failed parse there
    // is the ordinary case, not the exceptional one: the walk resyncs after the failure and parses
    // again, so a run of '[' fails at every byte of the run. Failing by exception from nesting depth
    // d costs allocation in proportion to d: a parse of 300 '[' (it fails at the 257th) measured
    // 291 bytes per level, 100 unterminated '[' measured 205, and a successful 256-deep '[...]'
    // measured 175 (direct calls to ParseObject, net10.0 Release). Those totals are what was
    // measured; how much of a failing parse's figure is the exception and how much the objects it
    // built before failing was not separated. On v2.3.3 a 4 KiB run of '[' therefore allocated 293 MB.
    //
    // Scan mode is therefore a recognizer: it walks the same tokens and nesting, applies exactly the
    // checks the throwing parser applies, and builds nothing. A failure is a return value, at the
    // lexer position the throw would have left. Only when the recognizer accepts does
    // TryParseObjectScan parse the same span again with the ordinary parser to build the object, so
    // allocation on the accept path is in proportion to the span accepted: the walk then advances
    // past that span, and Phase B3 parses each distinct member offset once. Any exception type other
    // than InvalidDataException still propagates unchanged.
    private readonly bool _scan;

    // Set by RecognizeDictionary(topLevel: true); read by TryParseCatalogScan.
    private bool _typeIsCatalog;

    // Set only inside TryRecognize, so that the reconstruction walk, which refuses at every byte of a
    // hostile run, builds no message it would not read.
    private bool _explain;
    private string? _failure;

    private PdfObjectParser(PdfLexer lexer, bool scan)
    {
        _lexer = lexer;
        _scan = scan;
    }

    /// <summary>
    /// Creates a parser over <paramref name="data"/> at <paramref name="offset"/> whose
    /// <see cref="TryParseObjectScan"/> and <see cref="ProbeIndirectObjectHeader"/> report a
    /// malformed construct without throwing from nested frames. For the reconstruction walk only.
    /// </summary>
    internal static PdfObjectParser CreateForScan(ReadOnlyMemory<byte> data, int offset) =>
        new(new PdfLexer(data, offset), scan: true);

    /// <summary>Creates a parser backed by <paramref name="lexer"/>.</summary>
    public PdfObjectParser(PdfLexer lexer, Func<PdfIndirectReference, long?>? lengthResolver = null)
    {
        _lexer = lexer;
        _resolveLength = lengthResolver;
    }

    /// <summary>
    /// Creates a parser over <paramref name="data"/> starting at <paramref name="offset"/>.
    /// </summary>
    public PdfObjectParser(ReadOnlyMemory<byte> data, int offset = 0, Func<PdfIndirectReference, long?>? lengthResolver = null)
        : this(new PdfLexer(data, offset), lengthResolver) { }

    /// <summary>Current byte position within the underlying buffer.</summary>
    public int Position => _lexer.Position;

    /// <summary>
    /// Whether an unescaped end-of-line marker inside a literal string decodes to one 0Ah
    /// (ISO 32000-2, 7.3.4.2). Off by default, which keeps the bytes as they stand in the file.
    /// </summary>
    /// <remarks>
    /// Off is required wherever the string is still ciphertext. In an encrypted document the bytes
    /// between the parentheses are the encrypted string, written by a producer that escaped only
    /// <c>(</c>, <c>)</c> and <c>\</c>, so a 0Dh in them is data. Folding it into 0Ah (and dropping a
    /// 0Ah after a 0Dh) corrupts the ciphertext before the security handler sees it. The same holds
    /// for the <c>/Encrypt</c> dictionary's <c>/O</c>, <c>/U</c>, <c>/OE</c> and <c>/UE</c> and the
    /// trailer <c>/ID</c>, which feed key derivation as raw bytes. On for strings in the objects of
    /// an unencrypted file, in object stream members and in content streams, which are plain text.
    /// The trailer, cross-reference and reconstruction parsers leave it off.
    /// </remarks>
    internal bool NormalizeEndOfLine { get; init; }

    /// <summary>
    /// Whether an array or a dictionary value is checked by the recognizer before the throwing parser
    /// builds it (#617). A value the recognizer refuses then costs one exception, thrown from the top,
    /// and nothing is built. A value it accepts is lexed twice, so the reader turns this on only
    /// after a parse of the document has failed.
    /// </summary>
    internal bool CheapRefusal { get; init; }

    /// <summary>How many values <see cref="CheapRefusal"/> has had checked.</summary>
    internal int Recognitions { get; private set; }

    /// <summary>Whether <see cref="CheapRefusal"/> refused a value without running the throwing parser.</summary>
    internal bool RefusedCheaply { get; private set; }

    /// <summary>
    /// Whether <see cref="ParseObject"/> would accept what follows <see cref="Position"/>, which does
    /// not move. Where it would not, <paramref name="failureMessage"/> is the message of the
    /// <see cref="InvalidDataException"/> it would throw.
    /// </summary>
    internal bool TryRecognize(out string? failureMessage)
    {
        var start = _lexer.Position;
        _explain = true;
        _failure = null;
        _depth = 0;
        var accepted = RecognizeObject();
        _lexer.Seek(start);
        _depth = 0;
        _explain = false;
        failureMessage = accepted ? null : _failure;
        return accepted;
    }

    // Called at the start of a value that is an array or a dictionary, before anything is built.
    private void RefuseCheaply()
    {
        Recognitions++;
        if (TryRecognize(out var message))
            return;

        RefusedCheaply = true;
        throw new InvalidDataException(message);
    }

    // ── Public API consumed by Phase 2 xref resolver ──────────────────────

    /// <summary>
    /// Parses one primitive PDF object from the current position.
    /// Handles: null, boolean, integer, real, name, literal string, hex string, array, dictionary.
    /// Does NOT handle indirect-object wrappers (<c>N G obj</c>) or streams;
    /// use <see cref="ParseIndirectObject"/> for those.
    /// </summary>
    /// <exception cref="InvalidDataException">On malformed PDF.</exception>
    public PdfObject ParseObject()
    {
        _lexer.SkipWhitespaceAndComments();
        if (_lexer.AtEnd)
            throw new InvalidDataException(EndOfInputMessage);

        if (CheapRefusal && _depth == 0 && (_lexer.TryPeek() == (byte)'[' || PeekIsDict()))
            RefuseCheaply();

        var token = _lexer.NextToken();
        return token.Kind switch
        {
            TokenKind.Keyword => ParseKeywordObject(token),
            TokenKind.Integer => ParseIntegerOrReference(token),
            TokenKind.Real => ParseReal(token),
            TokenKind.Name => ParseName(token),
            TokenKind.LiteralString => DecodeLiteralString(token.Raw, NormalizeEndOfLine),
            TokenKind.HexString => DecodeHexString(token.Raw),
            TokenKind.ArrayBegin => ParseArray(),
            TokenKind.DictBegin => ParseDictionary(),
            TokenKind.EndOfInput => throw new InvalidDataException(EndOfInputMessage),
            _ => throw new InvalidDataException(UnexpectedTokenMessage(token.Kind)),
        };
    }

    /// <summary>
    /// <see cref="ParseObject"/> for a parser made by <see cref="CreateForScan"/>: returns
    /// <see langword="false"/> where <see cref="ParseObject"/> would throw
    /// <see cref="InvalidDataException"/>, leaving <see cref="Position"/> exactly where that throw
    /// would have left it.
    /// </summary>
    internal bool TryParseObjectScan(out PdfObject? value)
    {
        var start = _lexer.Position;
        _depth = 0;
        if (!RecognizeObject())
        {
            value = null;
            return false;
        }

        _lexer.Seek(start);
        _depth = 0;
        try
        {
            value = ParseObject();
        }
        catch (InvalidDataException)
        {
            // The recognizer accepted what the parser refuses. They are meant to agree exactly, and a
            // test pins that, but if a later edit lets them diverge, the answer must still be the one
            // the throwing parser gives: a failure, at the position it threw from, as in v2.3.3. Without
            // this the divergence would escape from PdfReader.Open instead of being resynced past.
            value = null;
            return false;
        }

        return true;
    }

    /// <summary>
    /// For a parser made by <see cref="CreateForScan"/>: returns a dictionary only when
    /// <see cref="TryParseObjectScan"/> would return one whose own <c>/Type</c> is the name
    /// <c>/Catalog</c>, and <see langword="false"/> otherwise (a malformed span, a value that is not a
    /// dictionary, or a dictionary of another type). It decides that by recognising the span without
    /// building anything, from the dictionary's own keys, and builds the dictionary only when it is a
    /// catalog. Nested values are never built for a span that is not one, so a dictionary that carries
    /// a large nested value at every level allocates nothing in proportion to that value when it is
    /// refused. The CPU time is still proportional to the nesting levels times the span. A caller
    /// that wants only a catalog (reconstruction's last-resort search) uses it in place of
    /// <see cref="TryParseObjectScan"/>.
    /// </summary>
    internal bool TryParseCatalogScan(out PdfDictionary? catalog)
    {
        catalog = null;
        var start = _lexer.Position;
        _depth = 0;
        _typeIsCatalog = false;
        try
        {
            _lexer.SkipWhitespaceAndComments();
            if (_lexer.AtEnd || _lexer.NextToken().Kind != TokenKind.DictBegin)
                return false;
        }
        catch (InvalidDataException)
        {
            return false;
        }

        if (!RecognizeDictionary(topLevel: true) || !_typeIsCatalog)
            return false;

        _lexer.Seek(start);
        _depth = 0;
        try
        {
            _lexer.SkipWhitespaceAndComments();
            _lexer.NextToken(); // the '<<' recognised above
            catalog = ParseDictionary();
        }
        catch (InvalidDataException)
        {
            // As in TryParseObjectScan: if the recognizer and the parser ever diverge, the answer is
            // the throwing parser's.
            return false;
        }

        return true;
    }

    // The probe's caller catches InvalidDataException and reads Position, so a recognizer failure is
    // turned back into one here, at the top of the probe where it costs three frames, not 2d. On
    // acceptance the lexer is rewound and the span is parsed for real.
    private PdfObject RecognizedObjectOrThrow()
    {
        var start = _lexer.Position;
        _depth = 0;
        if (!RecognizeObject())
            throw new InvalidDataException($"Malformed PDF object at offset {_lexer.Position}.");
        _lexer.Seek(start);
        _depth = 0;
        return ParseObject();
    }

    // Called with the lexer just past '<<', as ParseDictionary is.
    private PdfDictionary RecognizedDictionaryOrThrow()
    {
        var start = _lexer.Position;
        _depth = 0;
        if (!RecognizeDictionary())
            throw new InvalidDataException($"Malformed PDF dictionary at offset {_lexer.Position}.");
        _lexer.Seek(start);
        _depth = 0;
        return ParseDictionary();
    }

    // Each Recognize* method mirrors the Parse* method of the same name case for case, in the same
    // order, so a failure leaves the lexer where the throw would have. They differ in building
    // nothing: no PdfInteger, PdfName, string or list.
    private bool RecognizeObject()
    {
        Token token;
        try
        {
            _lexer.SkipWhitespaceAndComments();
            if (_lexer.AtEnd)
                return Refuse(EndOfInputMessage);
            token = _lexer.NextToken();
        }
        catch (InvalidDataException ex)
        {
            return Refuse(ex.Message);
        }

        switch (token.Kind)
        {
            case TokenKind.ArrayBegin:
                return RecognizeArray();
            case TokenKind.DictBegin:
                return RecognizeDictionary();
            case TokenKind.EndOfInput:
                return Refuse(EndOfInputMessage);
        }

        try
        {
            switch (token.Kind)
            {
                case TokenKind.Keyword:
                    var raw = token.Raw.Span;
                    if (raw.SequenceEqual("true"u8) || raw.SequenceEqual("false"u8) || raw.SequenceEqual("null"u8))
                        return true;
                    return _explain && Refuse(KeywordMessage(raw));
                case TokenKind.Integer:
                    return RecognizeIntegerOrReference(token);
                case TokenKind.Real:
                    if (!double.TryParse(token.Raw.Span, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                        return _explain && Refuse(MalformedRealMessage(token.Raw.Span));
                    return double.IsFinite(d) || (_explain && Refuse(RealOutOfRangeMessage(token.Raw.Span)));
                case TokenKind.Name:
                    return token.Raw.Length > 1 || Refuse(EmptyNameMessage); // ParseName's refusal.
                case TokenKind.LiteralString:
                    return true; // DecodeLiteralString has no failure path.
                case TokenKind.HexString:
                    var body = token.Raw.Span[1..^1];
                    return IsValidHexString(body, out var bad) || (_explain && Refuse(HexDigitMessage(bad)));
                default:
                    return _explain && Refuse(UnexpectedTokenMessage(token.Kind));
            }
        }
        catch (InvalidDataException ex)
        {
            return Refuse(ex.Message);
        }
    }

    // ParseIntegerOrReference: the peeks and the Seeks are repeated exactly because a failure's
    // lexer position is observable (the reconstruction walk charges and resyncs from it).
    private bool RecognizeIntegerOrReference(Token firstIntToken)
    {
        var savedPos = _lexer.Position;

        _lexer.SkipWhitespaceAndComments();
        if (_lexer.AtEnd)
            return RecognizeInteger(firstIntToken.Raw);

        var peekTok = _lexer.NextToken();
        if (peekTok.Kind == TokenKind.Integer)
        {
            var savedPos2 = _lexer.Position;
            _lexer.SkipWhitespaceAndComments();
            if (!_lexer.AtEnd)
            {
                var peekTok2 = _lexer.NextToken();
                if (peekTok2.Kind == TokenKind.Keyword && IsKeyword(peekTok2.Raw, "R"u8))
                {
                    // ParseObjectNumber on the object number; the generation is parsed leniently and
                    // cannot fail.
                    if (!TryParseLong(firstIntToken.Raw, out var objNum))
                        return RecognizeInteger(firstIntToken.Raw);
                    return objNum is >= 0 and <= int.MaxValue
                        || (_explain && Refuse(NumberOutOfRangeMessage("indirect reference object number", objNum)));
                }
                _lexer.Seek(savedPos2);
            }
            _lexer.Seek(savedPos);
            return RecognizeInteger(firstIntToken.Raw);
        }

        _lexer.Seek(savedPos);
        return RecognizeInteger(firstIntToken.Raw);
    }

    private bool RecognizeInteger(ReadOnlyMemory<byte> raw) =>
        TryParseLong(raw, out _) || (_explain && Refuse(MalformedIntegerMessage(raw.Span)));

    private bool RecognizeArray()
    {
        if (++_depth > MaxNestingDepth)
            return Refuse(NestingMessage);
        while (true)
        {
            try
            {
                _lexer.SkipWhitespaceAndComments();
                if (_lexer.AtEnd)
                    return Refuse(UnterminatedArrayMessage);
                if (_lexer.TryPeek() == (byte)']')
                {
                    _lexer.NextToken(); // consume ArrayEnd
                    break;
                }
            }
            catch (InvalidDataException ex)
            {
                return Refuse(ex.Message);
            }

            if (!RecognizeObject())
                return false;
        }

        _depth--;
        return true;
    }

    // topLevel is set only for the dictionary TryParseCatalogScan starts from: it records, in
    // _typeIsCatalog, whether that dictionary's own /Type is the name /Catalog. A later /Type replaces
    // an earlier one, as PdfDictionary.Set does when ParseDictionary builds the same span.
    private bool RecognizeDictionary(bool topLevel = false)
    {
        if (++_depth > MaxNestingDepth)
            return Refuse(NestingMessage);
        while (true)
        {
            try
            {
                _lexer.SkipWhitespaceAndComments();
                if (_lexer.AtEnd)
                    return Refuse(UnterminatedDictionaryMessage);
                var tok = _lexer.NextToken();
                if (tok.Kind == TokenKind.DictEnd)
                    break;
                if (tok.Kind != TokenKind.Name)
                    return _explain && Refuse(NameKeyMessage(tok.Kind));
                if (tok.Raw.Length <= 1)
                    return Refuse(EmptyNameMessage);
                if (topLevel && NameTokenEquals(tok.Raw.Span, "Type"u8))
                    _typeIsCatalog = NextTokenIsCatalogName();
            }
            catch (InvalidDataException ex)
            {
                return Refuse(ex.Message);
            }

            if (!RecognizeObject())
                return false;
        }

        _depth--;
        return true;
    }

    // Whether the value that follows is the name /Catalog. Reads one token and puts the lexer back, so
    // the caller recognises the value in full afterwards, as it does for every other key.
    private bool NextTokenIsCatalogName()
    {
        var saved = _lexer.Position;
        try
        {
            _lexer.SkipWhitespaceAndComments();
            if (_lexer.AtEnd)
                return false;
            var token = _lexer.NextToken();
            return token.Kind == TokenKind.Name && NameTokenEquals(token.Raw.Span, "Catalog"u8);
        }
        catch (InvalidDataException)
        {
            return false;
        }
        finally
        {
            _lexer.Seek(saved);
        }
    }

    private static bool TryParseLong(ReadOnlyMemory<byte> raw, out long value) =>
        long.TryParse(raw.Span, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

    // DecodeHexString's one failure: a byte that is neither whitespace nor a hex digit.
    private static bool IsValidHexString(ReadOnlySpan<byte> body, out byte bad)
    {
        bad = 0;
        foreach (var b in body)
        {
            if (b is 0 or 9 or 10 or 12 or 13 or 32)
                continue;
            if (HexDigit(b) < 0)
            {
                bad = b;
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Parses a top-level indirect object starting at the current position:
    /// <c>N G obj … endobj</c> (ISO 32000-2 §7.3.10).
    /// If the object value is a <see cref="PdfDictionary"/> immediately followed
    /// by the <c>stream</c> keyword, the stream body is captured as a
    /// <see cref="ParsedStream"/>; the returned <see cref="IndirectObjectResult.Value"/>
    /// will be <see langword="null"/> and <see cref="IndirectObjectResult.Stream"/> non-null.
    /// </summary>
    /// <exception cref="InvalidDataException">On malformed PDF.</exception>
    public IndirectObjectResult ParseIndirectObject()
    {
        // Expect: integer (obj-num), integer (gen), keyword "obj"
        var objNumTok = ExpectToken(TokenKind.Integer, "object number");
        var genTok = ExpectToken(TokenKind.Integer, "generation number");
        var objKw = ExpectToken(TokenKind.Keyword, "'obj' keyword");

        if (!IsKeyword(objKw.Raw, "obj"u8))
            // Excerpted for the same reason as ParseKeywordObject (#406): a keyword token has no
            // length bound, and this message is one PdfPreflight's per-rule catch retains.
            throw new InvalidDataException(
                $"Expected 'obj' keyword, got "
                + $"'{DiagnosticExcerpt.Quote(Encoding.Latin1.GetString(objKw.Raw.Span), objKw.Raw.Length)}' "
                + $"at offset {_lexer.Position}.");

        var objectNumber = ParseObjectNumber(objNumTok.Raw, "object number");
        var generation = ParseObjectNumber(genTok.Raw, "generation number");

        // Parse the value
        _lexer.SkipWhitespaceAndComments();

        // peek: is the value a dictionary that might be followed by 'stream'?
        if (_lexer.TryPeek() == (byte)'<' && PeekIsDict())
        {
            if (CheapRefusal)
                RefuseCheaply();
            _lexer.NextToken(); // consumes <<, returns DictBegin
            var dict = ParseDictionary();

            // Check for 'stream' keyword after the dictionary
            _lexer.SkipWhitespaceAndComments();
            if (!_lexer.AtEnd && TryPeekKeyword("stream"u8))
            {
                var stream = ParseStreamBody(dict, objectNumber, generation);
                return new IndirectObjectResult(objectNumber, generation, null, stream);
            }

            // Not a stream — check for an indirect reference inside the dict value
            // (already fully parsed as a dict); now expect endobj
            ExpectEndobj();
            return new IndirectObjectResult(objectNumber, generation, dict, null);
        }

        var value = ParseObject();
        ExpectEndobj();
        return new IndirectObjectResult(objectNumber, generation, value, null);
    }

    /// <summary>
    /// Parses the <c>N G obj</c> header and the object's value like <see cref="ParseIndirectObject"/>
    /// does, but stops the instant a <c>stream</c> keyword is confirmed — it does not attempt to
    /// resolve <c>/Length</c> or locate <c>endstream</c>. Exists for a caller willing to determine
    /// the body's own extent itself, more cheaply than a blind scan, when it already has independent
    /// evidence about where a stream's declared length should land: cross-reference reconstruction
    /// (<c>XrefReconstructor</c>, #184) verifies a resolved <c>/Length</c> with a bounded byte check
    /// at the position it names, reserving a wider scan for when that check fails. Splitting the two
    /// lets a caller bound the cost of the header probe itself (a dictionary alone is cheap to reach)
    /// independently of how far away the real body terminator might be.
    /// </summary>
    /// <exception cref="InvalidDataException">On malformed PDF.</exception>
    public HeaderProbeResult ProbeIndirectObjectHeader()
    {
        var objNumTok = ExpectToken(TokenKind.Integer, "object number");
        var genTok = ExpectToken(TokenKind.Integer, "generation number");
        var objKw = ExpectToken(TokenKind.Keyword, "'obj' keyword");

        if (!IsKeyword(objKw.Raw, "obj"u8))
            // Excerpted, not interpolated whole (#406): a keyword token has no length bound
            // (Annex C.1). Unlike ParseIndirectObject's identical check, this method's only two
            // callers are both in XrefReconstructor (#184), and both catch InvalidDataException
            // here and discard it — the message reaches no consumer, PdfPreflight's per-rule catch
            // included. Excerpting still matters: building the unbounded string is itself the
            // per-throw cost a huge keyword pays regardless of who ends up seeing the result.
            throw new InvalidDataException(
                $"Expected 'obj' keyword, got "
                + $"'{DiagnosticExcerpt.Quote(Encoding.Latin1.GetString(objKw.Raw.Span), objKw.Raw.Length)}' "
                + $"at offset {_lexer.Position}.");

        var objectNumber = ParseObjectNumber(objNumTok.Raw, "object number");
        var generation = ParseObjectNumber(genTok.Raw, "generation number");

        _lexer.SkipWhitespaceAndComments();

        if (_lexer.TryPeek() == (byte)'<' && PeekIsDict())
        {
            _lexer.NextToken(); // consumes <<, returns DictBegin
            var dict = _scan ? RecognizedDictionaryOrThrow() : ParseDictionary();

            _lexer.SkipWhitespaceAndComments();
            if (!_lexer.AtEnd && TryPeekKeyword("stream"u8))
            {
                _lexer.NextToken(); // consume the 'stream' keyword token
                SkipStreamNewline();
                var bodyStart = _lexer.Position;
                return new HeaderProbeResult(objectNumber, generation, dict, true, bodyStart);
            }

            ExpectEndobj();
            return new HeaderProbeResult(objectNumber, generation, dict, false, 0);
        }

        var value = _scan ? RecognizedObjectOrThrow() : ParseObject();
        ExpectEndobj();
        return new HeaderProbeResult(objectNumber, generation, value, false, 0);
    }

    // ── Private helpers ────────────────────────────────────────────────────

    private bool PeekIsDict()
    {
        var pos = _lexer.Position;
        if (pos + 1 >= _lexer.Length) return false;
        var s = _lexer.Slice(pos, 2);
        return s.Span[0] == (byte)'<' && s.Span[1] == (byte)'<';
    }

    private bool TryPeekKeyword(ReadOnlySpan<byte> keyword)
    {
        var pos = _lexer.Position;
        var remaining = _lexer.Length - pos;
        if (remaining < keyword.Length) return false;
        var slice = _lexer.Slice(pos, keyword.Length).Span;
        if (!slice.SequenceEqual(keyword)) return false;
        // must be followed by whitespace or delimiter or end
        if (pos + keyword.Length < _lexer.Length)
        {
            var next = _lexer.Slice(pos + keyword.Length, 1).Span[0];
            if (!IsWhitespaceOrDelimiter(next)) return false;
        }
        return true;
    }

    // Delegates to PdfLexer's own Table 1/Table 2 classification rather than repeating it, so this
    // and the cross-reference reconstruction walker (XrefReconstructor, #184) cannot drift apart.
    private static bool IsWhitespaceOrDelimiter(byte b) =>
        PdfLexer.IsWhitespaceByte(b) || PdfLexer.IsDelimiterByte(b);

    private PdfObject ParseKeywordObject(Token token)
    {
        var raw = token.Raw.Span;
        if (raw.SequenceEqual("true"u8)) return PdfBoolean.True;
        if (raw.SequenceEqual("false"u8)) return PdfBoolean.False;
        if (raw.SequenceEqual("null"u8)) return PdfNull.Instance;
        throw new InvalidDataException(KeywordMessage(token.Raw.Span));
    }

    /// <summary>
    /// Parses an integer token; peeks ahead to see if it forms an indirect reference
    /// (N G R) or just a plain integer.
    /// </summary>
    private PdfObject ParseIntegerOrReference(Token firstIntToken)
    {
        // Save position before peeking
        var savedPos = _lexer.Position;

        _lexer.SkipWhitespaceAndComments();
        if (_lexer.AtEnd)
            return new PdfInteger(ParseLong(firstIntToken.Raw));

        var peekTok = _lexer.NextToken();
        if (peekTok.Kind == TokenKind.Integer)
        {
            // Could be generation number — peek one more
            var savedPos2 = _lexer.Position;
            _lexer.SkipWhitespaceAndComments();
            if (!_lexer.AtEnd)
            {
                var peekTok2 = _lexer.NextToken();
                if (peekTok2.Kind == TokenKind.Keyword && IsKeyword(peekTok2.Raw, "R"u8))
                {
                    // The object number is validated through the same helper the "N G obj" header
                    // uses: an unchecked narrowing here silently aliased an out-of-range object
                    // number onto a real object — "4294967297 0 R" resolved to object 1 — so a
                    // crafted document could make this library resolve a different object graph
                    // than any other reader, and a conformance verdict would then describe content
                    // the document does not actually reference. Throwing is the right response there
                    // because the wrapped value ALIASES a real, different object.
                    //
                    // The generation gets the opposite treatment. It must carry through at all (ISO
                    // 32000-2 §7.3.10) — dropping it made every reference read from a document look
                    // like generation 0, rejecting any object legitimately at a nonzero generation as
                    // though it did not exist — but an out-of-range generation cannot alias onto
                    // anything: it simply cannot equal any legitimate xref-recorded generation, which
                    // is already the correct "no match" outcome. Aborting the whole document over a
                    // reference that will never resolve anyway is strictly worse, so this is parsed
                    // leniently instead of through ParseObjectNumber.
                    var objNum = ParseObjectNumber(firstIntToken.Raw, "indirect reference object number");
                    var gen = ParseGenerationLenient(peekTok.Raw);
                    return new PdfIndirectReference(objNum, gen);
                }
                // Back up — not an R keyword
                _lexer.Seek(savedPos2);
            }
            // Back up — not a reference
            _lexer.Seek(savedPos);
            return new PdfInteger(ParseLong(firstIntToken.Raw));
        }

        // Back up
        _lexer.Seek(savedPos);
        return new PdfInteger(ParseLong(firstIntToken.Raw));
    }

    private static PdfReal ParseReal(Token token)
    {
        if (!double.TryParse(token.Raw.Span, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
            throw new InvalidDataException(MalformedRealMessage(token.Raw.Span));

        // ISO 32000-2 §7.3.3 gives real numbers an implementation-limited range (Annex C.2 /
        // Table C.1); a literal with 310 or more integer digits parses to +/-Infinity under
        // double.TryParse instead of failing, and PdfReal's constructor rejects that with
        // ArgumentException rather than InvalidDataException. Every caller in this parser expects
        // malformed input to surface as InvalidDataException, so this is normalised here instead
        // of leaking a different exception type out of an otherwise-successful parse.
        if (!double.IsFinite(d))
            throw new InvalidDataException(RealOutOfRangeMessage(token.Raw.Span));

        return new PdfReal(d);
    }

    /// <summary>
    /// Decodes a <see cref="TokenKind.Name"/> token's raw bytes (including the leading <c>/</c>) into
    /// a <see cref="PdfName"/>, applying <c>#XX</c> escapes (ISO 32000-2 §7.3.5). Internal, not
    /// private, so <c>ContentInterpreter</c>'s own name-operand decoding shares this rather than
    /// duplicating it.
    /// </summary>
    // Decodes the #XX escapes of a name's bytes (without the leading '/') into buf, which must be at
    // least as long as raw, and returns the decoded length. ParseName and the allocation-free name
    // comparison of the catalog probe both use it, so they cannot disagree about what a name is.
    private static int DecodeNameBytes(ReadOnlySpan<byte> raw, Span<byte> buf)
    {
        var len = 0;
        var i = 0;
        while (i < raw.Length)
        {
            var c = raw[i];
            if (c == (byte)'#' && i + 2 < raw.Length)
            {
                var hi = HexDigit(raw[i + 1]);
                var lo = HexDigit(raw[i + 2]);
                if (hi >= 0 && lo >= 0)
                {
                    buf[len++] = (byte)((hi << 4) | lo);
                    i += 3;
                    continue;
                }
            }
            buf[len++] = c;
            i++;
        }
        return len;
    }

    // Whether a name token (raw includes the leading '/') decodes to expected, without allocating. A
    // name decodes to at least a third of its raw length, so a longer one cannot match.
    private static bool NameTokenEquals(ReadOnlySpan<byte> rawWithSlash, ReadOnlySpan<byte> expected)
    {
        var raw = rawWithSlash[1..];
        if (raw.Length > expected.Length * 3)
            return false;
        Span<byte> buf = stackalloc byte[expected.Length * 3];
        var len = DecodeNameBytes(raw, buf);
        return len == expected.Length && buf[..len].SequenceEqual(expected);
    }

    internal static PdfName ParseName(Token token)
    {
        // token.Raw includes the leading '/'
        var raw = token.Raw.Span[1..]; // skip '/'
        if (raw.IsEmpty)
            throw new InvalidDataException(EmptyNameMessage);

        var buf = new byte[raw.Length]; // at most as long as raw
        var len = DecodeNameBytes(raw, buf);
        // Names are ISO Latin-1 bytes decoded as UTF-8 when possible; store as string
        return new PdfName(Encoding.Latin1.GetString(buf, 0, len));
    }

    private static int HexDigit(byte b) => b switch
    {
        >= (byte)'0' and <= (byte)'9' => b - '0',
        >= (byte)'a' and <= (byte)'f' => b - 'a' + 10,
        >= (byte)'A' and <= (byte)'F' => b - 'A' + 10,
        _ => -1,
    };

    private PdfArray ParseArray()
    {
        if (++_depth > MaxNestingDepth)
            throw new InvalidDataException(NestingMessage);
        try
        {
            var items = new List<PdfObject>();
            while (true)
            {
                _lexer.SkipWhitespaceAndComments();
                if (_lexer.AtEnd)
                    throw new InvalidDataException(UnterminatedArrayMessage);
                if (_lexer.TryPeek() == (byte)']')
                {
                    _lexer.NextToken(); // consume ArrayEnd
                    break;
                }
                items.Add(ParseObject());
            }
            return new PdfArray(items);
        }
        finally { _depth--; }
    }

    private PdfDictionary ParseDictionary()
    {
        if (++_depth > MaxNestingDepth)
            throw new InvalidDataException(NestingMessage);
        try
        {
            var dict = new PdfDictionary();
            while (true)
            {
                _lexer.SkipWhitespaceAndComments();
                if (_lexer.AtEnd)
                    throw new InvalidDataException(UnterminatedDictionaryMessage);

                var tok = _lexer.NextToken();
                if (tok.Kind == TokenKind.DictEnd)
                    break;

                if (tok.Kind != TokenKind.Name)
                    throw new InvalidDataException(NameKeyMessage(tok.Kind));

                var key = ParseName(tok);
                var value = ParseObject();
                dict.Set(key, value);
            }
            return dict;
        }
        finally { _depth--; }
    }

    // ── Stream parsing ─────────────────────────────────────────────────────

    private ParsedStream ParseStreamBody(PdfDictionary dict, int objectNumber, int generation)
    {
        // consume the 'stream' keyword token
        _lexer.NextToken();

        // Per spec: the keyword must be followed by CRLF or LF.
        // Skip exactly one line ending.
        SkipStreamNewline();

        var bodyStart = _lexer.Position;

        // Determine body length: prefer /Length when it's an in-range integer (direct, or an
        // indirect reference the reader can resolve). A negative or > int.MaxValue value is
        // malformed; fall back to the endstream scan rather than truncating on a wrapped cast.
        int bodyLen = -1;
        if (dict.TryGet(PdfName.Length, out var lenObj))
        {
            long? len = lenObj switch
            {
                PdfInteger pdfLen => pdfLen.Value,
                PdfIndirectReference r => _resolveLength?.Invoke(r),
                _ => null,
            };
            if (len is >= 0 and <= int.MaxValue)
                bodyLen = (int)len.Value;
        }

        if (bodyLen >= 0 && (long)bodyStart + bodyLen <= _lexer.Length)
        {
            // Prefer /Length, but only when 'endstream' actually follows the declared body. A wrong
            // /Length (a common real-world producer bug — off by a few bytes, or stale after an edit)
            // would otherwise truncate or over-read the stream; if the marker isn't where /Length
            // says it should be, fall through to scanning for it instead of failing the parse.
            var body = _lexer.Slice(bodyStart, bodyLen);
            _lexer.Seek(bodyStart + bodyLen);

            _lexer.SkipWhitespaceAndComments();

            // A token failure here is the same condition as "the marker is not where /Length said":
            // the byte at that offset does not begin 'endstream'. It has to be caught rather than
            // propagated, because the lexer refuses some bytes outright — ')', '{', '}', a lone '>' —
            // and letting that escape would fail the parse on a file the scan below recovers. An
            // encrypted body makes this ordinary rather than exotic: ciphertext is high-entropy, so a
            // stale /Length lands on one of those bytes a few percent of the time (seen for real on
            // poppler pdfattach output over an AES-256 document).
            var landedOnEndstream = false;
            try
            {
                var endTok = _lexer.NextToken();
                landedOnEndstream = endTok.Kind == TokenKind.Keyword && IsKeyword(endTok.Raw, "endstream"u8);
            }
            catch (InvalidDataException)
            {
                // Fall through to the scan.
            }

            if (landedOnEndstream)
                return new ParsedStream(dict, body, bodyStart, objectNumber, generation);
        }

        // No usable /Length, or /Length did not land on 'endstream' — locate the marker by scanning.
        return ScanToEndstream(dict, bodyStart, objectNumber, generation);
    }

    // Caps how far past bodyStart a single ScanToEndstream call will look. Without this, a file
    // packed with many streams whose own real terminator needs the fallback tiers below turns
    // recovery into O(streams x file size): each call would otherwise be free to walk arbitrarily
    // far past its own stream into everything that follows. A stream terminator is not tens of
    // megabytes away in any real file.
    private const int MaxEndstreamScanBytes = 64 * 1024 * 1024;

    private ParsedStream ScanToEndstream(PdfDictionary dict, int bodyStart, int objectNumber, int generation)
    {
        // ISO 32000-2 §7.3.8.1: the stream data is followed by an EOL, then 'endstream'. Taking the
        // first literal occurrence of those nine bytes (as this used to) is wrong whenever the
        // binary body itself contains them — plausible in an embedded font subset or a compressed
        // image — which silently truncated the body instead of reading it in full (#105).
        //
        // Three preference tiers, checked in scan order:
        //   1. What FOLLOWS the marker looks like the rest of the file ('endobj', or the next
        //      object's "N G obj" header) — checked independently of what precedes it. This is
        //      the strongest signal, so a candidate that satisfies it wins immediately even when
        //      the required EOL before 'stream'/'endstream' was omitted by the producer. Requiring
        //      the EOL here was itself a bug: it sent the scan past a real-but-nonconformant
        //      terminator looking for a "better" match, and a well-formed LATER object's own
        //      'endstream' would satisfy the old check and get picked instead — silently absorbing
        //      the endobj, the next object's header, and its dictionary into this stream's body.
        //   2. Preceded by an EOL, whatever follows — a weaker signal, used only when nothing in
        //      the (bounded) scan satisfies tier 1.
        //   3. The first literal occurrence, unconditionally — exactly what a naive scan finds.
        //      This is the floor: the hardening in tiers 1 and 2 must never leave the scan unable
        //      to find a marker that a naive first-match scan would have found.
        var scanLen = Math.Min(_lexer.Length - bodyStart, MaxEndstreamScanBytes);
        var span = _lexer.Slice(bodyStart, scanLen).Span;
        ReadOnlySpan<byte> marker = "endstream"u8;

        var literalFirst = -1;
        var eolPrecededFallback = -1;
        var chosen = -1;

        for (var i = 0; i <= span.Length - marker.Length; i++)
        {
            if (!span[i..].StartsWith(marker))
                continue;

            // Word boundary: 'endstream' must not be part of a longer token (e.g. "endstreamx").
            // This applies at every tier, including the unconditional tier-3 fallback.
            var afterIndex = i + marker.Length;
            if (afterIndex < span.Length && !IsWhitespaceOrDelimiter(span[afterIndex]))
                continue;

            if (literalFirst < 0)
                literalFirst = i;

            if (FollowedByPlausibleObjectBoundary(span, afterIndex))
            {
                chosen = i;
                break;
            }

            var precededByEol = i == 0 || span[i - 1] is (byte)'\n' or (byte)'\r';
            if (precededByEol && eolPrecededFallback < 0)
                eolPrecededFallback = i;
        }

        if (chosen < 0)
            chosen = eolPrecededFallback;
        if (chosen < 0)
            chosen = literalFirst;
        if (chosen < 0)
            throw new InvalidDataException(
                $"Could not find 'endstream' marker after stream starting at offset {bodyStart}.");

        var bodyEnd = chosen;
        if (bodyEnd > 0 && span[bodyEnd - 1] == (byte)'\n')
            bodyEnd--;
        if (bodyEnd > 0 && span[bodyEnd - 1] == (byte)'\r')
            bodyEnd--;

        var body = _lexer.Slice(bodyStart, bodyEnd);
        _lexer.Seek(bodyStart + chosen + marker.Length);
        return new ParsedStream(dict, body, bodyStart, objectNumber, generation);
    }

    /// <summary>
    /// True when, after skipping whitespace/comments at <paramref name="pos"/> (immediately past a
    /// candidate 'endstream'), the next bytes are 'endobj' or the next indirect object's
    /// "N G obj" header. Either is strong evidence this 'endstream' is the real terminator and not
    /// a coincidental byte run inside the stream's own binary data.
    /// </summary>
    private static bool FollowedByPlausibleObjectBoundary(ReadOnlySpan<byte> span, int pos)
    {
        var p = SkipWhitespaceAndComments(span, pos);
        if (p >= span.Length)
            return false;

        if (span[p..].StartsWith("endobj"u8))
        {
            var after = p + 6;
            return after >= span.Length || IsWhitespaceOrDelimiter(span[after]);
        }

        return LooksLikeObjectHeader(span, p);
    }

    private static bool LooksLikeObjectHeader(ReadOnlySpan<byte> span, int pos)
    {
        var p = pos;
        if (!TryReadDigitRun(span, ref p)) return false;
        if (!TrySkipRequiredWhitespace(span, ref p)) return false;
        if (!TryReadDigitRun(span, ref p)) return false;
        if (!TrySkipRequiredWhitespace(span, ref p)) return false;

        if (p + 3 > span.Length || span[p] != (byte)'o' || span[p + 1] != (byte)'b' || span[p + 2] != (byte)'j')
            return false;
        var after = p + 3;
        return after >= span.Length || IsWhitespaceOrDelimiter(span[after]);
    }

    private static bool TryReadDigitRun(ReadOnlySpan<byte> span, ref int pos)
    {
        var start = pos;
        while (pos < span.Length && span[pos] is >= (byte)'0' and <= (byte)'9')
            pos++;
        return pos > start;
    }

    private static bool TrySkipRequiredWhitespace(ReadOnlySpan<byte> span, ref int pos)
    {
        var start = pos;
        while (pos < span.Length && span[pos] is 0 or 9 or 10 or 12 or 13 or 32)
            pos++;
        return pos > start;
    }

    private static int SkipWhitespaceAndComments(ReadOnlySpan<byte> span, int pos)
    {
        while (pos < span.Length)
        {
            var b = span[pos];
            if (b == (byte)'%')
            {
                pos++;
                while (pos < span.Length && span[pos] is not (byte)'\n' and not (byte)'\r')
                    pos++;
            }
            else if (b is 0 or 9 or 10 or 12 or 13 or 32)
            {
                pos++;
            }
            else
            {
                break;
            }
        }
        return pos;
    }

    private void SkipStreamNewline()
    {
        // Per ISO 32000-2 §7.3.8.1: the stream keyword must be followed by
        // either a CARRIAGE RETURN and a LINE FEED or just a LINE FEED.
        // Whitespace-only lines are not allowed between 'stream' and body.
        if (_lexer.AtEnd) return;
        var b = _lexer.TryPeek();
        if (b == '\r')
        {
            _lexer.ReadByte(); // consume CR
            if (_lexer.TryPeek() == '\n')
                _lexer.ReadByte(); // consume LF
        }
        else if (b == '\n')
        {
            _lexer.ReadByte(); // consume LF
        }
    }

    // ── String decoders ────────────────────────────────────────────────────

    /// <summary>Decodes the raw literal-string token bytes (including '(' and ')') into a <see cref="PdfLiteralString"/>.</summary>
    internal static PdfLiteralString DecodeLiteralString(ReadOnlyMemory<byte> raw, bool normalizeEndOfLine = true)
    {
        // raw includes the outer ( and )
        var span = raw.Span[1..^1];
        var buf = new byte[span.Length]; // upper bound
        var len = 0;

        var i = 0;
        while (i < span.Length)
        {
            var c = span[i];
            if (normalizeEndOfLine && c == (byte)'\r')
            {
                // ISO 32000-2 7.3.4.2: an unescaped end-of-line marker inside a literal string is the
                // single byte 0Ah, whether it was CR, LF or CRLF. A CRLF pair must not yield two bytes.
                buf[len++] = (byte)'\n';
                i++;
                if (i < span.Length && span[i] == (byte)'\n')
                    i++;
                continue;
            }
            if (c != (byte)'\\')
            {
                buf[len++] = c;
                i++;
                continue;
            }
            // backslash escape
            i++;
            if (i >= span.Length) break; // trailing backslash — ignore per spec
            var esc = span[i];
            switch (esc)
            {
                case (byte)'n': buf[len++] = (byte)'\n'; i++; break;
                case (byte)'r': buf[len++] = (byte)'\r'; i++; break;
                case (byte)'t': buf[len++] = (byte)'\t'; i++; break;
                case (byte)'b': buf[len++] = 0x08; i++; break;
                case (byte)'f': buf[len++] = 0x0C; i++; break;
                case (byte)'(': buf[len++] = (byte)'('; i++; break;
                case (byte)')': buf[len++] = (byte)')'; i++; break;
                case (byte)'\\': buf[len++] = (byte)'\\'; i++; break;
                case (byte)'\r':
                    // line continuation: backslash-CR or backslash-CRLF — discard the newline
                    i++;
                    if (i < span.Length && span[i] == (byte)'\n')
                        i++;
                    break;
                case (byte)'\n':
                    // line continuation: backslash-LF — discard
                    i++;
                    break;
                default:
                    // 1–3 digit octal
                    if (esc >= (byte)'0' && esc <= (byte)'7')
                    {
                        var octal = esc - '0';
                        i++;
                        if (i < span.Length && span[i] >= (byte)'0' && span[i] <= (byte)'7')
                        {
                            octal = octal * 8 + span[i] - '0';
                            i++;
                            if (i < span.Length && span[i] >= (byte)'0' && span[i] <= (byte)'7')
                            {
                                octal = octal * 8 + span[i] - '0';
                                i++;
                            }
                        }
                        buf[len++] = (byte)(octal & 0xFF);
                    }
                    else
                    {
                        // unrecognised escape — emit the character as-is per spec
                        buf[len++] = esc;
                        i++;
                    }
                    break;
            }
        }
        return new PdfLiteralString(new ReadOnlyMemory<byte>(buf, 0, len));
    }

    /// <summary>Decodes the raw hex-string token bytes (including '&lt;' and '&gt;') into a <see cref="PdfHexString"/>.</summary>
    internal static PdfHexString DecodeHexString(ReadOnlyMemory<byte> raw)
    {
        // raw includes < and >
        var span = raw.Span[1..^1];

        // collect hex digits, skip whitespace (+1 slot for an odd-length pad nibble).
        // The token length is attacker-controlled, so only stackalloc for small strings; a large
        // hex string would otherwise overflow the stack (an uncatchable crash).
        var maxNibbles = span.Length + 1;
        Span<byte> nibbles = maxNibbles <= 1024 ? stackalloc byte[maxNibbles] : new byte[maxNibbles];
        var count = 0;
        foreach (var b in span)
        {
            if (b is 0 or 9 or 10 or 12 or 13 or 32) continue;
            var d = HexDigit(b);
            if (d < 0)
                throw new InvalidDataException(HexDigitMessage(b));
            nibbles[count++] = (byte)d;
        }

        // odd length — pad with 0
        if ((count & 1) != 0)
        {
            nibbles[count++] = 0;
        }

        var result = new byte[count / 2];
        for (var i = 0; i < result.Length; i++)
            result[i] = (byte)((nibbles[i * 2] << 4) | nibbles[i * 2 + 1]);

        return new PdfHexString(result);
    }

    // ── Refusals ───────────────────────────────────────────────────────────
    // One builder for each reason, used by the throwing parser and by TryRecognize, so that the two
    // cannot word one refusal differently.

    private const string EndOfInputMessage = "Unexpected end of input; expected a PDF object.";
    private const string UnterminatedArrayMessage = "Unterminated array; missing ']'.";
    private const string UnterminatedDictionaryMessage = "Unterminated dictionary; missing '>>'.";

    private const string EmptyNameMessage =
        "Malformed PDF: a name object must have at least one character after '/'.";

    private static readonly string NestingMessage =
        $"PDF object nesting exceeds {MaxNestingDepth} levels; aborting to prevent stack overflow.";

    private string UnexpectedTokenMessage(TokenKind kind) => $"Unexpected token {kind} at offset {_lexer.Position}.";

    private string NameKeyMessage(TokenKind kind) =>
        $"Expected a name key in dictionary, got {kind} at offset {_lexer.Position}.";

    private static string HexDigitMessage(byte digit) => $"Invalid hex digit 0x{digit:X2} in hex string.";

    private static string NumberOutOfRangeMessage(string what, long value) =>
        $"Malformed PDF: {what} {value} is out of range.";

    // Excerpted: the lexer puts no bound on the length of a keyword or of a number (ISO 32000-2,
    // Annex C.1), and PdfPreflight keeps a copy of the message for each rule that meets it (#406).
    private static string Excerpt(ReadOnlySpan<byte> raw) => DiagnosticExcerpt.Quote(
        Encoding.Latin1.GetString(raw[..Math.Min(raw.Length, DiagnosticExcerpt.MaxChars)]), raw.Length);

    private static string KeywordMessage(ReadOnlySpan<byte> raw) =>
        $"Unexpected keyword '{Excerpt(raw)}' where a PDF object was expected.";

    private static string MalformedIntegerMessage(ReadOnlySpan<byte> raw) => $"Malformed integer: '{Excerpt(raw)}'.";

    private static string MalformedRealMessage(ReadOnlySpan<byte> raw) => $"Malformed real number: '{Excerpt(raw)}'.";

    private static string RealOutOfRangeMessage(ReadOnlySpan<byte> raw) => $"Real number out of range: '{Excerpt(raw)}'.";

    private bool Refuse(string message)
    {
        if (_explain)
            _failure = message;
        return false;
    }

    // ── Utilities ──────────────────────────────────────────────────────────

    private Token ExpectToken(TokenKind kind, string what)
    {
        var tok = _lexer.NextToken();
        if (tok.Kind != kind)
            throw new InvalidDataException(
                $"Expected {what} ({kind}), got {tok.Kind} at offset {_lexer.Position}.");
        return tok;
    }

    private void ExpectEndobj()
    {
        _lexer.SkipWhitespaceAndComments();
        var tok = _lexer.NextToken();
        if (tok.Kind != TokenKind.Keyword || !IsKeyword(tok.Raw, "endobj"u8))
            // Excerpted for the same reason as ParseKeywordObject (#406): whatever token was found
            // in place of 'endobj' has no length bound of its own, and this message is one
            // PdfPreflight's per-rule catch retains.
            throw new InvalidDataException(
                $"Expected 'endobj', got "
                + $"'{DiagnosticExcerpt.Quote(Encoding.Latin1.GetString(tok.Raw.Span), tok.Raw.Length)}' "
                + $"at offset {_lexer.Position}.");
    }

    private static bool IsKeyword(ReadOnlyMemory<byte> raw, ReadOnlySpan<byte> keyword) =>
        raw.Span.SequenceEqual(keyword);

    private static long ParseLong(ReadOnlyMemory<byte> raw)
    {
        if (!TryParseLong(raw, out var v))
            throw new InvalidDataException(MalformedIntegerMessage(raw.Span));
        return v;
    }

    /// <summary>
    /// Parses an object or generation number and validates it fits in a non-negative int, throwing
    /// rather than wrapping silently on an out-of-range value.
    /// </summary>
    private static int ParseObjectNumber(ReadOnlyMemory<byte> raw, string what)
    {
        var v = ParseLong(raw);
        if (v is < 0 or > int.MaxValue)
            throw new InvalidDataException(NumberOutOfRangeMessage(what, v));
        return (int)v;
    }

    /// <summary>
    /// Parses a reference's generation without throwing: unlike <see cref="ParseObjectNumber"/>,
    /// a value that doesn't fit an <see cref="int"/> here has nothing to alias onto, so falling
    /// back to <see cref="int.MaxValue"/> is enough to guarantee the reference cannot match a real
    /// xref entry, including a value too large even for <see cref="long"/>, which
    /// <see cref="long.TryParse(string, NumberStyles, IFormatProvider, out long)"/> simply reports
    /// as unparseable rather than throwing.
    ///
    /// Also saturates anything above 65535 (ISO 32000-2 §7.5.4's ceiling on a generation number),
    /// not merely a true overflow: an xref entry can never legitimately hold more than that either
    /// (XrefParser routes such a field to <see cref="XrefEntry.UnknownGeneration"/>), so without
    /// this a reference whose own token names an in-range-for-int but out-of-spec generation could
    /// still round-trip through the object's header once the xref stopped being authoritative for
    /// it — reachable end to end through <c>AppendRevision</c>, which only widens as far as the
    /// 5-digit xref field it writes (<see cref="VellumPdf.IO.IncrementalCrossReferenceBuilder"/>).
    ///
    /// Saturating at <c>int.MaxValue</c> rather than a negative sentinel keeps this a value
    /// <see cref="PdfIndirectReference"/>'s constructor will actually accept.
    /// </summary>
    private static int ParseGenerationLenient(ReadOnlyMemory<byte> raw)
    {
        var s = Encoding.Latin1.GetString(raw.Span);
        if (!long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
            || v is < 0 or > 65535)
            return int.MaxValue;
        return (int)v;
    }
}

/// <summary>
/// The result of parsing a top-level indirect object
/// (<c>N G obj … endobj</c> or <c>N G obj &lt;&lt;…&gt;&gt; stream…endstream endobj</c>).
/// Exactly one of <see cref="Value"/> or <see cref="Stream"/> is non-null.
/// </summary>
internal sealed class IndirectObjectResult
{
    /// <summary>The object number.</summary>
    public int ObjectNumber { get; }

    /// <summary>The generation number (0 for freshly written documents).</summary>
    public int Generation { get; }

    /// <summary>The parsed object value, or <see langword="null"/> when this is a stream object.</summary>
    public PdfObject? Value { get; }

    /// <summary>The parsed stream, or <see langword="null"/> when this is a non-stream object.</summary>
    public ParsedStream? Stream { get; }

    /// <summary>True when the indirect object wraps a stream.</summary>
    public bool IsStream => Stream is not null;

    internal IndirectObjectResult(int objectNumber, int generation, PdfObject? value, ParsedStream? stream)
    {
        ObjectNumber = objectNumber;
        Generation = generation;
        Value = value;
        Stream = stream;
    }
}

/// <summary>
/// The result of <see cref="PdfObjectParser.ProbeIndirectObjectHeader"/>: the object's identity and
/// value, and — when the value is a dictionary immediately followed by <c>stream</c> — where that
/// stream's body begins. <see cref="Value"/> is the parsed dictionary even when
/// <see cref="HasStreamBody"/> is true; unlike <see cref="IndirectObjectResult"/>, this type never
/// captures a <see cref="ParsedStream"/>, because finding the body's END is exactly the work this
/// method stops short of.
/// </summary>
internal readonly struct HeaderProbeResult
{
    /// <summary>The object number.</summary>
    public int ObjectNumber { get; }

    /// <summary>The generation number.</summary>
    public int Generation { get; }

    /// <summary>The parsed value — a dictionary when <see cref="HasStreamBody"/> is true.</summary>
    public PdfObject? Value { get; }

    /// <summary>Whether a <c>stream</c> keyword was found immediately after the dictionary.</summary>
    public bool HasStreamBody { get; }

    /// <summary>
    /// The byte offset at which the stream body begins (immediately after the EOL following
    /// <c>stream</c>), meaningful only when <see cref="HasStreamBody"/> is true. This is an offset
    /// into the buffer the parser was constructed over via <c>PdfObjectParser(ReadOnlyMemory&lt;byte&gt;,
    /// int, ...)</c> — i.e. an ABSOLUTE offset when that buffer is the whole file (the caller passed
    /// its own start position as the constructor's <c>offset</c> argument, as
    /// <c>XrefReconstructor</c> does), not an offset relative to wherever the header happened to
    /// start. Adding the header's own start position on top of this value double-counts it.
    /// </summary>
    public int StreamBodyStart { get; }

    internal HeaderProbeResult(int objectNumber, int generation, PdfObject? value, bool hasStreamBody, int streamBodyStart)
    {
        ObjectNumber = objectNumber;
        Generation = generation;
        Value = value;
        HasStreamBody = hasStreamBody;
        StreamBodyStart = streamBodyStart;
    }
}
