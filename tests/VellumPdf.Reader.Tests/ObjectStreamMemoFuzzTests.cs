// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Core;
using static VellumPdf.Reader.Tests.ObjectStreamFiles;

namespace VellumPdf.Reader.Tests;

/// <summary>
/// #633: small random files in which entries, object streams, /Filter, /DecodeParms and /Length point
/// at each other, asked in random order. Every answer and every diagnostic must be the same with and
/// without what the reader remembers. A file is unencrypted or encrypted in one of four ways, chosen by
/// its seed. The seeds are fixed, so a failure reproduces.
/// </summary>
public sealed class ObjectStreamMemoFuzzTests
{
    private const int Files = 4_000;

    [Fact]
    public void Remembering_resolves_changes_no_answer_and_no_diagnostic()
    {
        var differing = new List<int>();
        for (var seed = 0; seed < Files; seed++)
        {
            var (file, requests, cap, depth) = ObjectStreamFuzzFiles.Case(seed);
            var limits = ReaderLimits.Defaults with { MaxDiagnostics = cap, MaxResolveDepth = depth };

            if (Transcript(file, requests, limits with { DisableResolveMemos = true })
                != Transcript(file, requests, limits))
            {
                differing.Add(seed);
            }
        }

        Assert.True(differing.Count == 0, $"{differing.Count} files differ, first seeds {string.Join(", ", differing.Take(10))}");
    }

    private static string Transcript(byte[] file, (int Number, bool AsStream)[] requests, ReaderLimits limits)
    {
        var text = new StringBuilder();
        try
        {
            using var reader = PdfReader.Open(file, limits, "u");
            foreach (var (number, asStream) in requests)
            {
                text.Append(number).Append(asStream ? "s=" : "=").Append(Answer(reader, number, asStream)).Append('\n');
                foreach (var d in reader.Diagnostics)
                    text.Append(d.Code).Append('#').Append(d.ObjectNumber).Append(' ').Append(d.Message).Append(';');
                text.Append('\n');
            }
        }
        catch (InvalidDataException e)
        {
            text.Append("open: ").Append(e.Message);
        }

        return text.ToString();
    }

    private static string Answer(PdfDocumentReader reader, int number, bool asStream)
    {
        try
        {
            if (asStream)
            {
                return reader.ResolveStream(number) is { } s
                    ? $"stream {s.ObjectNumber} {s.Generation} {Text(s.Dictionary)}"
                    : "null";
            }

            return reader.Resolve(number) is { } value ? Text(value) : "null";
        }
        catch (InvalidDataException e)
        {
            return $"refused {e.Message} [{e.InnerException?.GetType().Name}: {e.InnerException?.Message}]";
        }

        static string Text(PdfObject value) => value.GetType() == typeof(PdfNull) ? "PdfNull" : Serialise(value);
    }
}
