// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

// Compiled into the Kernel and Layout test projects as linked files, not into VellumPdf.TestSupport:
// a reference from that library to Kernel, Layout or Signing would put their assemblies into the
// VellumPdf.TestSupport.Tests output, and ci.yml requires that project's coverage report to be empty.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using VellumPdf.Document;
using VellumPdf.Encryption;
using VellumPdf.Kernel.Tests;
using VellumPdf.Signing;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.TestSupport.Matrix;

/// <summary>The public call that writes the file.</summary>
public enum SaveCall
{
    Save,
    SaveToPath,
    SaveAsync,
    SaveAsyncToPath,
    PrepareForSigning,
    Sign,
    SignAsync,

    /// <summary>A PAdES B-LT signature: one incremental update after the signed revision.</summary>
    SignLt,
    SignLtAsync,

    /// <summary>A PAdES B-LTA signature: three incremental updates after the signed revision.</summary>
    SignLta,
    SignLtaAsync,
}

/// <summary>What is set on the document between building it and the save call.</summary>
[Flags]
public enum SaveSettings
{
    None = 0,
    Linearize = 1,
    ObjectStreams = 2,
    Encrypt = 4,

    /// <summary>Encryption with permissions that leave out content extraction.</summary>
    EncryptWithoutExtract = 8,
}

/// <summary>Runs a document through the save calls, under each conformance claim.</summary>
public static class SaveMatrix
{
    public const string UserPassword = "u";
    public const string OwnerPassword = "o";

    public static readonly DateTimeOffset Pinned = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private static readonly byte[] PinnedId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F");

    public static readonly IReadOnlyList<PdfConformance> Claims =
    [
        PdfConformance.None, PdfConformance.PdfA2b, PdfConformance.PdfA2u,
        PdfConformance.PdfA2a, PdfConformance.PdfUA1,
    ];

    public static readonly IReadOnlyList<SaveCall> KernelCalls =
    [
        SaveCall.Save, SaveCall.SaveAsync, SaveCall.PrepareForSigning, SaveCall.Sign, SaveCall.SignAsync,
        SaveCall.SignLt, SaveCall.SignLtAsync, SaveCall.SignLta, SaveCall.SignLtaAsync,
    ];

    public static readonly IReadOnlyList<SaveSettings> KernelSettings =
    [
        SaveSettings.None,
        SaveSettings.Linearize,
        SaveSettings.ObjectStreams,
        SaveSettings.Linearize | SaveSettings.ObjectStreams,
        SaveSettings.Encrypt,
        SaveSettings.Linearize | SaveSettings.Encrypt,
        SaveSettings.ObjectStreams | SaveSettings.Encrypt,
        SaveSettings.Linearize | SaveSettings.ObjectStreams | SaveSettings.Encrypt,
        SaveSettings.EncryptWithoutExtract,
    ];

    public static readonly IReadOnlyList<SaveCall> LayoutCalls =
    [
        SaveCall.Save, SaveCall.SaveToPath, SaveCall.SaveAsync, SaveCall.SaveAsyncToPath, SaveCall.Sign,
        SaveCall.SignAsync, SaveCall.SignLt, SaveCall.SignLtAsync, SaveCall.SignLta, SaveCall.SignLtaAsync,
    ];

    public static readonly IReadOnlyList<SaveSettings> LayoutSettings =
    [
        SaveSettings.None,
        SaveSettings.ObjectStreams,
        SaveSettings.Encrypt,
        SaveSettings.ObjectStreams | SaveSettings.Encrypt,
        SaveSettings.EncryptWithoutExtract,
    ];

    // ── What has no cell, and why. A test checks the calls that are not available against the
    //    public surface. Excluded is a note, which no test reads. ──────────────────────────

    public static readonly IReadOnlyDictionary<SaveCall, string> KernelCallsNotAvailable =
        new Dictionary<SaveCall, string>
        {
            [SaveCall.SaveToPath] = "PdfDocument has no Save overload that takes a path.",
            [SaveCall.SaveAsyncToPath] = "PdfDocument has no SaveAsync overload that takes a path.",
        };

    public static readonly IReadOnlyDictionary<SaveCall, string> LayoutCallsNotAvailable =
        new Dictionary<SaveCall, string>
        {
            [SaveCall.PrepareForSigning] = "Layout's PrepareForSigning is internal; Sign and SignAsync reach it.",
        };

