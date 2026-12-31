# Contributing to Roxy DOTS

Thanks for your interest. This document covers how to build, validate, and submit changes. For how the runtime
behaves, see the [wiki](wiki/Home.md).

## Prerequisites

There are three ways to get the tools:

| Way                                          | Provides                                                                                                                                                           | You install                                   |
| -------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------ | --------------------------------------------- |
| [devenv](https://devenv.sh), on Linux or WSL | The .NET SDK, the .NET 8 runtime, Node.js, pnpm, the NativeAOT toolchain of Linux, what the Stride smoke needs, `shellcheck`, `shfmt`, `ruff`, and the tasks below | Nix and devenv                                |
| [mise](https://mise.jdx.dev)                 | The .NET SDK and .NET 8                                                                                                                                            | mise, and the other tools for what you change |
| By hand                                      |                                                                                                                                                                    | Everything                                    |

`global.json` pins the SDK to **10.0.405** or a later patch, and `dotnet-tools.json` pins the JetBrains ReSharper
command line tools (`dotnet tool restore`). The native toolchains of NativeAOT are in
[Getting started](wiki/Getting-Started.md#requirements).

WebAssembly with Emscripten AOT needs the `wasm-tools` workload in all three: `dotnet workload install wasm-tools`. The
SDK of devenv is read-only, so there the workload goes to `~/.dotnet`.

## Repository layout

```text
source/
  Roxy.Entities                 runtime: storage, queries, command buffers, declaration contracts
  Roxy.Entities.Transforms      hierarchies and world transforms, packed separately
  Roxy.Entities.Godot           Godot integration, packed separately: draws crowds through MultiMesh
  Roxy.Entities.Stride          Stride integration, packed separately: draws crowds through one instanced model
  Roxy.Entities.CodeAnalysis    source generator and analyzers (netstandard2.0)
  Roxy.Entities.CodeAnalysis.CodeFixes   automatic fixes for the diagnostics (netstandard2.0)
tests/
  Roxy.Entities.Tests           runtime tests
  Roxy.Entities.Transforms.Tests   tests of the package of hierarchies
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
site/                           the documentation site, made with Astro from wiki/ and CHANGELOG.md
wiki/                           reference documentation
```

## Building and testing

With devenv, the usual commands are tasks. `devenv tasks list` shows all of them:

| Task                                  | Does                                                                                |
| ------------------------------------- | ----------------------------------------------------------------------------------- |
| `devenv tasks run roxy:build`         | Builds the solution in Debug                                                        |
| `devenv tasks run roxy:build-release` | Builds the solution in Release                                                      |
| `devenv tasks run roxy:test`          | Runs all tests in Debug                                                             |
| `devenv tasks run roxy:test-release`  | Runs all tests in Release                                                           |
| `devenv tasks run roxy:inspect`       | Runs the ReSharper inspection on the C# files that you changed, after a Debug build |
| `devenv tasks run roxy:format`        | Runs the ReSharper cleanup on the C# files that you changed                         |
| `devenv tasks run roxy:lint`          | Checks the shell and Python scripts                                                 |
| `devenv tasks run roxy:validate`      | Does all of the above, in the right order                                           |

The plain commands work everywhere, and are the ones to use on Windows:

```bash
dotnet restore Roxy.slnx
dotnet build Roxy.slnx -c Release
dotnet test --solution Roxy.slnx -c Release -- --minimum-expected-tests 1
```

The Stride projects are in `Roxy.Stride.slnx`, because the packages of the engine take about 2 GB. Work on it on Linux x64.

Tests run on **Microsoft.Testing.Platform**, not VSTest, with xUnit v3. VSTest filters and options do not apply.

## Before you submit

After any C# change, run `devenv tasks run roxy:validate`, or these commands in order:

```bash
dotnet tool restore
dotnet build Roxy.slnx -c Debug
dotnet jb inspectcode Roxy.slnx --stdout --format=Text --no-build --properties:Configuration=Debug
dotnet jb cleanupcode --profile="Built-in: Full Cleanup" Roxy.slnx
dotnet build Roxy.slnx -c Release
dotnet test --solution Roxy.slnx -c Debug -- --minimum-expected-tests 1
dotnet test --solution Roxy.slnx -c Release -- --minimum-expected-tests 1
```

The task inspects and cleans up only the C# files that differ from the last commit, so run it before committing.

- **The inspection must report no findings.** Findings do not make the command fail, so read its output. Fix real
  problems and apply style suggestions that preserve the code's intent. When a finding flags a deliberate choice,
  suppress it with `[SuppressMessage]` at the smallest scope, with the exact inspection ID and a concrete
  justification. Do not suppress globally.
- **Builds have no warnings.** Compiler and analyzer warnings are errors, and `Meziantou.Analyzer` applies to
  every project.
- Review what the cleanup changed. An automatic rewrite is never a reason to weaken a test or a contract.

Depending on what you touched, also run:

| Change                                                              | Task                                                                                         |
| ------------------------------------------------------------------- | -------------------------------------------------------------------------------------------- |
| Runtime, generator, `Roxy.Entities.Transforms`, or the smoke itself | `aot:smoke`, then `aot:publish`, which publishes for the system it runs on, and `wasm:smoke` |
| A hot path, or the benchmarks                                       | `roxy:benchmark` (or `roxy:benchmark-full` for the full mode)                                |
| `Roxy.Entities.Godot`, or its smoke                                 | `godot:smoke` (Linux x64; downloads Godot 4.4 and 4.8 once)                                  |
| `Roxy.Entities.Stride`, its tests, or its smoke                     | `stride:validate`, then `stride:smoke` (Linux x64)                                           |
| `site/`, `wiki/`, or the changelog template                         | `site:validate`                                                                              |
| Project files or packaging                                          | `roxy:pack`, and `stride:pack` for `Roxy.Entities.Stride`                                    |

Without devenv, the commands of each task are in [`devenv.nix`](devenv.nix), and the packages that the smokes need on
Ubuntu are in [`ci.yml`](.github/workflows/ci.yml). On Windows, publish the smoke with NativeAOT and run it like this,
for `net8.0` and `net10.0`:

```powershell
dotnet publish tests/Roxy.Entities.AotSmoke/Roxy.Entities.AotSmoke.csproj -c Release -f net10.0 -r win-x64 -o artifacts/aot/net10.0/win-x64
./artifacts/aot/net10.0/win-x64/Roxy.Entities.AotSmoke.exe
```

## Documentation site

[roxy.baliestri.dev](https://roxy.baliestri.dev) shows the `wiki/` of every release tag, so a change to the wiki appears
there with the next release. Pull requests build the site with the wiki of the branch, as a version named `next` that is
never published.

| Task            | Does                                                                                          |
| --------------- | --------------------------------------------------------------------------------------------- |
| `site:dev`      | Serves the site with the wiki on disk, without the search. Restart it after changing the wiki |
| `site:preview`  | Builds the site with the wiki on disk and serves it as it is published                        |
| `site:validate` | Checks, tests, and builds the site, with the wiki on disk and with releases only              |

Without devenv, use Node.js 24.2 or later and pnpm 12 in `site/`: `pnpm install`, then the scripts of
[`package.json`](site/package.json).

- **A new wiki page needs a place in the navigation**, in [`navigation.ts`](site/src/lib/navigation.ts), with a short
  description. The build fails without it. Pages of diagnostics are listed on their own.
- **A page starts with its title**, and links to other pages by their file, such as `Queries.md#traversal`. A link to a
  file or a heading that does not exist fails the build.
- **The changelog is read strictly.** A change to `cliff.toml` that writes a new kind of line or group needs a change in
  [`changelog.ts`](site/src/lib/changelog.ts).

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

After a merge, `inspection-cache.yml` inspects `develop` and saves the ReSharper caches, which make the inspection of
the next pull requests faster. The release workflow does not use them.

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
