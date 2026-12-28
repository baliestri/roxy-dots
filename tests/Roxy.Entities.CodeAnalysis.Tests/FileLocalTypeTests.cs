// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>
///   Exercises systems and modules that involve a <c>file</c> type. Generated code is in another file, so it can
///   neither name such a type nor complete one that is partial.
/// </summary>
public sealed class FileLocalTypeTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    [Component] public struct Value<T> : IComponent where T : unmanaged { public T Data; }
    [Tag] public struct Label<T> : IComponent;
    [Tag] file struct Hidden : IComponent;
    [Component] file struct HiddenData : IComponent { public int X; }
    file struct Plain { public int X; }
    file static class Holder { [Tag] internal struct Inner : IComponent; }
    file readonly struct Handwritten : ISystem;

    """;

  [Theory]
  [InlineData("WithAll<Hidden>", "Hidden")]
  [InlineData("WithAny<Hidden>", "Hidden")]
  [InlineData("WithNone<Hidden>", "Hidden")]
  [InlineData("WithChanged<HiddenData>", "HiddenData")]
  [InlineData("RunBefore<Handwritten>", "Handwritten")]
  [InlineData("RunAfter<Handwritten>", "Handwritten")]
  [InlineData("WithAll<Holder.Inner>", "Inner")]
  [InlineData("WithAll<Value<Plain>>", "Value<Plain>")]
  [InlineData("WithNone<Value<Value<Plain>>>", "Value<Value<Plain>>")]
  [InlineData("WithAll<Value<(int, Plain)>>", "Value<(int, Plain)>")]
  [InlineData("WithAll<Label<Plain[]>>", "Label<Plain[]>")]
  [InlineData("WithAll<Label<Plain*[]>>", "Label<Plain*[]>")]
  [InlineData("WithAll<Label<delegate*<Plain, void>[]>>", "Label<delegate*<Plain, void>[]>")]
  [InlineData("WithAll<Label<delegate*<Plain>[]>>", "Label<delegate*<Plain>[]>")]
  public async Task Attribute_that_names_a_file_local_type_is_reported_and_generates_nothing(string attribute,
    string name) {
    var token = TestContext.Current.CancellationToken;
    // The struct is unsafe only so that the attributes with pointers compile.
    var compilation = GeneratorHarness.Compile(PREAMBLE + "[System] [" + attribute +
                                               "] public readonly unsafe partial struct S : ISystem { public void Execute(ref Position p) { } }");
    AssertGeneratesNothing(compilation);
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation, token));
    Assert.Equal("ROXY0128", diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    Assert.Equal(attribute,
      (await diagnostic.Location.SourceTree!.GetTextAsync(token)).ToString(diagnostic.Location.SourceSpan));
    Assert.Contains("'" + name + "'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
  }

  [Fact]
  public async Task Every_attribute_that_names_a_file_local_type_is_reported() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + """
    [System] [WithAll<Hidden>, WithNone<HiddenData>] [RunAfter<Handwritten>]
    public readonly partial struct S : ISystem { public void Execute(ref Position p) { } }
    """);
    AssertGeneratesNothing(compilation);
    var diagnostics = await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken);
    Assert.Equal(["ROXY0128", "ROXY0128", "ROXY0128"], diagnostics.Select(static diagnostic => diagnostic.Id),
      StringComparer.Ordinal);
  }

  // The runner is nested in the system, so it can name whatever the system can, as long as it is not file-local.
  [Theory]
  [InlineData(
    "public partial class Outer { [Tag] private struct T : IComponent; [System] [WithAll<T>] public readonly partial struct S : ISystem { public void Execute(ref Position p) { } } }")]
  [InlineData(
    "public partial class Outer { private struct T { public int X; } [System] [WithNone<Value<T>>] public readonly partial struct S : ISystem { public void Execute(ref Position p) { } } }")]
  [InlineData(
    "public class Base { [Tag] protected struct T : IComponent; } public partial class Outer : Base { [System] [WithAny<T>] public readonly partial struct S : ISystem { public void Execute(ref Position p) { } } }")]
  [InlineData(
    "public partial class Outer { private readonly struct T : ISystem; [System] [RunAfter<T>] public readonly partial struct S : ISystem { public void Execute(ref Position p) { } } }")]
  [InlineData(
    "[System] [WithAll<S.T>] public readonly partial struct S : ISystem { [Tag] private struct T : IComponent; public void Execute(ref Position p) { } }")]
  [InlineData(
    "public partial class Outer { [Tag] private struct T : IComponent; [System] [WithAll<T>] private readonly partial struct S : ISystem { public void Execute(ref Position p) { } } }")]
  public async Task Attribute_that_names_a_private_type_the_system_can_reach_is_accepted(string source) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + source);
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Single(result.GeneratedTrees);
    Assert.Empty(GeneratorHarness.Errors(output));
  }

  [Theory]
  [InlineData("[System] file readonly partial struct S : ISystem { public void Execute(ref Position p) { } }",
    "ROXY0101", "S")]
  [InlineData("[System] file readonly partial record struct S : ISystem { public void Execute(ref Position p) { } }",
    "ROXY0101", "S")]
  [InlineData(
    "[System] [Parallel] file readonly partial struct S : ISystem { public void Execute(ref Position p) { } }",
    "ROXY0101", "S")]
  [InlineData(
    "file partial class Outer { [System] public readonly partial struct S : ISystem { public void Execute(ref Position p) { } } }",
    "ROXY0101", "S")]
  [InlineData(
    "file partial class Outer { public partial struct Middle { [System] public readonly partial struct S : ISystem { public void Execute(ref Position p) { } } } }",
    "ROXY0101", "S")]
  [InlineData("[Module] file partial struct M;", "ROXY0201", "M")]
  [InlineData("[Module] file partial record struct M;", "ROXY0201", "M")]
  public async Task File_local_declaration_is_reported_and_generates_nothing(string source, string id, string name) {
    var token = TestContext.Current.CancellationToken;
    // Without the other file-local types, which a module reports on their own.
    var compilation = GeneratorHarness.Compile("""
      using Roxy.Entities;
      [Component] public struct Position : IComponent { public float X; }

      """ + source);
    AssertGeneratesNothing(compilation);
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation, token));
    Assert.Equal(id, diagnostic.Id);
    Assert.Equal(name,
      (await diagnostic.Location.SourceTree!.GetTextAsync(token)).ToString(diagnostic.Location.SourceSpan));
    Assert.Contains("file-local", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
  }

  // The point of a file-local type is that another file may use its name, and both would ask for one output.
  [Fact]
  public void File_local_systems_with_the_same_name_do_not_stop_the_generator() {
    const string SYSTEM = """
      using Roxy.Entities;
      [System] file readonly partial struct S : ISystem { public void Execute(Entity e) { } }
      """;
    const string VALID = """
      using Roxy.Entities;
      [System] public readonly partial struct Valid : ISystem { public void Execute(Entity e) { } }
      """;
    var (output, result) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(SYSTEM, SYSTEM, VALID));
    Assert.Empty(result.Diagnostics);
    Assert.EndsWith("Valid.Runner.g.cs", Assert.Single(result.GeneratedTrees).FilePath, StringComparison.Ordinal);
    Assert.Empty(GeneratorHarness.Errors(output));
  }

  private static void AssertGeneratesNothing(CSharpCompilation compilation) {
    // The source compiles on its own, so nothing but a diagnostic of ours would tell what is wrong.
    Assert.Empty(GeneratorHarness.Errors(compilation));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(GeneratorHarness.Errors(output));
    Assert.Empty(result.GeneratedTrees);
  }
}