    public const string LayoutLinearizeNotAvailable = "Layout's Document has no Linearize property.";

    /// <summary>Save paths that are not a <see cref="SaveCall"/> of their own.</summary>
    public static readonly IReadOnlyList<string> Excluded =
    [
        "PAdES B-T: one revision, the same file layout as B-B (Sign).",
        "Incremental append: there is no public call; SignLt and SignLta reach it.",
        "EncryptWithoutExtract with Linearize or ObjectStreams: each is refused by a rule that Encrypt has a cell for.",
    ];

    public static TheoryData<PdfConformance, SaveCall, SaveSettings> KernelCells() => Cells(KernelCalls, KernelSettings);

    public static TheoryData<PdfConformance, SaveCall, SaveSettings> LayoutCells() => Cells(LayoutCalls, LayoutSettings);

    private static TheoryData<PdfConformance, SaveCall, SaveSettings> Cells(
        IReadOnlyList<SaveCall> calls, IReadOnlyList<SaveSettings> settings)
    {
        var data = new TheoryData<PdfConformance, SaveCall, SaveSettings>();
        foreach (var claim in Claims)
            foreach (var call in calls)
                foreach (var setting in settings)
                    data.Add(claim, call, setting);
        return data;
    }

    // ── The refusals ──────────────────────────────────────────────────────────────────────

    public static bool IsSigning(SaveCall call) => call
        is SaveCall.PrepareForSigning or SaveCall.Sign or SaveCall.SignAsync or SaveCall.SignLt
        or SaveCall.SignLtAsync or SaveCall.SignLta or SaveCall.SignLtaAsync;

