# Contributing to Roxy DOTS

Thanks for your interest. This document covers how to build, validate, and submit changes. For how the runtime
behaves, see the [wiki](wiki/Home.md).

## Prerequisites

- .NET SDK **10.0.403**, pinned by `global.json` with `rollForward: latestPatch` and previews disabled.
- PowerShell 7 (`pwsh`) for the task script.
- JetBrains ReSharper command line tools, available as `jb`
  (`dotnet tool install -g JetBrains.ReSharper.GlobalTools`), for code cleanup and inspection.
- For NativeAOT: the native toolchain listed in [Getting started](wiki/Getting-Started.md#requirements).

## Repository layout

```text
source/
  Roxy.Entities                 runtime: storage, queries, command buffers, declaration contracts
  Roxy.Entities.CodeAnalysis    source generator and analyzers (netstandard2.0)
  Roxy.Entities.CodeAnalysis.CodeFixes   automatic fixes for the diagnostics (netstandard2.0)
tests/
  Roxy.Entities.Tests           runtime tests
  Roxy.Entities.CodeAnalysis.Tests   generator, analyzer, code fix, and diagnostic catalog tests
  Roxy.Entities.AotSmoke        standalone consumer, run under the JIT and published with NativeAOT
benchmarks/
  Roxy.Entities.Benchmarks      self-contained benchmark executable
tools/
  dev.ps1                       development tasks
wiki/                           reference documentation
```

## Building and testing

`tools/dev.ps1` wraps the usual command sequences as named tasks:

```powershell
pwsh -NoProfile -File ./tools/dev.ps1 -List              # every task and option
pwsh -NoProfile -File ./tools/dev.ps1 -Task Build
pwsh -NoProfile -File ./tools/dev.ps1 -Task Test         # the whole solution
pwsh -NoProfile -File ./tools/dev.ps1 -Task Test -Project Roxy.Entities.Tests -Configuration Release
pwsh -NoProfile -File ./tools/dev.ps1 -Task Test -Changed # only the test classes changed since HEAD
pwsh -NoProfile -File ./tools/dev.ps1 -Task Validate -Apply
pwsh -NoProfile -File ./tools/dev.ps1 -Task Validate -Apply -All
```

The plain commands work too:

```powershell
dotnet restore Roxy.slnx
dotnet build Roxy.slnx -c Release
dotnet test --solution Roxy.slnx -c Release -- --minimum-expected-tests 1
```

Tests run on **Microsoft.Testing.Platform**, not VSTest, with xUnit v3. VSTest filters and options do not apply.

## Before you submit

Run the validation cycle after any C# change:

```powershell
pwsh -NoProfile -File ./tools/dev.ps1 -Task Validate -Apply        # what changed since HEAD
pwsh -NoProfile -File ./tools/dev.ps1 -Task Validate -Apply -All   # everything, before submitting
```

It runs, in order:

1. `jb inspectcode` on the solution. If it reports findings, the cycle stops there: fix or justify them first,
   so the cleanup formats the corrected code.
2. `jb cleanupcode` with the Full Cleanup profile, on the C# files changed since `HEAD` (staged, unstaged, or
   untracked), or on the whole solution with `-All`.
3. A build.
4. The tests in Debug and Release: only the test classes whose files changed since `HEAD`, matched by file
   name, or every test with `-All`. A changed file that holds no test class, such as a fixture, selects
   nothing.
5. `git diff --check`.

`-Apply` is required because the cleanup rewrites files; without it the cleanup step only lists what it would
clean up. While working on a change, the default keeps the cycle short; run it with `-All` once before you
submit, since a change can break tests whose files it did not touch.

- **The inspection must report no findings.** Fix real problems and apply style suggestions that preserve the
  code's intent. When a finding flags a deliberate choice, suppress it with `[SuppressMessage]` at the smallest
  scope, with the exact inspection ID and a concrete justification. Do not suppress globally.
- **Builds have no warnings.** Compiler and analyzer warnings are errors, and `Meziantou.Analyzer` applies to
  every project.
- Review what the cleanup changed. An automatic rewrite is never a reason to weaken a test or a contract.

Depending on what you touched, also run:

| Change | Task |
| --- | --- |
| Runtime, generator, or the smoke itself | `-Task AotSmoke`, then `-Task AotPublish` |
| A hot path, or the benchmarks | `-Task Benchmark` (add `-Full` for the full mode) |
| Project files or packaging | `-Task Pack`, which packs the runtime and verifies the generator and the code fixes are inside |

`AotPublish` changes lock files for the target runtime; run `-Task Restore` afterwards to restore them.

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

Windows x64 and Linux x64 are supported, under the JIT and under NativeAOT. The `Storage` workflow runs build,
tests, the JIT smoke, quick benchmarks, and NativeAOT publish and execution on both.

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
