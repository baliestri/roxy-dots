// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Cleanup;

[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Every delegate runs before the method that creates it returns and disposes what it captures.")]
public sealed class CleanupAccessTests {
  [Fact]
  public void Scopes_reach_the_cleanup_components_that_are_left() {
    using var world = CreateCleanupRuntime().CreateWorld();
    var entity = CreateDestroyed(world);

    using (var write = world.Write()) {
      write.Get<Body>(entity).Handle++;
      write.Set(entity, new Sound(10));
      write.GetBuffer<Voice>(entity).Add(new Voice(5));
    }

    using var read = world.Read();
    Assert.Equal(new Body(8), read.Get<Body>(entity));
    Assert.Equal(new Sound(10), read.Get<Sound>(entity));
    Assert.Equal([.. Voices(4), new Voice(5)], read.GetBuffer<Voice>(entity).AsReadOnlySpan());
  }

  [Fact]
  public void Scopes_find_nothing_else_as_if_the_entity_were_dead() {
    using var world = CreateCleanupRuntime().CreateWorld();
    var entity = CreateDestroyed(world);
    world.Remove<Sound>(entity);

    AssertDead(world, scope => scope.Get<Health>(entity));
    AssertDead(world, scope => scope.Get<Sound>(entity));
    AssertDead(world, scope => scope.Set(entity, new Health(1)));
    AssertDead(world, scope => scope.GetBuffer<Item>(entity));
    AssertDead(world, scope => scope.IsEnabled<EnableableComponents.Stunned>(entity));
    AssertDead(world, scope => scope.SetEnabled<EnableableComponents.Stunned>(entity, false));
    using (var read = world.Read()) {
      Assert.False(read.Has<Health>(entity));
      Assert.False(read.Has<Sound>(entity));
      Assert.True(read.Has<Body>(entity));
    }

    world.Remove<Body>(entity);
    world.Remove<Voice>(entity);
    AssertDead(world, scope => scope.Has<Body>(entity));
  }

  [Fact]
  public void Lookups_find_only_the_cleanup_components_that_are_left() {
    using var world = CreateCleanupRuntime().CreateWorld();
    var entity = CreateDestroyed(world);
    var seeker = world.Create();
    world.Add<Player>(seeker);
    var query = world.Query().All<Player>().ReadLookup<Health>().ReadLookup<AwaitingCleanup>().ReadLookup<Voice>()
      .WriteLookup<Body>().Prepare();

    using (var scope = query.Write()) {
      foreach (var chunk in scope) {
        Assert.False(chunk.ReadLookup<Health>().Has(entity));
        Assert.False(chunk.ReadLookup<Health>().Find(entity).HasValue);
        Assert.True(chunk.ReadLookup<AwaitingCleanup>().Has(entity));
        Assert.False(chunk.ReadLookup<AwaitingCleanup>().Has(seeker));
        Assert.True(chunk.ReadBufferLookup<Voice>().TryFind(entity, out var voices));
        Assert.Equal(4, voices.Length);
        chunk.WriteLookup<Body>().Find(entity).Value.Handle = 70;
      }
    }

    using var read = world.Read();
    Assert.Equal(new Body(70), read.Get<Body>(entity));
  }

  private static Entity CreateDestroyed(World world) {
    var entity = world.Create();
    world.Add(entity, new Body(7));
    world.Add(entity, new Sound(9));
    world.Add(entity, new Health(3));
    world.Add<EnableableComponents.Stunned>(entity);
    world.AddBuffer(entity, Items(3));
    world.AddBuffer(entity, Voices(4));
    world.Destroy(entity);
    return entity;
  }

  private static void AssertDead(World world, ScopeOperation operation)
    => Assert.Equal("Entity is not alive.", Assert.Throws<InvalidOperationException>(() =>
    {
      using var write = world.Write();
      operation(write);
    }).Message);

  private delegate void ScopeOperation(WriteScope scope);
}
