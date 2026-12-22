// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.ExceptionServices;
using VellumPdf.Document;

namespace VellumPdf.TestSupport.Matrix;

/// <summary>What one cell of the <see cref="SaveMatrix"/> did.</summary>
public sealed class SaveOutcome
{
    private readonly byte[] _bytes;
    private readonly Exception? _refusal;

    internal SaveOutcome(
        PdfConformance claim, SaveCall call, SaveSettings settings, byte[] bytes, Exception? refusal, long bytesWritten)
    {
        Claim = claim;
        Call = call;
        Settings = settings;
        _bytes = bytes;
        _refusal = refusal;
        BytesWritten = bytesWritten;
    }

    public PdfConformance Claim { get; }

    public SaveCall Call { get; }

    public SaveSettings Settings { get; }

    /// <summary>What reached the stream or the file, also when the save was refused.</summary>
    public long BytesWritten { get; }

    /// <summary>The written file. Rethrows the save's exception when the save was refused.</summary>
    public byte[] Bytes
    {
        get
        {
            WasRead = true;
            if (_refusal is not null)
                ExceptionDispatchInfo.Throw(_refusal);
            return _bytes;
        }
    }

    /// <summary>The save's exception, or null when the file was written.</summary>
    public Exception? Refusal
    {
        get
        {
            WasRead = true;
            return _refusal;
        }
    }

    internal bool WasRead { get; private set; }

    /// <summary>
    /// The output of <c>qpdf --check</c> on the file. Skips, or fails where oracles are required,
    /// when qpdf is not available.
    /// </summary>
    public string QpdfCheck()
    {
        var path = Path.Combine(Path.GetTempPath(), $"vellum_matrix_{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, Bytes);
        try
        {
            var encrypted = (Settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0;
            string[] arguments = encrypted
                ? [$"--password={SaveMatrix.OwnerPassword}", "--check", path]
                : ["--check", path];
            ExternalTool.TryRun("qpdf", arguments, out _, out var stdout, out var stderr, out var timedOut);
            Assert.False(timedOut, "qpdf --check timed out, or its output could not be fully captured.");
            return stdout + stderr;
        }
        finally
        {
            File.Delete(path);
        }
    }
}
