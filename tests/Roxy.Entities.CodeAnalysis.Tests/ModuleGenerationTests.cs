// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

public sealed class ModuleGenerationTests {
  private const string USINGS = "using Roxy.Entities;";

  [Fact]
  public void Generated_module_registers_local_components_tags_and_listed_closures() {
    var runtime = new RuntimeBuilder().AddModule<TestModule>().Build();
    Assert.Equal(10, runtime.Components.Count);
    // A type that can be disabled is registered like any other component or tag.
    Assert.True(runtime.Components.Contains<Stunned>());
    Assert.True(runtime.Components.Contains<Visible>());
    Assert.True(runtime.Components.Contains<Position>());
    Assert.True(runtime.Components.Contains<Velocity>());
    Assert.True(runtime.Components.Contains<Health>());
    Assert.True(runtime.Components.Contains<Player>());
    Assert.True(runtime.Components.Contains<Frozen>());
    Assert.True(runtime.Components.Contains<Value<int>>());
    Assert.False(runtime.Components.Contains<Value<float>>());
    using var world = runtime.CreateWorld();
    var entity = world.Create();
    world.Add<Player>(entity);
    world.Add(entity, new Value<int>(7));
    world.Add(entity, new Position(new Vector3(1, 2, 3)));
    world.Add(entity, new Velocity(new Vector3(4, 5, 6)));
    world.Add(entity, new Health(3));
    using (var write = world.Write()) {
      write.Get<Health>(entity).Value += 5;
    }

    using var read = world.Read();
    Assert.True(read.Has<Player>(entity));
    Assert.False(read.Has<Frozen>(entity));
    Assert.Equal(7, read.Get<Value<int>>(entity).Data);
    Assert.Equal(new Vector3(1, 2, 3), read.Get<Position>(entity).Value);
    Assert.Equal(new Vector3(4, 5, 6), read.Get<Velocity>(entity).Value);
    Assert.Equal(8, read.Get<Health>(entity).Value);
  }

  [Fact]
  public void Display_names_are_qualified_type_names() {
    var builder = new RuntimeBuilder().AddModule<TestModule>();
    // The same name is an equivalent, idempotent registration; any other name conflicts.
    builder.RegisterComponent<Position>("Roxy.Entities.CodeAnalysis.Tests.Fixtures.GeneratedComponents.Position");
    builder.RegisterComponent<Value<int>>("Roxy.Entities.CodeAnalysis.Tests.Fixtures.GeneratedComponents.Value<int>");
    builder.RegisterTag<Player>("Roxy.Entities.CodeAnalysis.Tests.Fixtures.GeneratedComponents.Player");
    Assert.Throws<InvalidOperationException>(() => builder.RegisterComponent<Health>("Health"));
    Assert.Equal(10, builder.Build().Components.Count);
  }

  [Fact]
  public void Generated_text_is_sorted_and_compiles_without_errors() {
    var compilation = GeneratorHarness.Compile("""
      namespace Game;
      [Roxy.Entities.Module] [Roxy.Entities.Registers<Wrapper<long>>] public partial struct GameModule;
      [Roxy.Entities.Component] public struct Zeta : Roxy.Entities.IComponent { public int X; }
      [Roxy.Entities.Tag] public struct Alpha : Roxy.Entities.IComponent;
      [Roxy.Entities.Component] public struct Wrapper<T> : Roxy.Entities.IComponent where T : unmanaged { public T Data; }
      """);
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(GeneratorHarness.Errors(output));
    var tree = Assert.Single(result.GeneratedTrees);
    Assert.EndsWith("Game.GameModule.Module.g.cs", tree.FilePath, StringComparison.Ordinal);
    var text = tree.ToString();
    // Components carry the hash of their fields for snapshots; a tag has no bytes to describe.
    var alpha = text.IndexOf("RegisterTag<global::Game.Alpha>(\"Game.Alpha\");", StringComparison.Ordinal);
    var wrapper = text.IndexOf("RegisterComponent<global::Game.Wrapper<long>>(\"Game.Wrapper<long>\", 0x",
      StringComparison.Ordinal);
    var zeta = text.IndexOf("RegisterComponent<global::Game.Zeta>(\"Game.Zeta\", 0x", StringComparison.Ordinal);
    Assert.True(alpha >= 0 && alpha < wrapper && wrapper < zeta, text);
    Assert.DoesNotContain("\r", text, StringComparison.Ordinal);
  }

  [Fact]
  public void Module_in_the_global_namespace_is_supported() {
    var compilation = GeneratorHarness.Compile(
      USINGS + "[Module] public partial struct M; [Component] public struct A : IComponent { public int X; }");
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(GeneratorHarness.Errors(output));
    Assert.EndsWith("M.Module.g.cs", Assert.Single(result.GeneratedTrees).FilePath, StringComparison.Ordinal);
  }

  [Fact]
  public void Assembly_without_a_module_generates_nothing() {
    var compilation = GeneratorHarness.Compile(
      USINGS + "[Component] public struct A : IComponent { public int X; }");
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(result.GeneratedTrees);
    Assert.Empty(GeneratorHarness.Errors(output));
  }
}
