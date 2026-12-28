// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

public sealed class DiagnosticTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    [Component] public struct Velocity : IComponent { public float X; }
    [Tag] public struct Player : IComponent;
    public struct Delta { public float Value; }

    """;

  public static TheoryData<string, string, string> SystemCases
    => new() {
      { "ROXY0101", "[System] public partial struct S : ISystem { public void Execute(ref Position p) { } }", "S" },
      { "ROXY0101", "[System] public readonly partial struct S { public void Execute(ref Position p) { } }", "S" }, {
        "ROXY0101",
        "[System] public readonly partial struct S<T> : ISystem { public void Execute(ref Position p) { } }", "S"
      }, {
        "ROXY0101",
        "public class Outer { [System] public readonly partial struct S : ISystem { public void Execute(ref Position p) { } } }",
        "S"
      },
      { "ROXY0102", "[System] public readonly partial struct S : ISystem;", "S" }, {
        "ROXY0102",
        "[System] public readonly partial struct S : ISystem { public void Execute(ref Position p) { } public void Execute(in Velocity v) { } }",
        "S"
      }, {
        "ROXY0103",
        "[System] public readonly partial struct S : ISystem { public static void Execute(ref Position p) { } }",
        "Execute"
      }, {
        "ROXY0103", "[System] public readonly partial struct S : ISystem { public int Execute(ref Position p) => 0; }",
        "Execute"
      }, {
        "ROXY0104", "[System] public readonly partial struct S : ISystem { public void Execute(Position p) { } }", "p"
      }, {
        "ROXY0105",
        "[System] public readonly partial struct S : ISystem { public void Execute(ref Position a, in Position b) { } }",
        "b"
      }, {
        "ROXY0106", "[System] public readonly partial struct S : ISystem { public void Execute(in Player p) { } }", "p"
      }, {
        "ROXY0107",
        "[System][WithNone<Position>] public readonly partial struct S : ISystem { public void Execute(ref Position p) { } }",
        "p"
      }, {
        "ROXY0108",
        "[System] public readonly partial struct S : ISystem { public void Execute(ref Position p, [Input] Delta d) { } }",
        "d"
      }, {
        "ROXY0108",
        "[System] public readonly partial struct S : ISystem { public void Execute(ref Position p, [Input] in string d) { } }",
        "d"
      }, {
        "ROXY0109",
        "[System] public readonly partial struct S : ISystem { public void Execute(ref Position p, World w) { } }", "w"
      }, {
        "ROXY0109", "[System] public readonly partial struct S : ISystem { public void Execute(ref Entity e) { } }", "e"
      }, {
        "ROXY0109",
        "[System] public readonly partial struct S : ISystem { public void Execute(Entity a, Entity b) { } }", "b"
      }
    };

  public static TheoryData<string, string, string> ComponentAndModuleCases
    => new() {
      { "ROXY0001", "[Component] public struct A { public int X; }", "A" },
      { "ROXY0001", "[Tag] public struct A;", "A" },
      { "ROXY0002", "public struct A : IComponent { public int X; }", "A" },
      { "ROXY0003", "[Component][Tag] public struct A : IComponent;", "A" },
      { "ROXY0004", "[Component] public struct A : IComponent { public string? Name; }", "A" }, {
        "ROXY0004",
        "[Component] public struct A : IComponent { public Holder Inner; } public struct Holder { public object? Value; }",
        "A"
      },
      { "ROXY0005", "[Tag] public struct A : IComponent { public int X; }", "A" }, {
        "ROXY0006",
        "[Module] public partial struct M; public partial class Outer { [Component] private struct A : IComponent { public int X; } }",
        "A"
      },
      { "ROXY0201", "[Module] public struct M;", "M" },
      { "ROXY0201", "public partial class Outer { [Module] public partial struct M; }", "M" },
      { "ROXY0202", "[Module] public partial struct M; [Module] public partial struct N;", "N" },
      { "ROXY0203", "[Registers<Position>] public partial struct NotModule;", "NotModule" },
      { "ROXY0203", "[RegistersResource<int>(\"count\")] public partial struct NotModule;", "NotModule" }
    };

  [Theory]
  [MemberData(nameof(ComponentAndModuleCases))]
  [MemberData(nameof(SystemCases))]
  public async Task Invalid_declaration_reports_its_error_at_the_declaration(string id, string source,
    string locationText) {
    var token = TestContext.Current.CancellationToken;
    var diagnostics = await GeneratorHarness.AnalyzeAsync(GeneratorHarness.Compile(PREAMBLE + source), token);
    var diagnostic = Assert.Single(diagnostics, candidate => string.Equals(candidate.Id, id, StringComparison.Ordinal));
    Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    Assert.Equal("Roxy.Entities", diagnostic.Descriptor.Category);
    var text = await diagnostic.Location.SourceTree!.GetTextAsync(token);
    Assert.Equal(locationText, text.ToString(diagnostic.Location.SourceSpan));
    var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
    Assert.Contains(locationText, message, StringComparison.Ordinal);
    Assert.DoesNotContain("{0}", message, StringComparison.Ordinal);
    // Only the expected rule fires: one invalid declaration must not cascade into unrelated errors.
    Assert.Equal([id], diagnostics.Select(static candidate => candidate.Id).Distinct(StringComparer.Ordinal),
      StringComparer.Ordinal);
  }

  [Theory]
  [MemberData(nameof(SystemCases))]
  public void Invalid_system_generates_no_runner(string id, string source, string locationText) {
    var (_, result) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(PREAMBLE + source));
    Assert.True(result.GeneratedTrees.IsEmpty, $"{id} at '{locationText}' must not produce generated code.");
  }

  [Fact]
  public async Task Valid_system_reports_nothing_and_generates_a_runner_that_compiles() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + """
    public static partial class Outer {
      [System] [WithAll<Player>] [WithNone<Velocity>]
      internal readonly partial struct S : ISystem {
        public void Execute(in Entity entity, ref Position position, [Input] in Delta delta, [Input] in Velocity push) { }
      }
    }
    """);
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.EndsWith("Outer.S.Runner.g.cs", Assert.Single(result.GeneratedTrees).FilePath, StringComparison.Ordinal);
    Assert.Empty(GeneratorHarness.Errors(output));
  }

  [Fact]
  public async Task Every_invalid_parameter_of_a_system_is_reported() {
    var compilation = GeneratorHarness.Compile(PREAMBLE +
                                               "[System] public readonly partial struct S : ISystem { public void Execute(Position a, in Player b, World c) { } }");
    var diagnostics = await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken);
    Assert.Equal(["ROXY0104", "ROXY0106", "ROXY0109"],
      diagnostics.Select(static candidate => candidate.Id).Order(StringComparer.Ordinal), StringComparer.Ordinal);
  }

  [Fact]
  public async Task System_using_an_invalid_component_reports_only_the_component() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + """
    [Component] public struct Managed : IComponent { public string? Name; }
    [System] public readonly partial struct S : ISystem { public void Execute(ref Managed m) { } }
    """);
    var diagnostics = await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken);
    Assert.Equal("ROXY0004", Assert.Single(diagnostics).Id);
    var (_, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(result.GeneratedTrees);
  }

  [Fact]
  public async Task Valid_declarations_report_nothing() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + """
    [Module] [Registers<Value<int>>] public partial struct M;
    [Component] public struct Value<T> : IComponent where T : unmanaged { public T Data; }
    public struct Plain { public int X; }
    internal static class Holder { [Tag] internal struct Nested : IComponent; }
    """);
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task Inaccessible_component_is_only_an_error_when_a_module_must_register_it() {
    var compilation = GeneratorHarness.Compile(PREAMBLE +
                                               "public partial class Outer { [Component] private struct A : IComponent { public int X; } }");
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
  }

  // A file-local type counts as internal, but the generated module is in another file.
  [Theory]
  [InlineData("[Module] public partial struct M; [Component] file struct Hidden : IComponent { public int X; }",
    "Hidden", "Hidden")]
  [InlineData("[Module] public partial struct M; [Tag] file struct Hidden : IComponent;", "Hidden", "Hidden")]
  [InlineData(
    "[Module] public partial struct M; file static class Outer { [Component] internal struct Hidden : IComponent { public int X; } }",
    "Hidden", "Hidden")]
  [InlineData(
    "[Module] [Registers<Hidden>] public partial struct M; [Component] file struct Hidden : IComponent { public int X; }",
    "Hidden", "Hidden")]
  [InlineData("[Module] [Registers<Value<Hidden>>] public partial struct M; file struct Hidden { public int X; }",
    "Registers<Value<Hidden>>", "Value<Hidden>")]
  [InlineData(
    "[Module] [Registers<Value<Value<Hidden>>>] public partial struct M; file struct Hidden { public int X; }",
    "Registers<Value<Value<Hidden>>>", "Value<Value<Hidden>>")]
  [InlineData("[Module] [Registers<Label<Hidden[]>>] public partial struct M; file struct Hidden { public int X; }",
    "Registers<Label<Hidden[]>>", "Label<Hidden[]>")]
  [InlineData(
    "[Module] [RegistersResource<Hidden>(\"hidden\")] public partial struct M; file struct Hidden { public int X; }",
    "RegistersResource<Hidden>(\"hidden\")", "Hidden")]
  [InlineData(
    "[Module] [RegistersResource<Value<Hidden>>(\"hidden\")] public partial struct M; file struct Hidden { public int X; }",
    "RegistersResource<Value<Hidden>>(\"hidden\")", "Value<Hidden>")]
  [InlineData(
    "[Module] [Registers<Value<M.Hidden>>] public partial struct M { private struct Hidden { public int X; } }",
    "Registers<Value<M.Hidden>>", "Value<Hidden>")]
  public async Task Type_that_the_module_cannot_name_is_reported_once_and_left_out(string source, string locationText,
    string name) {
    var token = TestContext.Current.CancellationToken;
    var compilation = GeneratorHarness.Compile(PREAMBLE + """
    [Component] public struct Value<T> : IComponent where T : unmanaged { public T Data; }
    [Tag] public struct Label<T> : IComponent;

    """ + source);
    Assert.Empty(GeneratorHarness.Errors(compilation));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(GeneratorHarness.Errors(output));
    var text = Assert.Single(result.GeneratedTrees).ToString();
    Assert.Contains("global::Position", text, StringComparison.Ordinal);
    Assert.DoesNotContain("Hidden", text, StringComparison.Ordinal);
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation, token));
    Assert.Equal("ROXY0006", diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    Assert.Equal(locationText,
      (await diagnostic.Location.SourceTree!.GetTextAsync(token)).ToString(diagnostic.Location.SourceSpan));
    Assert.Contains("'" + name + "'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
  }

  [Fact]
  public async Task File_local_component_is_only_an_error_when_a_module_must_register_it() {
    var compilation = GeneratorHarness.Compile(PREAMBLE +
                                               "[Component] file struct Hidden : IComponent { public int X; }");
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task Every_extra_module_is_reported() {
    var compilation = GeneratorHarness.Compile(PREAMBLE +
                                               "[Module] public partial struct A; [Module] public partial struct B; [Module] public partial struct C;");
    var token = TestContext.Current.CancellationToken;
    var diagnostics = await GeneratorHarness.AnalyzeAsync(compilation, token);
    Assert.Equal(["B", "C"], diagnostics
      .Where(static candidate => string.Equals(candidate.Id, "ROXY0202", StringComparison.Ordinal))
      .Select(candidate => candidate.Location.SourceTree!.GetText(token).ToString(candidate.Location.SourceSpan))
      .Order(StringComparer.Ordinal), StringComparer.Ordinal);
  }

  [Fact]
  public async Task Runtime_absent_from_the_compilation_reports_nothing() {
    var compilation = GeneratorHarness.Compile("public struct A { public string? Name; }");
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
  }

  [Fact]
  public void Invalid_components_are_left_out_of_the_module() {
    var compilation = GeneratorHarness.Compile(PREAMBLE +
                                               "[Module] public partial struct M; [Tag] public struct Bad : IComponent { public int X; }");
    var (_, result) = GeneratorHarness.RunGenerator(compilation);
    var text = Assert.Single(result.GeneratedTrees).ToString();
    Assert.Contains("global::Position", text, StringComparison.Ordinal);
    Assert.Contains("global::Player", text, StringComparison.Ordinal);
    Assert.DoesNotContain("Bad", text, StringComparison.Ordinal);
  }

  [Fact]
  public void Invalid_or_duplicate_modules_generate_nothing() {
    foreach (var source in new[] {
               "[Module] public struct M;", "[Module] public partial struct M; [Module] public partial struct N;"
             }) {
      var (_, result) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(PREAMBLE + source));
      Assert.Empty(result.GeneratedTrees);
    }
  }
}
