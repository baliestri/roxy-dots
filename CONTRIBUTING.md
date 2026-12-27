# Contributing to Roxy DOTS

Thanks for your interest. This document covers how to build, validate, and submit changes. For how the runtime
behaves, see the [wiki](wiki/Home.md).

## Prerequisites

- .NET SDK **10.0.405**, pinned by `global.json` with `rollForward: latestPatch` and previews disabled.
- `mise` (configured via `mise.toml`), which pins the .NET SDK (`lts`) and provides all repository tasks.
- JetBrains ReSharper command line tools (`dotnet jb`), pinned in `dotnet-tools.json` (run `dotnet tool restore`).
- For NativeAOT: the native toolchain listed in [Getting started](wiki/Getting-Started.md#requirements).

## Repository layout

```text
source/
  Roxy.Entities                 runtime: storage, queries, command buffers, declaration contracts
  Roxy.Entities.Godot           Godot integration, packed separately: draws crowds through MultiMesh
  Roxy.Entities.Stride          Stride integration, packed separately: draws crowds through one instanced model
  Roxy.Entities.CodeAnalysis    source generator and analyzers (netstandard2.0)
  Roxy.Entities.CodeAnalysis.CodeFixes   automatic fixes for the diagnostics (netstandard2.0)
tests/
  Roxy.Entities.Tests           runtime tests
  Roxy.Entities.Godot.Tests     Godot package tests that need no engine
  Roxy.Entities.Godot.Smoke     Godot project run by real engines; outside the solution
  Roxy.Entities.Stride.Tests    Stride package tests that need no engine
  Roxy.Entities.Stride.Smoke    Stride game that compares a crowd with one Stride entity per item
  Roxy.Entities.Stride.Smoke.Restore   packages that the asset compiler of Stride needs; restored, never built
  Roxy.Entities.CodeAnalysis.Tests   generator, analyzer, code fix, and diagnostic catalog tests
  Roxy.Entities.AotSmoke        standalone consumer, run under the JIT and published with NativeAOT
benchmarks/
  Roxy.Entities.Benchmarks      self-contained benchmark executable
docs/brand/                     logo, icon, social preview, and the script of the head in them
wiki/                           reference documentation
```

## Building and testing

`mise` wraps the usual command sequences as named tasks in `mise.toml`:

```bash
mise tasks ls
mise run build
mise run build:release
mise run test
mise run test:release
mise run validate
```

The plain commands work too:

```powershell
dotnet restore Roxy.slnx
dotnet build Roxy.slnx -c Release
dotnet test --solution Roxy.slnx -c Release -- --minimum-expected-tests 1
```

The Stride projects are in `Roxy.Stride.slnx`, because the packages of the engine take about 2 GB. Work on it on Linux x64.

Tests run on **Microsoft.Testing.Platform**, not VSTest, with xUnit v3. VSTest filters and options do not apply.

## Before you submit

Run the validation cycle after any C# change:

```bash
mise run validate
```

It runs, in order:

1. `dotnet jb inspectcode` on the solution.
2. `dotnet jb cleanupcode` with the Full Cleanup profile on the solution.
3. `dotnet build` in Debug and Release.
4. `dotnet test` in Debug and Release.

- **The inspection must report no findings.** Fix real problems and apply style suggestions that preserve the
  code's intent. When a finding flags a deliberate choice, suppress it with `[SuppressMessage]` at the smallest
  scope, with the exact inspection ID and a concrete justification. Do not suppress globally.
- **Builds have no warnings.** Compiler and analyzer warnings are errors, and `Meziantou.Analyzer` applies to
  every project.
- Review what the cleanup changed. An automatic rewrite is never a reason to weaken a test or a contract.

Depending on what you touched, also run:

| Change | Task |
| --- | --- |
| Runtime, generator, or the smoke itself | `mise run aot:smoke`, then `mise run aot:publish:linux` or `mise run aot:publish:win` |
| A hot path, or the benchmarks | `mise run benchmark` (or `mise run benchmark:full` for the full mode) |
| `Roxy.Entities.Godot`, or its smoke | `mise run godot:smoke` (Linux x64; downloads Godot 4.4 and 4.8 once) |
| `Roxy.Entities.Stride`, its tests, or its smoke | `mise run stride:validate`, then `mise run stride:smoke` (Linux x64; needs the packages that the `stride` job of `ci.yml` installs) |
| Project files or packaging | `mise run pack` |

`aot:publish:*` changes lock files for the target runtime; run `mise run restore` afterwards to restore them.

## Conventions

- **Tests first.** Write the failing test, see it fail for the expected reason, then implement.
- **Zero-allocation claims are tested**, with a warm-up and a measured interval. Do not relax a zero to make a
  test pass; find the allocation.
- **NuGet versions are central.** Put versions in `Directory.Packages.props`, never on a `PackageReference`.
  Restores generate `packages.lock.json`; commit lock file changes that belong to your change.
- **The generator stays self-contained.** It targets `netstandard2.0`, its dependencies are private, and it
  ships inside the runtime package. Roslyn must never become a run-time dependency of an application.
- **Generated code uses the public API only.** There is no generator-only path into storage.
- **Code fixes live apart.** They need the workspace APIs, which analyzers and generators must not reference,
  so they have their own project; it ships in the same package folder.
- **Diagnostic IDs are stable.** Add new `ROXY` IDs; never renumber existing ones.
- **Every diagnostic has a page.** A new rule needs `wiki/diagnostics/<ID>.md` in the layout of the existing
  pages, a row in `wiki/Diagnostics.md`, and tests for what triggers it and for what must not. The catalog
  tests run each page's examples through the analyzers and compare titles, severities, and fixes with the code.
- **A warning must be certain.** Warnings are errors in this repository and in many others, so a rule that
  fires on a guess becomes a routine suppression. If a rule fires on the repository's own code, fix the rule.
- **A code fix only changes a declaration**: modifiers, the base list, attributes, or a parameter modifier. It
  never rewrites a method body, and its tests compare the whole resulting file.
- Code, comments, messages, and documentation are written in English.

## Platforms

Windows (`win-x64`, `win-arm64`), Linux (`linux-x64`, `linux-arm64`), macOS (`osx-arm64`), and WebAssembly
(`browser-wasm`) are supported, under the JIT and under NativeAOT. The CI workflow (`ci.yml`) runs
path-filtered format and ReSharper inspection checks, solution builds and tests, JIT smoke, quick benchmarks,
NativeAOT publish and execution, WebAssembly Node.js smokes, Godot and Stride smokes, and NuGet package/vulnerability
checks, with `release.yml` handling automated Git Flow versioning and NuGet.org publishing.

CI runs on pull requests, not again after the merge. A pull request run tests the merge with the target branch as
it was when the run started, so if `develop` has advanced since then, merge it into your branch and wait for the
new run before merging. The release workflow validates all of `develop` again before it publishes.

A change that can behave differently per platform should be run on both before it is merged. Cross-publishing
from Windows is not a substitute for running on Linux; WSL2 is. Clone the repository inside the Linux file
system rather than building in a Windows-mounted directory, so the two builds do not overwrite each other's
intermediate files.

## Commits and branches

- Commits follow [Conventional Commits](https://www.conventionalcommits.org/), with the affected area as the
  scope: `feat(entities): ...`, `fix(codeanalysis): ...`, `test(entities): ...`, `chore(tools): ...`,
  `docs(readme): ...`.
- Keep commits atomic: one coherent change that builds and passes on its own.
- Branches follow git-flow. `main` holds releases and `develop` is the integration branch. Start work from
  `develop` on a `feature/<name>` or `bugfix/<name>` branch and open the pull request against `develop`.

## Reporting issues

Include the SDK version (`dotnet --version`), the operating system, whether the problem happens under the JIT,
NativeAOT, or both, and the smallest program that reproduces it. For a generator or analyzer problem, also say
which IDE or command-line tool loaded it.

## License

By contributing, you agree that your contributions are licensed under the [zlib/libpng License](LICENSE.md).
