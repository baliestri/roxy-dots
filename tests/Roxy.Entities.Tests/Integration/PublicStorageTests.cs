// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;

namespace Roxy.Entities.Tests.Integration;

public sealed class PublicStorageTests {
  [Fact]
  public void Consumer_can_build_mutate_and_read_a_world_without_codegen() {
    var runtime = new RuntimeBuilder()
      .RegisterComponent<Position>(nameof(Position))
      .RegisterComponent<Health>(nameof(Health))
      .RegisterTag<Player>(nameof(Player))
      .Build();
    using var world = runtime.CreateWorld();
    var entity = world.Create();
    world.Add<Position>(entity);
    world.Add<Health>(entity);
    world.Add<Player>(entity);
    using (var write = world.Write()) {
      write.Get<Position>(entity).Value = new Vector3(1, 2, 3);
      var health = new Health { Value = 42 };
      write.Set(entity, in health);
    }

    world.Remove<Player>(entity);
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(1, 2, 3), read.Get<Position>(entity).Value);
      Assert.Equal(42, read.Get<Health>(entity).Value);
      Assert.False(read.Has<Player>(entity));
    }

    world.Destroy(entity);
    Assert.False(world.Exists(entity));
    Assert.Equal(0L, world.GetStatistics().ActivePayloadBytes);
  }

  [Component]
  private struct Position : IComponent {
    public Vector3 Value;
  }

  [Component]
  private struct Health : IComponent {
    public int Value;
  }

  [Tag]
  private readonly struct Player : IComponent;
}
