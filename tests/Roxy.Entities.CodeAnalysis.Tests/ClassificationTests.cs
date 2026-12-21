// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Classification;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises the pure classification shared by the generator and the analyzers.</summary>
public sealed class ClassificationTests {
  private const string USINGS = "using Roxy.Entities;";

  [Theory]
  [InlineData("[Component] public struct A { public int X; }", "ROXY0001")]
  [InlineData("public struct A : IComponent { public int X; }", "ROXY0002")]
  [InlineData("[Component][Tag] public struct A : IComponent;", "ROXY0003")]
  [InlineData("[Component] public struct A : IComponent { public string? Name; }", "ROXY0004")]
  [InlineData("[Tag] public struct A : IComponent { public int X; }", "ROXY0005")]
  [InlineData("[Tag] public struct A : IComponent { public int X { get; set; } }", "ROXY0005")]
  public void Invalid_component_yields_one_violation_at_the_type_and_no_model(string source, string id) {
    var classification = ComponentClassifier.Classify(Type(source, "A"));
    Assert.Null(classification.Model);
    Assert.False(classification.IsInaccessible);
    var violation = Assert.Single(classification.Violations);
    Assert.Equal(id, violation.Id);
    Assert.Equal("A", violation.Subject);
    Assert.Equal("A", violation.Location.SourceTree!.GetText(TestContext.Current.CancellationToken)
      .ToString(violation.Location.SourceSpan));
  }

  [Theory]
  [InlineData("[Component] public struct A : IComponent { public int X; }", false)]
  [InlineData("[Tag] public struct A : IComponent;", true)]
  [InlineData("[Tag] public struct A : IComponent { public static int Shared; }", true)]
  [InlineData("[Component] internal struct A : IComponent { public unsafe int* Pointer; }", false)]
  public void Valid_component_yields_a_model_without_violations(string source, bool isTag) {
    var classification = ComponentClassifier.Classify(Type(source, "A"));
    Assert.Empty(classification.Violations);
    Assert.False(classification.IsInaccessible);
    Assert.Equal("global::A", classification.Model!.TypeName);
    Assert.Equal("A", classification.Model.DisplayName);
    Assert.Equal(isTag, classification.Model.IsTag);
  }

  [Fact]
  public void Unrelated_struct_is_ignored() {
    var classification = ComponentClassifier.Classify(Type("public struct A { public int X; }", "A"));
    Assert.Null(classification.Model);
    Assert.Empty(classification.Violations);
    Assert.False(classification.IsInaccessible);
  }

  [Theory]
  [InlineData("public partial class Outer { [Component] private struct A : IComponent { public int X; } }")]
  [InlineData("public partial class Outer { [Component] protected struct A : IComponent { public int X; } }")]
  [InlineData("internal static class Outer { private static class Inner { [Tag] internal struct A : IComponent; } }")]
  public void Component_that_generated_code_cannot_name_is_flagged_as_inaccessible(string source) {
    var compilation = GeneratorHarness.Compile(USINGS + source);
    var type = Assert.Single(compilation
      .GetSymbolsWithName("A", SymbolFilter.Type, TestContext.Current.CancellationToken).OfType<INamedTypeSymbol>());
    var classification = ComponentClassifier.Classify(type);
    Assert.Null(classification.Model);
    Assert.Empty(classification.Violations);
    Assert.True(classification.IsInaccessible);
  }

  [Fact]
  public void Closed_generic_component_is_named_with_its_arguments() {
    var compilation = GeneratorHarness.Compile(USINGS + """
    namespace Game {
      [Component] public struct Value<T> : IComponent where T : unmanaged { public T Data; }
      public struct Holder { public Value<int> Field; }
    }
    """);
    var holder = compilation.GetTypeByMetadataName("Game.Holder")!;
    var closed = (INamedTypeSymbol)((IFieldSymbol)holder.GetMembers("Field").Single()).Type;
    var model = ComponentClassifier.Classify(closed).Model!;
    Assert.Equal("global::Game.Value<int>", model.TypeName);
    Assert.Equal("Game.Value<int>", model.DisplayName);
    Assert.False(model.IsTag);
  }

  [Theory]
  [InlineData("[Module] public struct M;", "ROXY0201")]
  [InlineData("[Module] public partial struct M<T>;", "ROXY0201")]
  [InlineData("[Registers<P>] public partial struct M;", "ROXY0203")]
  public void Invalid_module_yields_one_violation_and_no_model(string source, string id) {
    var compilation = GeneratorHarness.Compile(
      USINGS + "[Component] public struct P : IComponent { public int X; }" + source);
    var type = Assert.Single(compilation
      .GetSymbolsWithName("M", SymbolFilter.Type, TestContext.Current.CancellationToken).OfType<INamedTypeSymbol>());
    var classification = ModuleClassifier.Classify(type, TestContext.Current.CancellationToken);
    Assert.Null(classification.Model);
    var violation = Assert.Single(classification.Violations);
    Assert.Equal(id, violation.Id);
    Assert.Equal("M", violation.Subject);
  }

  [Fact]
  public void Nested_module_is_rejected_and_valid_module_lists_only_valid_registrations() {
    var compilation = GeneratorHarness.Compile(USINGS + """
    namespace Game {
      [Component] public struct P : IComponent { public int X; }
      [Tag] public struct Bad : IComponent { public int X; }
      [Module] [Registers<P>] [Registers<Bad>] public partial struct M;
      public partial class Outer { [Module] public partial struct Nested; }
    }
    """);
    var token = TestContext.Current.CancellationToken;
    var module = ModuleClassifier.Classify(compilation.GetTypeByMetadataName("Game.M")!, token);
    Assert.Empty(module.Violations);
    Assert.Equal("Game", module.Model!.Namespace);
    Assert.Equal("M", module.Model.Name);
    Assert.Equal("Game.M", module.Model.HintName);
    Assert.Equal("global::Game.P", Assert.Single(module.Model.Listed).TypeName);
    var nested = ModuleClassifier.Classify(compilation.GetTypeByMetadataName("Game.Outer+Nested")!, token);
    Assert.Null(nested.Model);
    Assert.Equal("ROXY0201", Assert.Single(nested.Violations).Id);
  }

  private static INamedTypeSymbol Type(string source, string name)
    => GeneratorHarness.Compile(USINGS + source).GetTypeByMetadataName(name)!;
}
