// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

public sealed class IncrementalityTests {
  private const string COMPONENTS = """
    using Roxy.Entities;
    [Component] public struct P : IComponent { public float X; }
    [Tag] public struct T : IComponent;
    [Module] [DropsComponent("Q")] public partial struct M;
    [FormerName("P")] public struct OldP : Roxy.Entities.Serialization.IMigratesTo<P> { public int X; public P Migrate() => new() { X = X }; }
    """;

  private const string FIRST =
    "using Roxy.Entities; [System] public readonly partial struct A : ISystem { public void Execute(ref P p) { } }";

  private const string SECOND =
    "using Roxy.Entities; [System][WithAll<T>] public readonly partial struct B : ISystem { public void Execute(in P p) { } }";

  [Fact]
  public void Unrelated_edit_reuses_every_output() {
    var compilation = GeneratorHarness.Compile(COMPONENTS, FIRST, SECOND);
    var driver = GeneratorHarness.CreateDriver().RunGenerators(compilation, TestContext.Current.CancellationToken);
    Assert.Equal(3, driver.GetRunResult().GeneratedTrees.Length);
    var edited = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("public static class Unrelated { }",
      path: "Extra.cs", cancellationToken: TestContext.Current.CancellationToken));
    var result = driver.RunGenerators(edited, TestContext.Current.CancellationToken).GetRunResult();
    var reasons = OutputReasons(result);
    Assert.NotEmpty(reasons);
    Assert.All(reasons, static reason => Assert.True(
      reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged, reason.ToString()));
    Assert.Equal(3, result.GeneratedTrees.Length);
  }

  [Fact]
  public void Editing_one_system_regenerates_only_that_system() {
    var compilation = GeneratorHarness.Compile(COMPONENTS, FIRST, SECOND);
    var driver = GeneratorHarness.CreateDriver().RunGenerators(compilation, TestContext.Current.CancellationToken);
    var before = driver.GetRunResult();
    var tree = compilation.SyntaxTrees.Single(static candidate
      => string.Equals(candidate.FilePath, "Source1.cs", StringComparison.Ordinal));
    var edited = compilation.ReplaceSyntaxTree(tree, CSharpSyntaxTree.ParseText(
      FIRST.Replace("ref P p", "in P p", StringComparison.Ordinal), path: "Source1.cs",
      cancellationToken: TestContext.Current.CancellationToken));
    var after = driver.RunGenerators(edited, TestContext.Current.CancellationToken).GetRunResult();
    Assert.NotEqual(Text(before, "A.Runner.g.cs"), Text(after, "A.Runner.g.cs"), StringComparer.Ordinal);
    Assert.Equal(Text(before, "B.Runner.g.cs"), Text(after, "B.Runner.g.cs"));
    Assert.Equal(Text(before, "M.Module.g.cs"), Text(after, "M.Module.g.cs"));
    // Exactly one output was produced again; the other runner and the module came from the cache.
    Assert.Equal(1, OutputReasons(after).Count(static reason => reason == IncrementalStepRunReason.Modified));
    Assert.DoesNotContain(IncrementalStepRunReason.New, OutputReasons(after));
  }

  [Theory]
  [InlineData("[Component] public struct L : IComponent { public int X; }", "ReadLookup<L>", "WriteLookup<L>")]
  [InlineData("[BufferElement] public struct L : IBufferElement { public int X; }", "ReadBufferLookup<L>",
    "WriteBufferLookup<L>")]
  [InlineData("[BufferElement] public struct L : IBufferElement { public int X; }", "ReadBuffer<L>", "WriteBuffer<L>")]
  public void Changing_the_access_of_a_parameter_regenerates_only_its_system(string type, string read, string write) {
    var source = "using Roxy.Entities; " + type +
                 " [System] public readonly partial struct A : ISystem { public void Execute(in P p, " + read +
                 " l) { } }";
    var compilation = GeneratorHarness.Compile(COMPONENTS, source, SECOND);
    var driver = GeneratorHarness.CreateDriver().RunGenerators(compilation, TestContext.Current.CancellationToken);
    var tree = compilation.SyntaxTrees.Single(static candidate
      => string.Equals(candidate.FilePath, "Source1.cs", StringComparison.Ordinal));
    var edited = compilation.ReplaceSyntaxTree(tree, CSharpSyntaxTree.ParseText(
      source.Replace(read, write, StringComparison.Ordinal), path: "Source1.cs",
      cancellationToken: TestContext.Current.CancellationToken));
    var after = driver.RunGenerators(edited, TestContext.Current.CancellationToken).GetRunResult();
    Assert.Contains("access.Write<global::L>", Text(after, "A.Runner.g.cs"), StringComparison.Ordinal);
    Assert.Equal(1, OutputReasons(after).Count(static reason => reason == IncrementalStepRunReason.Modified));
  }

  [Fact]
  public void Adding_a_component_regenerates_the_module_but_no_runner() {
    var compilation = GeneratorHarness.Compile(COMPONENTS, FIRST, SECOND);
    var driver = GeneratorHarness.CreateDriver().RunGenerators(compilation, TestContext.Current.CancellationToken);
    var before = driver.GetRunResult();
    var edited = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(
      "using Roxy.Entities; [Component] public struct Q : IComponent { public int X; }", path: "Extra.cs",
      cancellationToken: TestContext.Current.CancellationToken));
    var after = driver.RunGenerators(edited, TestContext.Current.CancellationToken).GetRunResult();
    Assert.Contains("global::Q", Text(after, "M.Module.g.cs"), StringComparison.Ordinal);
    Assert.Equal(Text(before, "A.Runner.g.cs"), Text(after, "A.Runner.g.cs"));
    Assert.Equal(Text(before, "B.Runner.g.cs"), Text(after, "B.Runner.g.cs"));
    Assert.Equal(1, OutputReasons(after).Count(static reason => reason == IncrementalStepRunReason.Modified));
  }

  [Fact]
  public void Source_order_does_not_change_generated_text() {
    Assert.Equal(Texts(COMPONENTS, FIRST, SECOND), Texts(SECOND, FIRST, COMPONENTS), StringComparer.Ordinal);
    Assert.Equal(Texts(COMPONENTS, FIRST, SECOND), Texts(COMPONENTS, FIRST, SECOND), StringComparer.Ordinal);
  }

  [Fact]
  public void Generated_file_names_are_stable_and_unique() {
    var (_, result) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(COMPONENTS, FIRST, SECOND));
    Assert.Equal(["A.Runner.g.cs", "B.Runner.g.cs", "M.Module.g.cs"],
      result.GeneratedTrees.Select(static tree => Path.GetFileName(tree.FilePath)).Order(StringComparer.Ordinal),
      StringComparer.Ordinal);
  }

  private static string[] Texts(params string[] sources) {
    var (_, result) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(sources));
    return [
      .. result.GeneratedTrees.OrderBy(static tree => Path.GetFileName(tree.FilePath), StringComparer.Ordinal)
        .Select(static tree => Path.GetFileName(tree.FilePath) + "\n" + tree)
    ];
  }

  private static string Text(GeneratorDriverRunResult result, string suffix)
    => result.GeneratedTrees.Single(tree => tree.FilePath.EndsWith(suffix, StringComparison.Ordinal)).ToString();

  private static IncrementalStepRunReason[] OutputReasons(GeneratorDriverRunResult result)
    => [
      .. result.Results.Single().TrackedOutputSteps.SelectMany(static step => step.Value)
        .SelectMany(static step => step.Outputs).Select(static output => output.Reason)
    ];
}
