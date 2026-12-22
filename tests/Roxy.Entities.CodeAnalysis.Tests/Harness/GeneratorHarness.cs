// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Roxy.Entities.CodeAnalysis.Diagnostics;

namespace Roxy.Entities.CodeAnalysis.Tests.Harness;

/// <summary>Compiles sources in memory against the real runtime and drives the generator over them.</summary>
internal static class GeneratorHarness {
  internal static ImmutableArray<MetadataReference> References { get; } = CreateReferences();

  internal static CSharpCompilationOptions Options { get; } = new(OutputKind.DynamicallyLinkedLibrary,
    nullableContextOptions: NullableContextOptions.Enable, allowUnsafe: true);

  internal static CSharpCompilation Compile(params string[] sources)
    => Compile(CSharpParseOptions.Default, sources);

  internal static CSharpCompilation Compile(CSharpParseOptions parseOptions, params string[] sources)
    => CSharpCompilation.Create("Consumer",
      sources.Select((source, index) => CSharpSyntaxTree.ParseText(source, parseOptions, $"Source{index}.cs")),
      References, Options);

  internal static (Compilation Output, GeneratorDriverRunResult Result) RunGenerator(CSharpCompilation compilation,
    CSharpParseOptions? parseOptions = null) {
    var driver = CreateDriver(parseOptions).RunGeneratorsAndUpdateCompilation(compilation, out var output, out var _);
    return (output, driver.GetRunResult());
  }

  /// <summary>A driver that tracks incremental steps; reuse it across runs to observe caching.</summary>
  internal static GeneratorDriver CreateDriver(CSharpParseOptions? parseOptions = null)
    => CSharpGeneratorDriver.Create([new RoxyGenerator().AsSourceGenerator()], parseOptions: parseOptions,
      driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, true));

  internal static Task<ImmutableArray<Diagnostic>> AnalyzeAsync(CSharpCompilation compilation,
    CancellationToken cancellationToken)
    => compilation.WithAnalyzers([new ContractAnalyzer(), new StructuralCallAnalyzer()])
      .GetAnalyzerDiagnosticsAsync(cancellationToken);

  internal static ImmutableArray<Diagnostic> Errors(Compilation compilation)
    => [.. compilation.GetDiagnostics().Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)];

  private static ImmutableArray<MetadataReference> CreateReferences() {
    var platform = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
    var paths = platform.Split(Path.PathSeparator).ToHashSet(StringComparer.OrdinalIgnoreCase);
    paths.Add(typeof(World).Assembly.Location);
    // The test assembly itself must not leak its own fixtures into in-memory compilations.
    paths.Remove(typeof(GeneratorHarness).Assembly.Location);
    return [
      .. paths.Order(StringComparer.OrdinalIgnoreCase).Select(static path
        => (MetadataReference)MetadataReference.CreateFromFile(path))
    ];
  }
}