    /// <summary>The exception type the library refuses a cell with, or null when it saves.</summary>
    public static Type? ExpectedRefusal(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        RefusalRule(claim, call, settings)?.Type;

    // The rule that refuses a cell: the exception type and the words of its message that tell it from
    // the other rules. These pin what the library does today, the order of its checks included: a cell
    // that breaks two rules gets the rule checked first. They are not a promise.
    private static (Type Type, string Words)? RefusalRule(PdfConformance claim, SaveCall call, SaveSettings settings)
    {
        var encrypt = (settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0;
        var objectStreams = settings.HasFlag(SaveSettings.ObjectStreams);
        var linearize = settings.HasFlag(SaveSettings.Linearize);
        var pdfA = claim is PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a;

        if (IsSigning(call))
        {
            return encrypt
                ? (typeof(NotSupportedException), "PDF encryption and digital signatures cannot be combined")
                : null;
        }

        if (objectStreams && encrypt)
            return (typeof(NotSupportedException), "UseObjectStreams cannot be combined with Encrypt()");
        if (pdfA && encrypt)
            return (typeof(InvalidOperationException), "PDF/A prohibits encryption");
        if (claim == PdfConformance.PdfUA1 && settings.HasFlag(SaveSettings.EncryptWithoutExtract))
            return (typeof(InvalidOperationException), "PDF/UA-1 requires content extraction");
        if (linearize && objectStreams)
            return (typeof(NotSupportedException), "Linearize cannot be combined with UseObjectStreams");
        if (linearize && encrypt)
            return (typeof(NotSupportedException), "Linearize cannot be combined with Encrypt()");
        return null;
    }

    // ── Running one cell ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// Builds a fresh Kernel document, applies <paramref name="settings"/>, makes the save call and
    /// hands the result to <paramref name="assert"/>. The builder must not set what the settings set.
    /// </summary>
    /// <remarks>
    /// The cell fails before <paramref name="assert"/> runs when the save does not do what
    /// <see cref="ExpectedRefusal"/> says: a refusal where a file is expected, a file where a refusal
    /// is, or the refusal of another rule. A builder that is refused on purpose passes the exception
    /// type as <paramref name="builderRefusal"/>, which takes the place of the rule for that cell.
    /// <paramref name="compareSigningWithPlain"/> also saves a signing cell without its settings and
    /// compares the bytes.
    /// </remarks>
    public static async Task RunKernel(
        Func<PdfConformance, PdfDocument> build,
        PdfConformance claim,
        SaveCall call,
        SaveSettings settings,
        Action<SaveOutcome> assert,
        Type? builderRefusal = null,
        bool compareSigningWithPlain = false)
    {
        Assert.Contains(call, KernelCalls);
        Assert.Contains(settings, KernelSettings);
        await Run(
            s => SaveKernel(build, claim, call, s), claim, call, settings, assert, builderRefusal, compareSigningWithPlain);
    }

    /// <summary>As <see cref="RunKernel"/>, for a Layout document.</summary>
    public static async Task RunLayout(
        Func<PdfConformance, LayoutDocument> build,
        PdfConformance claim,
        SaveCall call,
        SaveSettings settings,
        Action<SaveOutcome> assert,
        Type? builderRefusal = null,
        bool compareSigningWithPlain = false)
    {
        Assert.Contains(call, LayoutCalls);
        Assert.Contains(settings, LayoutSettings);
        await Run(
            s => SaveLayout(build, claim, call, s), claim, call, settings, assert, builderRefusal, compareSigningWithPlain);
    }

    private static async Task Run(
        Func<SaveSettings, Task<SaveResult>> save,
        PdfConformance claim,
        SaveCall call,
        SaveSettings settings,
        Action<SaveOutcome> assert,
        Type? builderRefusal,
        bool compareSigningWithPlain)
    {
        var result = await save(settings);
        var rule = builderRefusal is null ? RefusalRule(claim, call, settings) : null;
        var expected = builderRefusal ?? rule?.Type;
        var cell = $"Cell {claim}, {call}, {settings}";

        if (expected is not null)
        {
            Assert.True(
                result.Refusal?.GetType() == expected,
                $"{cell}: expected {expected.Name}, got {result.Refusal?.ToString() ?? "a file"}.");
            Assert.True(
                rule is null || result.Refusal!.Message.Contains(rule.Value.Words, StringComparison.Ordinal),
                $"{cell}: another rule refused it: {result.Refusal!.Message}");
            Assert.Equal(0, result.BytesWritten);
        }
        else
        {
            Assert.True(result.Refusal is null, $"{cell}: expected a file, got {result.Refusal}.");
            AssertCarriesTheSettings(result.Bytes, call, settings);
            AssertCarriesTheClaim(result.Bytes, claim, settings);

            // A signing call ignores Linearize and UseObjectStreams and writes the same bytes as
            // without them. This records today's behaviour; it is not a promise.
            if (compareSigningWithPlain && IsSigning(call) && settings != SaveSettings.None)
            {
                var plain = await save(SaveSettings.None);
                Assert.Null(plain.Refusal);
                Assert.Equal(plain.Bytes, result.Bytes);
            }
        }

        var outcome = new SaveOutcome(claim, call, settings, result.Bytes, result.Refusal, result.BytesWritten);
        assert(outcome);
        Assert.True(outcome.WasRead, "The assertion read neither Bytes nor Refusal, so it checked nothing.");
    }

    // Checks that the settings and the signature level the cell asks for reached the file.
    private static void AssertCarriesTheSettings(byte[] bytes, SaveCall call, SaveSettings settings)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var signing = IsSigning(call);
        var linearized = !signing && settings.HasFlag(SaveSettings.Linearize);
        var revisions = call switch
        {
            SaveCall.SignLt or SaveCall.SignLtAsync => 2,
            SaveCall.SignLta or SaveCall.SignLtaAsync => 4,
            _ => linearized ? 2 : 1, // a linearized file has a first-page cross-reference of its own
        };

        Assert.Equal(linearized, text.Contains("/Linearized", StringComparison.Ordinal));
        Assert.Equal(
            !signing && settings.HasFlag(SaveSettings.ObjectStreams),
            text.Contains("/ObjStm", StringComparison.Ordinal));
        Assert.Equal(
            (settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0,
            text.Contains("/Encrypt", StringComparison.Ordinal));
        Assert.Equal(signing, text.Contains("/ByteRange", StringComparison.Ordinal));
        Assert.Equal(revisions, text.Split("%%EOF").Length - 1);
    }

    // Checks that the metadata stream names the claim of the cell and no other. The metadata of an
    // encrypted file cannot be read here.
    private static void AssertCarriesTheClaim(byte[] bytes, PdfConformance claim, SaveSettings settings)
    {
        if ((settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0)
            return;

        var text = Encoding.Latin1.GetString(bytes);
        var level = claim switch
        {
            PdfConformance.PdfA2b => "B",
            PdfConformance.PdfA2u => "U",
            PdfConformance.PdfA2a => "A",
            _ => null,
        };

        Assert.Equal(
            claim == PdfConformance.PdfUA1, text.Contains("<pdfuaid:part>1</pdfuaid:part>", StringComparison.Ordinal));
        Assert.Equal(level is not null, text.Contains("<pdfaid:part>2</pdfaid:part>", StringComparison.Ordinal));
        if (level is not null)
            Assert.Contains($"<pdfaid:conformance>{level}</pdfaid:conformance>", text, StringComparison.Ordinal);
    }

    private sealed record SaveResult(byte[] Bytes, Exception? Refusal, long BytesWritten);

    private static async Task<SaveResult> SaveKernel(
        Func<PdfConformance, PdfDocument> build, PdfConformance claim, SaveCall call, SaveSettings settings)
    {
        using var doc = build(claim);
        Assert.Equal(claim, doc.Conformance);
        Assert.False(doc.Linearize, "The builder set Linearize; the matrix sets it from the cell.");
        Assert.False(doc.UseObjectStreams, "The builder set UseObjectStreams; the matrix sets it from the cell.");
        doc.Timestamp ??= Pinned;
        doc.DocumentId ??= PinnedId;
        doc.Linearize = settings.HasFlag(SaveSettings.Linearize);
        doc.UseObjectStreams = settings.HasFlag(SaveSettings.ObjectStreams);
        if (EncryptionFor(settings) is { } encryption)
            doc.Encrypt(encryption);

        var cancel = TestContext.Current.CancellationToken;
        return call switch
        {
            SaveCall.Save => await ToStream(s => { doc.Save(s); return Task.CompletedTask; }),
            SaveCall.SaveAsync => await ToStream(s => doc.SaveAsync(s, cancel)),
            SaveCall.PrepareForSigning => Prepare(doc),
            SaveCall.Sign => await Signing(() => ToStream(s => { doc.Sign(s, Signature(PadesLevel.B_B)); return Task.CompletedTask; })),
            SaveCall.SignAsync => await Signing(() => ToStream(s => doc.SignAsync(s, Signature(PadesLevel.B_B), cancel))),
            SaveCall.SignLt => await Signing(() => ToStream(s => { doc.Sign(s, Signature(PadesLevel.B_LT)); return Task.CompletedTask; })),
            SaveCall.SignLtAsync => await Signing(() => ToStream(s => doc.SignAsync(s, Signature(PadesLevel.B_LT), cancel))),
            SaveCall.SignLta => await Signing(() => ToStream(s => { doc.Sign(s, Signature(PadesLevel.B_LTA)); return Task.CompletedTask; })),
            SaveCall.SignLtaAsync => await Signing(() => ToStream(s => doc.SignAsync(s, Signature(PadesLevel.B_LTA), cancel))),
            _ => throw new ArgumentOutOfRangeException(nameof(call), call, "Not a Kernel save call."),
        };
    }

    private static async Task<SaveResult> SaveLayout(
        Func<PdfConformance, LayoutDocument> build, PdfConformance claim, SaveCall call, SaveSettings settings)
    {
        using var doc = build(claim);
        Assert.Equal(claim, doc.Conformance);
        Assert.False(doc.UseObjectStreams, "The builder set UseObjectStreams; the matrix sets it from the cell.");
        doc.Timestamp ??= Pinned;
        doc.DocumentId ??= PinnedId;
        doc.UseObjectStreams = settings.HasFlag(SaveSettings.ObjectStreams);
        if (EncryptionFor(settings) is { } encryption)
            doc.Encrypt(encryption);

        var cancel = TestContext.Current.CancellationToken;
        return call switch
        {
            SaveCall.Save => await ToStream(s => { doc.Save(s); return Task.CompletedTask; }),
            SaveCall.SaveToPath => await ToPath(p => { doc.Save(p); return Task.CompletedTask; }),
            SaveCall.SaveAsync => await ToStream(s => doc.SaveAsync(s, cancel)),
            SaveCall.SaveAsyncToPath => await ToPath(p => doc.SaveAsync(p, cancel)),
            SaveCall.Sign => await Signing(() => ToStream(s => { doc.Sign(s, Signature(PadesLevel.B_B)); return Task.CompletedTask; })),
            SaveCall.SignAsync => await Signing(() => ToStream(s => doc.SignAsync(s, Signature(PadesLevel.B_B), cancel))),
            SaveCall.SignLt => await Signing(() => ToStream(s => { doc.Sign(s, Signature(PadesLevel.B_LT)); return Task.CompletedTask; })),
            SaveCall.SignLtAsync => await Signing(() => ToStream(s => doc.SignAsync(s, Signature(PadesLevel.B_LT), cancel))),
            SaveCall.SignLta => await Signing(() => ToStream(s => { doc.Sign(s, Signature(PadesLevel.B_LTA)); return Task.CompletedTask; })),
            SaveCall.SignLtaAsync => await Signing(() => ToStream(s => doc.SignAsync(s, Signature(PadesLevel.B_LTA), cancel))),
            _ => throw new ArgumentOutOfRangeException(nameof(call), call, "Not a Layout save call."),
        };
    }

    private static PdfEncryptionSettings? EncryptionFor(SaveSettings settings)
    {
        if (settings.HasFlag(SaveSettings.EncryptWithoutExtract))
        {
            return new PdfEncryptionSettings
            {
                UserPassword = UserPassword,
                OwnerPassword = OwnerPassword,
                Permissions = PdfPermissions.Print,
            };
        }

        return settings.HasFlag(SaveSettings.Encrypt)
            ? new PdfEncryptionSettings { UserPassword = UserPassword, OwnerPassword = OwnerPassword }
            : null;
    }

    private static SaveResult Prepare(PdfDocument doc)
    {
        try
        {
            var bytes = doc.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned });
            return new SaveResult(bytes, null, bytes.Length);
        }
        catch (Exception ex)
        {
            return new SaveResult([], ex, 0);
        }
    }

    private static async Task<SaveResult> ToStream(Func<Stream, Task> save)
    {
        using var ms = new MemoryStream();
        try
        {
            await save(ms);
        }
        catch (Exception ex)
        {
            return new SaveResult([], ex, ms.Length);
        }

        return new SaveResult(ms.ToArray(), null, ms.Length);
    }

    private static async Task<SaveResult> ToPath(Func<string, Task> save)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"vellum_matrix_{Guid.NewGuid():N}"));
        var file = Path.Combine(dir.FullName, "out.pdf");
        try
        {
            try
            {
                await save(file);
            }
            catch (Exception ex)
            {
                return new SaveResult([], ex, File.Exists(file) ? new FileInfo(file).Length : 0);
            }

            var bytes = await File.ReadAllBytesAsync(file, TestContext.Current.CancellationToken);
            return new SaveResult(bytes, null, bytes.Length);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    // ── Signing ───────────────────────────────────────────────────────────────────────────

    // One certificate and one time-stamp authority per process, so that two runs of a cell give the
    // same bytes. Test classes run in parallel and share the keys, so signing is serialised.
    private static readonly SemaphoreSlim SigningGate = new(1, 1);

    private static readonly Lazy<X509Certificate2> Signer = new(() =>
    {
        var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=VellumPdf save matrix", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(Pinned.AddDays(-1), Pinned.AddYears(20));
    });

    private static readonly Lazy<ITimestampClient> Authority = new(() => new TestTimestampClient(Pinned));

    private static PdfSignatureSettings Signature(PadesLevel level) => new()
    {
        Certificate = Signer.Value,
        SigningTime = Pinned,
        Level = level,
        TimestampClient = Authority.Value,
        RevocationClient = new CannedRevocation(),
    };

    private static async Task<SaveResult> Signing(Func<Task<SaveResult>> sign)
    {
        await SigningGate.WaitAsync(TestContext.Current.CancellationToken);
        try
        {
            return await sign();
        }
        finally
        {
            SigningGate.Release();
        }
    }

    private sealed class CannedRevocation : IRevocationClient
    {
        public RevocationData GetRevocationData(X509Certificate2 certificate, X509Certificate2 issuer)
            => new()
            {
                Ocsp = new byte[] { 0x30, 0x03, 0x0A, 0x01, 0x00 },
                Crl = new byte[] { 0x30, 0x04, 0x02, 0x01, 0x2A },
            };
    }
}
