// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>
///   Exercises inputs whose type is less accessible than the system. <c>Execute</c> may be private, so the source
///   compiles, but the runner takes its inputs through a public method.
/// </summary>
public sealed class InputAccessibilityTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    public struct Box<T> where T : unmanaged { public T Data; }
    internal struct Hidden { public int X; }

    """;

  private readonly static string[] _accessibilities = [
    "public", "internal", "protected internal", "protected", "private protected", "private"
  ];

  [Theory]
  [InlineData(
    "[System] public readonly partial struct S : ISystem { internal void Execute(ref Position p, [Input] in Hidden d) { } }")]
  [InlineData(
    "[System] [Parallel] public readonly partial struct S : ISystem { internal void Execute(ref Position p, [Input] in Hidden d) { } }")]
  [InlineData(
    "[System] public readonly partial struct S : ISystem { internal void Execute(ref Position p, [Input] in Box<Hidden> d) { } }")]
  [InlineData(
    "[System] public readonly partial struct S : ISystem { internal void Execute(ref Position p, [Input] in Box<Box<Hidden>> d) { } }")]
  [InlineData(
    "[System] public readonly partial struct S : ISystem { internal void Execute(ref Position p, [Input] in (int, Hidden) d) { } }")]
  [InlineData(
    "[System] public readonly partial struct S : ISystem { private struct T { public int X; } private void Execute(ref Position p, [Input] in T d) { } }")]
  [InlineData(
    "[System] internal readonly partial struct S : ISystem { private struct T { public int X; } private void Execute(ref Position p, [Input] in T d) { } }")]
  [InlineData(
    "[System] [Parallel] public readonly partial struct S : ISystem { private struct T { public int X; } private void Execute(ref Position p, [Input] in T d) { } }")]
  [InlineData(
    "[System] public readonly partial struct S : ISystem { private enum T { A } private void Execute(ref Position p, [Input] in T d) { } }")]
  [InlineData(
    "internal static class Holder { public struct T { public int X; } } [System] public readonly partial struct S : ISystem { private void Execute(ref Position p, [Input] in Holder.T d) { } }")]
  [InlineData(
    "public partial class Outer { private struct T { public int X; } [System] public readonly partial struct S : ISystem { private void Execute(ref Position p, [Input] in T d) { } } }")]
  [InlineData(
    "public partial class Outer { protected struct T { public int X; } [System] public readonly partial struct S : ISystem { private void Execute(ref Position p, [Input] in T d) { } } }")]
  public async Task Input_less_accessible_than_the_system_is_reported_and_generates_nothing(string source) {
    var token = TestContext.Current.CancellationToken;
    var compilation = GeneratorHarness.Compile(PREAMBLE + source);
    // The source compiles on its own, so nothing but a diagnostic of ours would tell what is wrong.
    Assert.Empty(GeneratorHarness.Errors(compilation));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(GeneratorHarness.Errors(output));
    Assert.Empty(result.GeneratedTrees);
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation, token));
    Assert.Equal("ROXY0108", diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    Assert.Equal("d",
      (await diagnostic.Location.SourceTree!.GetTextAsync(token)).ToString(diagnostic.Location.SourceSpan));
    Assert.Contains("accessible", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(
    "[System] internal readonly partial struct S : ISystem { public void Execute(ref Position p, [Input] in Hidden d) { } }")]
  [InlineData(
    "[System] [Parallel] internal readonly partial struct S : ISystem { public void Execute(ref Position p, [Input] in (int, Box<Hidden>) d) { } }")]
  [InlineData(
    "internal partial class Outer { [System] public readonly partial struct S : ISystem { public void Execute(ref Position p, [Input] in Hidden d) { } } }")]
  [InlineData(
    "public partial class Outer { private struct T { public int X; } [System] private readonly partial struct S : ISystem { public void Execute(ref Position p, [Input] in T d) { } } }")]
  [InlineData(
    "public partial class Outer { private struct T { public int X; } private partial class Middle { [System] public readonly partial struct S : ISystem { public void Execute(ref Position p, [Input] in T d) { } } } }")]
  [InlineData(
    "public class Base { protected struct T { public int X; } } public partial class Outer : Base { [System] protected readonly partial struct S : ISystem { public void Execute(ref Position p, [Input] in T d) { } } }")]
  [InlineData(
    "[System] public readonly partial struct S : ISystem { public struct T { public int X; } private void Execute(ref Position p, [Input] in T d) { } }")]
  [InlineData(
    "[System] public readonly partial struct S : ISystem { private void Execute(ref Position p, [Input] in float d) { } }")]
  public async Task Input_as_accessible_as_the_system_is_accepted(string source) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + source);
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Single(result.GeneratedTrees);
    Assert.Empty(GeneratorHarness.Errors(output));
  }

  // An internal type of an assembly that shares its internals counts as internal here too.
  [Theory]
  [InlineData("internal", 0)]
  [InlineData("public", 1)]
  public async Task Internal_input_of_a_friend_assembly_follows_the_same_rule(string accessibility, int reported) {
    var token = TestContext.Current.CancellationToken;
    var friend = CSharpCompilation.Create("Friend", [
      CSharpSyntaxTree.ParseText(
        "[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Consumer\")] internal struct Shared { public int X; }",
        cancellationToken: token)
    ], GeneratorHarness.References, GeneratorHarness.Options);
    var compilation = GeneratorHarness.Compile(PREAMBLE + "[System] " + accessibility +
                                               " readonly partial struct S : ISystem { private void Execute(ref Position p, [Input] in Shared d) { } }")
      .AddReferences(friend.ToMetadataReference());
    Assert.Empty(GeneratorHarness.Errors(compilation));
    Assert.Equal(reported,
      (await GeneratorHarness.AnalyzeAsync(compilation, token)).Count(static diagnostic
        => string.Equals(diagnostic.Id, "ROXY0108", StringComparison.Ordinal)));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Equal(1 - reported, result.GeneratedTrees.Length);
    Assert.Empty(GeneratorHarness.Errors(output));
  }

  // The rule is the one of the compiler, which has no public API for it. Each case has a public method like the one
  // of the runner, so the compiler says which inputs it rejects there.
  [Fact]
  public async Task Input_is_reported_exactly_when_the_compiler_rejects_it_in_a_public_method() {
    var token = TestContext.Current.CancellationToken;
    var cases = Combinations().ToArray();
    var source = new StringBuilder("""
      using Roxy.Entities;
      [Component] public struct Position : IComponent { public float X; }

      """);
    for (var index = 0; index < cases.Length; index++)
      source.Append(CultureInfo.InvariantCulture, $"namespace N{index} {{ {cases[index]} }}\n");

    var compilation = GeneratorHarness.Compile(source.ToString());
    var errors = GeneratorHarness.Errors(compilation);
    Assert.All(errors, static error => Assert.Equal("CS0051", error.Id));
    var rejected = CasesOf(errors, cases);
    var reported = CasesOf((await GeneratorHarness.AnalyzeAsync(compilation, token))
      .Where(static diagnostic => string.Equals(diagnostic.Id, "ROXY0108", StringComparison.Ordinal)), cases);
    Assert.NotEmpty(rejected);
    Assert.NotEqual(cases.Length, rejected.Length);
    Assert.Equal(rejected, reported, StringComparer.Ordinal);

    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Equal(cases.Length - rejected.Length, result.GeneratedTrees.Length);
    Assert.Equal(errors.Length, GeneratorHarness.Errors(output).Length);
  }

  // Every accessibility of the input and of the system, with the input next to the system, inherited by the type that
  // contains it, in a type next to it, and one level further out.
  private static IEnumerable<string> Combinations() {
    const string SYSTEM =
      "readonly partial struct S : ISystem { private void Execute(ref Position p, [Input] in T d) { } public sealed class Probe { public void Run(in T d) { } } }";
    foreach (var outer in (string[])["public", "internal"])
      foreach (var input in _accessibilities)
        foreach (var system in _accessibilities) {
          var declaration = input + " struct T { public int X; }";
          yield return $"{outer} partial class Outer {{ {declaration} [System] {system} {SYSTEM} }}";
          yield return
            $"public class Base {{ {(string.Equals(input, "private", StringComparison.Ordinal) ? "public struct T { public int X; }" : declaration)} }} {outer} partial class Outer : Base {{ [System] {system} {SYSTEM} }}";
          yield return
            $"{outer} partial class Outer {{ {input} class Holder {{ public struct T {{ public int X; }} }} [System] {system} {SYSTEM.Replace("in T", "in Holder.T", StringComparison.Ordinal)} }}";
          foreach (var middle in _accessibilities)
            yield return
              $"{outer} partial class Outer {{ {declaration} {middle} partial class Middle {{ [System] {system} {SYSTEM} }} }}";
        }
  }

  private static string[] CasesOf(IEnumerable<Diagnostic> diagnostics, string[] cases)
    => [
      .. diagnostics.Select(static diagnostic => diagnostic.Location.GetLineSpan().StartLinePosition.Line - 2)
        .Distinct().Order().Select(index => cases[index])
    ];
}
