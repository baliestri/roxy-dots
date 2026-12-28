// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Microsoft.CodeAnalysis.CSharp;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>
///   Generated code is compiled with the language version of the consumer, which is C# 12 by default in a net8.0
///   project. Newer syntax in a template would break those projects only, so it has to fail here.
/// </summary>
public sealed class LanguageVersionTests {
  private const string SOURCE = """
    using Roxy.Entities;
    using Roxy.Entities.Serialization;

    namespace Game
    {
      [Module]
      [RegistersResource<Leader>("leader")]
      [DropsComponent("Game.Mana")]
      [DropsResource("weather")]
      public partial struct GameModule;
      [System.Runtime.CompilerServices.InlineArray(4)] public struct Slots { private Entity _first; }
      public record struct Leader(Entity Handle);
      [Component] public struct Squad : IComponent { public Slots Members; private Entity? _leader; }
      [Component] public struct Position : IComponent { public float X; }
      [FormerName("Game.PositionV1", WithoutHash = true)] public struct PositionV1 : IMigratesTo<Position> { public short X; public Position Migrate() => new() { X = X }; }
      [Component] [FormerName("Game.Speed")] public struct Velocity : IComponent { public float X; }
      [Component] public struct Shield : IEnableableComponent { public int Value; }
      [Tag] public struct Player : IComponent;
      public struct Step { public float Value; }
      public struct Gravity { public float Value; }

      [System]
      public readonly partial struct Move : ISystem
      {
        public void Execute(ref Position position, in Velocity velocity, [Input] in Step step) { }
      }

      [System]
      [RunAfter<Track>]
      [WithAll<Player>]
      [WithNone<Velocity>]
      public readonly partial struct Count : ISystem
      {
        public void Execute(Entity entity, in Position position, [Resource] ref Gravity gravity) { }
      }

      [System]
      [Parallel]
      [WithChanged<Position>]
      public readonly partial struct Track : ISystem
      {
        public void Execute(ref Position position, OptionalWrite<Shield> shield, [Resource] in Gravity gravity,
          CommandBuffer commands) { }
      }

      [System]
      [Parallel]
      public readonly partial struct Follow : ISystem
      {
        public void Execute(ref Velocity velocity, in Squad squad, ReadLookup<Position> positions,
          ReadLookup<Player> players) { }
      }

      [System]
      public readonly partial struct Push : ISystem
      {
        public void Execute(in Squad squad, WriteLookup<Position> positions) { }
      }

      [BufferElement(InlineCapacity = 8)] public struct Item : IBufferElement { public int Id; public Entity Origin; }

      [System]
      [Parallel]
      public readonly partial struct Loot : ISystem
      {
        public void Execute(WriteBuffer<Item> items, in Squad squad, OptionalRead<Shield> shield) { }
      }

      [System]
      public readonly partial struct Trade : ISystem
      {
        public void Execute(ReadBuffer<Item> items, ReadBufferLookup<Item> others) { }
      }

      [System]
      public readonly partial struct Give : ISystem
      {
        public void Execute(in Squad squad, WriteBufferLookup<Item> items) { }
      }

      [Component] public record struct Mass(float Value) : IComponent;

      public partial record struct Physics
      {
        [System]
        public readonly partial record struct Fall(float Scale) : ISystem
        {
          public void Execute(ref Mass mass) => mass.Value *= Scale;
        }
      }
    }
    """;

  [Fact]
  public void Generated_code_compiles_as_CSharp_12() {
    var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp12);

    var (output, result) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(parseOptions, SOURCE), parseOptions);

    Assert.Equal(10, result.GeneratedTrees.Length);
    Assert.Empty(result.Diagnostics);
    Assert.Empty(GeneratorHarness.Errors(output));
  }
}
