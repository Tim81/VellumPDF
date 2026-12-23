# Contributing to VellumPdf

Thank you for your interest in contributing. This document explains how to
build, test, and submit changes to VellumPdf.

## Prerequisites

- **.NET 11 SDK**, feature band 11.0.1xx — the exact pin is in `global.json`;
  earlier feature bands are rejected. The libraries and tests target both `net10.0` and
  `net11.0`, so the **.NET 10 runtime** must be installed too: the 11.0 SDK does not carry it, and a
  `net10.0` test host cannot start without it.
- Before tagging a release: merge and CI-validate any `global.json`
  feature-band bump first. `release.yml` reads `global.json` from the tag's
  tree, so a stale pin ships a release built on a superseded SDK band.
- **Docker** — needed to run the veraPDF conformance gate locally.
- **qpdf** and **poppler-utils** — needed to run the structural-validator,
  text-extraction, signature, and barcode-rasterization oracle tests locally
  (`qpdf`, `pdftotext`, `pdfsig`, `pdftoppm`). CI pins these (#230) rather than taking whatever
  the runner image ships, so matching CI locally means matching its versions: qpdf 12.4.2
  (installed in CI from the [official release
  artifact](https://github.com/qpdf/qpdf/releases/tag/v12.4.2), since apt's qpdf on
  `ubuntu-24.04` is 11.9.0 and `--check`'s output has changed across qpdf majors), poppler-utils
  24.02.0-1ubuntu9.9, fonts-dejavu-core 2.37-8, and fonts-texgyre 20180621-6. On Debian/Ubuntu,
  install qpdf from the same release artifact and pin the rest with
  `sudo apt-get install poppler-utils=24.02.0-1ubuntu9.9 fonts-dejavu-core=2.37-8 fonts-texgyre=20180621-6`.

  **CI's poppler/font pins have a known maintenance cost.** noble's `-updates`/`-security`
  pockets keep only the newest revision of each package, so the exact revisions above eventually
  vanish from the live apt archive on their own, with no code change involved. `ci.yml`'s
  "Install poppler and fonts" step therefore downloads the five `.deb` files it needs
  (`poppler-utils`, `libpoppler134`, `poppler-data`, `fonts-texgyre`, `fonts-texgyre-math`)
  from the dated [Ubuntu snapshot service](https://snapshot.ubuntu.com/) at `$APT_SNAPSHOT`,
  checks each against a pinned SHA-256, and installs them with `dpkg -i`; it does not run
  `apt-get update` (#801). A snapshot never evicts what it once published, and a hash mismatch
  fails the step. For a deliberate version bump, run
  `apt-cache policy poppler-utils fonts-dejavu-core fonts-texgyre` against a fresh `ubuntu:24.04`
  container to get the new versions, pick an `APT_SNAPSHOT` stamp that is a UTC day at or after
  the new revision's publication (stamps are midnight UTC, so a same-day publication needs the
  next day's stamp), and confirm the stamp actually resolves with `curl -sI
  https://snapshot.ubuntu.com/ubuntu/<stamp>/dists/noble/InRelease` before using it: a
  future-dated or mistyped stamp does not error, it silently serves whatever is latest. Then
  update `POPPLER_VERSION` / `FONTS_DEJAVU_VERSION` / `FONTS_TEXGYRE_VERSION` and `APT_SNAPSHOT`
  together in `ci.yml`'s job-level `env:`, replace the hashes and pool paths in that step from
  the snapshot's `Packages` indexes, and update this paragraph to match.

  On Windows, PATH order between shells is not reliable — the same bare
  `pdftotext` can resolve to a completely different program depending on which
  shell launched the test host, so point `QPDF_HOME` and `POPPLER_HOME` at
  the qpdf/poppler installs to make resolution deterministic. Each accepts
  the directory holding the executable directly, its parent with a `bin`
  subdirectory under it, or its grandparent with a `Library\bin` subdirectory
  under it (the shape a Windows poppler build installed via winget uses) — so
  `QPDF_HOME` can name either `...\qpdf-12.4.2-msvc64` or
  `...\qpdf-12.4.2-msvc64\bin`, and `POPPLER_HOME` can name either the
  poppler install root or its `Library\bin` folder directly. A `*_HOME` that
  is set but does not resolve through any of these is reported as a
  misconfiguration (the same skip-locally/fail-on-CI outcome a wrong-tool
  resolution gets) rather than silently falling back to PATH. The veraPDF
  oracle has the same env-var escape hatch, `VERAPDF_HOME`, pointing at the
  directory holding `verapdf.bat` (no `bin` probe there — veraPDF's own
  installer puts the launcher at the root); resolving the CLI itself only
  reads it on Windows, and the Linux CI image resolves `verapdf` from PATH
  instead. `VERAPDF_HOME` also has a second, platform-independent reader:
  `ConformanceCatalogTests` reads it on every OS to locate the veraPDF CLI
  jar that carries the validation profiles. Setting it on Linux is not a
  no-op; it just does not affect which `verapdf` executable a test shells
  out to. A gated theory in `VellumPdf.Conformance.Tests`
  (`ExternalToolResolutionTests`) checks that each tool resolves to itself
  on every run.
- **Python with zxing-cpp and Pillow**, the barcode decode oracle and the GIF oracle
  (`eng/gif-oracle.py`, `GifPillowOracleTests`) share one install:
  `python -m pip install zxing-cpp==3.1.1 pillow==12.3.0`. zxing-cpp is pinned because the EAN
  add-on text format differs between releases; the barcode oracle test asserts only the main
  digits for that reason (`EanBarcode_Ean13WithAddOn_MainDigitsExact_AddOnTolerant`), so the pin
  exists to keep CI reproducible rather than to work around a currently-failing assertion. The
  GIF oracle needs only the Pillow half of this install.

## Building and testing

```bash
# Build (all warnings are treated as errors)
dotnet build VellumPdf.slnx

# Run all tests (includes the external-validator oracle tests)
dotnet test VellumPdf.slnx

# Release build (matches CI)
dotnet build VellumPdf.slnx -c Release
dotnet test  VellumPdf.slnx -c Release
```

## Must-pass CI gates

Every pull request must pass **all** of the following gates before merge. Run
them locally before pushing to avoid round-trips.

In CI the `build` job runs as two legs, `net10.0` and `net11.0`, each on its own runner (#915).
Each leg builds the whole solution, tests its own framework, and applies the oracle floors and the
coverage gate to that run. The clean-room check, the vulnerable-package scan and the package checks
run in the `net10.0` leg. The format check and the AOT smoke test are separate jobs.

### 1. Warnings-as-errors

The repository sets `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` in
`Directory.Build.props`. A build that emits any warning is a failing build.

### 2. Format check

```bash
dotnet format VellumPdf.slnx --verify-no-changes
```

If this reports diffs, run `dotnet format VellumPdf.slnx` to apply them, then
commit the result. Do not submit column-aligned spacing or other non-standard
formatting.

### 3. Clean-room check

```pwsh
pwsh ./eng/clean-room-check.ps1
```

VellumPdf is implemented clean-room from open published specifications. The
check script scans the entire tree for the names of disallowed reference
libraries. **Do not paste or reference code from any third-party PDF library,
and do not name such libraries in any source file, document, or comment.** See
[docs/architecture.md](docs/architecture.md) for the full clean-room policy.

### 4. Vulnerable-package scan

CI runs `dotnet list package --vulnerable --include-transitive` and fails if any
vulnerable package is detected. Keep dependency additions to a minimum and
ensure every new package is free of known CVEs.

### 5. Tests (including veraPDF)

The oracle tests shell out to `verapdf`, `qpdf`, `pdftotext`, `pdfsig`,
`pdftoppm`, and the zxing-cpp Python module. Put them on your PATH, or point
`QPDF_HOME` / `POPPLER_HOME` / `VERAPDF_HOME` at each install directory (see
Prerequisites above) — the `*_HOME` variables are the more reliable option on
Windows, where PATH order between shells is not deterministic. For resolving
the `verapdf` CLI itself, `VERAPDF_HOME` is read only on Windows, where the
installer's launcher is `verapdf.bat`; `QPDF_HOME` and `POPPLER_HOME` work on
every OS. (`VERAPDF_HOME` is read on every OS for a different purpose; see
Prerequisites above.) Or use the Docker-backed `verapdf` shim described in
[README.md](README.md).

A missing tool, or one that resolves to something other than what it claims,
makes the test skip locally, so a green local run does not mean the oracles
ran. On CI the same tests fail instead: `CI`, `GITHUB_ACTIONS`, and
`REQUIRE_ORACLES` all fail every oracle test, while `REQUIRE_VERAPDF` fails
only the veraPDF oracle and `REQUIRE_BARCODE_ORACLE` fails the barcode-decode
oracle's dependencies. `OracleGate` keys the latter on dependency name, not on
which test asks for it, so `REQUIRE_BARCODE_ORACLE` also escalates a missing
`python` for the unrelated GIF oracle (#490), since both gate on that same
name. Set `REQUIRE_ORACLES=1` locally to reproduce the CI behaviour
across the board, or one of the two scoped variables to reproduce just that
oracle's CI behaviour.

A present, correctly-identified tool still is not proof it ran: a disabled
filter, a stale gate condition, or a refactor that quietly drops the call all
leave the same pass/skip counts an engaged oracle would (#228). CI closes
that gap from the workflow side rather than in-process, since the suite runs
each test assembly as its own process and nothing guarantees which one runs
last. `ci.yml`'s Test step sets `ORACLE_INVOCATION_LOG`, which makes
`ExternalTool.RunProcess` append one `tool<TAB>first-argument` line per
successful, non-probe call to a per-process, per-target-framework file named
`<base>.<tfm>.<pid>`. An identity probe and a launch that never started are both
excluded, so neither can pad a tool's count without the tool having actually
validated anything. A step after Test concatenates the files of the leg's target
framework, sums a count per tool, and fails the leg if any tool falls below the
floor pinned next to that count; a leg with no log files at all fails too. The
env var is unset locally, so this is a no-op outside CI.

A tool that runs and answers is not the same as a tool that discriminated.
`qpdf --show-linearization` exits 0 and prints no `WARNING` for both a
linearized and a non-linearized file (the negative case just prints
`<file> is not linearized` instead), so an assertion that stops at the exit
code passes either way (#234). Before an oracle assertion ships, run the
oracle by hand against a deliberately broken copy of the fixture — a
truncated file, a flipped conformance flag — and note what changes in its
output. Assert on that value, not just the exit code:
`Assert.True(stdout.Contains("linearization data:"), ...)` fails on the
broken copy where `exit == 0` alone does not. Not every command needs this:
`qpdf --check` already prints `File is linearized` or `File is not
linearized` directly, so a test that reads that line already discriminates;
the exit code is the part of `--check` that doesn't (a warning just adds
`WARNING` lines and exit 3, on top of whichever of those two lines fired).

The `Enforce coverage threshold` step that follows the `Test` step in `ci.yml` reads whatever that
run wrote, so reproducing its percentage locally needs the same invocation. `coverlet.MTP` (#200)
reads its instrumentation scope from `coverlet.testconfig.json` (copied to every test host's
own output directory as `testconfig.json` by `tests/Directory.Build.props`) rather than a
`--settings` runsettings file; on the command line, `--coverlet` after `--` is only the activation
switch. CI selects one framework per leg with `--framework`; use `net11.0` for the other leg:

```bash
dotnet test VellumPdf.slnx -c Release --framework net10.0 --results-directory-layout per-module \
    --results-directory <dir> -- --coverlet --coverlet-single-hit
```

CI passes `--coverlet-single-hit`, which caps a line's hit count at one (#801) so instrumented
code runs faster. The gate counts a line as covered when its `hits` attribute is above zero and
reads no other count, so the cap does not change which lines it counts as covered.

Without `--results-directory-layout per-module` the gate cannot attribute a report: every test
project runs once per target framework (in CI, one framework per leg), and coverlet.MTP names a report only by its write
timestamp, so the flat layout puts the net10.0 and net11.0 reports of one project in the same
directory, where two that finish in the same millisecond could overwrite each other. Per-module
writes
`<dir>/<project>/<tfm>_<arch>/`, which is also how the gate tells the reports apart.

`coverlet.testconfig.json` scopes instrumentation to the eight shipping assemblies, the same
scope `coverlet.runsettings` held under the old VSTest collector (#229), as an include allow-list
rather than an exclude list. That distinction matters here specifically because coverlet.MTP's
command-line mode, active whenever no config file is present, merges in its own default
exclude-by-attribute list (`GeneratedCodeAttribute`, `CompilerGeneratedAttribute`), which silently
drops every compiler- and source-generator-emitted member from instrumentation — VellumPdf.Cli's
entire System.Text.Json source-generated `CliJsonContext` partial among them. A config file is
authoritative and does not get that default list injected, so scoping through `testconfig.json`
instead of `--coverlet-include`/`--coverlet-exclude` command-line options is what keeps generated
code counted the way `coverlet.collector` counted it under VSTest; measured, every one of the eight
assemblies' valid-line counts matched what this gate already carried before the migration (both
have since moved independently as unrelated PRs added code; parity is about the migration dropping
nothing, not about the two figures staying pinned together). Delete or rename `testconfig.json` out
of the test host's output directory and the run
still produces a number, just a different one: coverlet.MTP's own defaults, not what the gate
script in `ci.yml` actually thresholds.

#### Fuzzing (#99)

`VellumPdf.Reader.Tests/ParserFuzzTests.cs` runs CsCheck-driven byte-level mutation fuzzing against
`PdfLexer`, `PdfObjectParser`, and `PdfReader.Open` as ordinary `dotnet test` cases, seeded from the
committed `Fixtures/Encrypted`, `Fixtures/ThirdParty`, and `Fixtures/Fuzz` corpora.

**A robustness oracle, not a conformance one.** The only thing it asserts is that no crash-class
exception (`IndexOutOfRangeException`, `NullReferenceException`, `OutOfMemoryException`,
`OverflowException`, and similar) ever escapes those three entry points — see the class doc for why
throwing one of the three declared types is not required to be the correct outcome for a given
mutated input. The default budget (`VELLUMPDF_FUZZ_ITER`, a few thousand iterations per case) is
fast enough to run in every PR; `.github/workflows/fuzz-nightly.yml` runs the same tests on a
schedule with a budget roughly two orders of magnitude larger.

A failing case prints a CsCheck seed and its own minimized (shrunk) input directly in the assertion
message. Reproduce it locally by setting `CsCheck_Seed` to that value and re-running — see
`ParserFuzzTests.cs`'s "Determinism" doc. Finding a crash is not, on its own, a fix: per
`Fixtures/Fuzz/README.md`'s capture rule, the fixing PR must minimize the input, fix the underlying
defect, and commit the minimized bytes to `Fixtures/Fuzz/` (SHA-256-pinned and token-scanned, like
the other two corpora) so the regression is fuzzed forever after rather than replayed once.

### 6. AOT smoke test

```pwsh
pwsh ./eng/aot/run-aot-smoke.ps1
```

This publishes the library with Native AOT and runs a smoke test to verify the
library is AOT- and trim-compatible. Requires Visual Studio Build Tools (the
script uses `vswhere` to locate the VS Installer directory).

## Public API workflow

The repository uses `Microsoft.CodeAnalysis.PublicApiAnalyzers` to lock the
public API surface of every shippable project. The analyzer compares the live
public surface against two baseline files in each project directory:

- `PublicAPI.Shipped.txt` — symbols in the last published release.
- `PublicAPI.Unshipped.txt` — symbols added or removed since then.

**If your change adds, removes, or renames any public symbol**, you must update
`PublicAPI.Unshipped.txt` in the affected project(s). The build is an error
otherwise. Use the IDE code-fix (`RS0016` / `RS0017`) or edit the file manually.
Do not add symbols to `PublicAPI.Shipped.txt` — that file is updated only at
release time.

## Public XML documentation states the boundary

Every public member documents where its boundary is and what a caller must not do, not only what
it is. Write it in the same commit as the member.

The shape, copied from `TextStyle.FontSize` in `src/VellumPdf.Layout/Core/TextStyle.cs`:

- `<summary>` says what the member is.
- An `<exception>` tag for every type a call can raise, including when the throw lands in a
  **later** call rather than this one, which in the layout engine usually means `Document.Save`.
  List each type separately even when one derives from another. `Document.Save` throws
  `ArgumentOutOfRangeException` for a `PageSize` that is not positive and finite, and
  `ArgumentException` when the margins meet or exceed it. The second type is the first one's base,
  so a catch clause written for the base says nothing about which of the two actually fired.
- `<remarks>` opens with a plain sentence naming what is refused, which call throws it, and why.
  Not just the fact.
- A following `<para>` for input that is accepted today but should not be relied on: what it does
  now, and which major version will reject it. Bold the marker word itself, `**Attention**` or
  `**NOTE**`, always. Bold the operative negation too, usually **not**, only where the paragraph
  turns on one; a paragraph with no negation to turn on is conforming without a second bolded word.
  Reserve **Attention** for a paragraph a caller could actually fall into; a paragraph that only
  states a mechanism gets a plain sentence instead.

- A `<para>` for what the member **silently ignores**. A public member has three sets, not two:
  what it accepts, what it refuses, and what it neither reads nor refuses. The third is the one
  that hurts, because the call succeeds and returns something different from what the caller
  asked for. `TiffImageLoader` documented its refusals completely and still ignored `Orientation`,
  ignored `ExtraSamples` and read only the first page, so a conforming file came back as a
  different image with nothing reported. Answer it mechanically: take the format's or type's own
  field list and grep the implementation for each name. A field that appears nowhere is a sentence
  you owe the caller.

Two rules about the writing itself, both learned the hard way:

- **Measure each non-finite value separately.** `NaN`, positive infinity and negative infinity
  take different branches, and a sentence about "a non-finite value" that was measured on one of
  them is usually wrong about the other two. A positive-infinity image width, for instance, is
  clamped and accepted, while `NaN` is refused.
- **Check the member does not already have a `<remarks>` block.** Two `<remarks>` elements on one
  member compile without a warning, and renderers show one of the two, so a contradiction between
  them is invisible until a reader hits it.

## Branch and PR etiquette

- **Target `main`.** All pull requests should be opened against the `main`
  branch. The one exception is a patch release cut from an older tag, which
  lives on a `release/x.y.z` branch because `main` carries work the patch must
  not ship. CI runs on `release/**`, but GitHub reads the workflow from the
  branch being pushed, so a branch cut from a tag older than that trigger gets
  no CI until the workflow change is cherry-picked onto it as well (#462).
- **One logical change per PR.** Keep pull requests focused. Split unrelated
  fixes into separate PRs.
- **Link issues.** Reference the relevant GitHub issue in the PR description
  (e.g. `Closes #N`).
- **Update CHANGELOG.md.** Add an entry under `## [Unreleased]` in the
  appropriate subsection (`Added`, `Changed`, `Fixed`, `Security`, `Removed`,
  `Deprecated`).
- **Commit messages.** Use the imperative mood in the subject line
  (`Add foo`, not `Added foo`). Keep the subject under 72 characters.
- **Draft PRs are welcome** for early feedback on direction before a change is
  complete.

## Architecture notes

VellumPdf follows a strict layered architecture with inward-only, acyclic
dependencies. The kernel (`VellumPdf.Kernel`) depends only on the .NET base
class library; feature packages depend inward only. See
[docs/architecture.md](docs/architecture.md) for the full picture before making
structural changes.
