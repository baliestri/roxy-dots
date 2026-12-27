// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;

namespace Roxy.Entities.Tests.Queries;

/// <summary>Exercises the access a query declares to components of entities other than those it selects.</summary>
public sealed class LookupTests {
  private const int MANY = 1025;

  [Fact]
  public void A_lookup_finds_the_component_of_an_entity_in_any_chunk_or_archetype() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var source = Source(world);
    var same = world.Create();
    world.Add(same, new Position(Vector3.Zero));
    world.Add(same, new Health(1));
    var other = world.Create();
    world.Add(other, new Health(2));
    world.Add<Player>(other);
    var many = new Entity[MANY * 2];
    for (var index = 0; index < many.Length; index++) {
      many[index] = world.Create();
      world.Add(many[index], new Health(index));
    }

    var query = world.Query().Read<Position>().All<Health>().ReadLookup<Health>().Prepare();
    world.Add(source, new Health(3));
    using var scope = query.Read();
    foreach (var chunk in scope) {
      var health = chunk.ReadLookup<Health>();
      Assert.Equal(1, health.Find(same).Value.Value);
      Assert.Equal(2, health.Find(other).Value.Value);
      Assert.Equal(3, health.Find(source).Value.Value);
      for (var index = 0; index < many.Length; index++) Assert.Equal(index, health.Find(many[index]).Value.Value);
    }
  }

  [Fact]
  public void A_lookup_writes_the_component_of_an_entity_in_any_chunk_or_archetype() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var source = Source(world);
    world.Add(source, new Health(0));
    var other = world.Create();
    world.Add(other, new Health(0));
    world.Add<Player>(other);
    var many = new Entity[MANY * 2];
    for (var index = 0; index < many.Length; index++) {
      many[index] = world.Create();
      world.Add(many[index], new Health(0));
    }

    var query = world.Query().Read<Position>().WriteLookup<Health>().Prepare();
    using (var scope = query.Write()) {
      foreach (var chunk in scope) {
        var health = chunk.WriteLookup<Health>();
        health.Find(source).Value.Value = -1;
        health.Find(other).Value.Value = -2;
        for (var index = 0; index < many.Length; index++) health.Find(many[index]).Value.Value = index;
      }
    }

    using var read = world.Read();
    Assert.Equal(-1, read.Get<Health>(source).Value);
    Assert.Equal(-2, read.Get<Health>(other).Value);
    for (var index = 0; index < many.Length; index++) Assert.Equal(index, read.Get<Health>(many[index]).Value);
  }

  [Fact]
  public void A_target_that_cannot_be_reached_has_no_value() {
    using var world = CreateEnableableRuntime().CreateWorld();
    using var foreign = CreateEnableableRuntime().CreateWorld();
    Source(world);
    var bare = world.Create();
    var destroyed = world.Create();
    world.Add(destroyed, new Stunned(1));
    world.Destroy(destroyed);
    var recycled = world.Create();
    world.Add(recycled, new Stunned(2));
    var stranger = foreign.Create();
    foreign.Add(stranger, new Stunned(3));
    var disabled = world.Create();
    world.Add(disabled, new Stunned(4));
    using (var write = world.Write()) {
      write.SetEnabled<Stunned>(disabled, false);
    }

    Assert.Equal(destroyed.Index, recycled.Index);
    var reading = world.Query().Read<Position>().ReadLookup<Stunned>().Prepare();
    var writing = world.Query().Read<Position>().WriteLookup<Stunned>().Prepare();
    foreach (var target in (Entity[])[bare, destroyed, stranger, disabled, default]) {
      using (var scope = reading.Read()) {
        foreach (var chunk in scope) {
          Assert.False(chunk.ReadLookup<Stunned>().Has(target));
          Assert.False(chunk.ReadLookup<Stunned>().Find(target).HasValue);
        }
      }

      using (var scope = writing.Write()) {
        foreach (var chunk in scope) {
          Assert.False(chunk.WriteLookup<Stunned>().Has(target));
          Assert.False(chunk.WriteLookup<Stunned>().Find(target).HasValue);
        }
      }
    }

    using (var scope = reading.Read()) {
      foreach (var chunk in scope) {
        Assert.True(chunk.ReadLookup<Stunned>().Has(recycled));
        Assert.Equal(2, chunk.ReadLookup<Stunned>().Find(recycled).Value.Seconds);
      }
    }
  }

  [Fact]
  public void A_tag_can_be_looked_up_but_has_no_value_to_find() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var source = Source(world);
    var player = world.Create();
    world.Add<Player>(player);
    var hidden = world.Create();
    world.Add<Visible>(hidden);
    using (var write = world.Write()) {
      write.SetEnabled<Visible>(hidden, false);
    }

    var query = world.Query().Read<Position>().ReadLookup<Player>().ReadLookup<Visible>().Prepare();
    using (var scope = query.Read()) {
      foreach (var chunk in scope) {
        Assert.True(chunk.ReadLookup<Player>().Has(player));
        Assert.False(chunk.ReadLookup<Player>().Has(source));
        Assert.False(chunk.ReadLookup<Visible>().Has(hidden));
      }
    }

    foreach (var target in (Entity[])[player, source, default])
      Assert.Throws<InvalidOperationException>(() =>
      {
        using var scope = query.Read();
        foreach (var chunk in scope) _ = chunk.ReadLookup<Player>().Find(target);
      });
    Assert.Throws<InvalidOperationException>(() => world.Query().WriteLookup<Player>());
  }

  [Fact]
  public void Rows_that_write_one_target_accumulate() {
    using var world = CreateEnableableRuntime().CreateWorld();
    for (var index = 0; index < MANY; index++) Source(world);
    var target = world.Create();
    world.Add(target, new Health(0));
    var query = world.Query().Read<Position>().WriteLookup<Health>().Prepare();
    using (var scope = query.Write()) {
      foreach (var chunk in scope) {
        var health = chunk.WriteLookup<Health>();
        for (var row = 0; row < chunk.Count; row++) health.Find(target).Value.Value++;
        // The lookup that writes also authorizes one that reads.
        Assert.True(chunk.ReadLookup<Health>().Find(target).Value.Value >= chunk.Count);
      }
    }

    using var read = world.Read();
    Assert.Equal(MANY, read.Get<Health>(target).Value);
  }

  [Fact]
  public void Only_finding_a_component_for_writing_counts_as_its_change() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var source = Source(world);
    var target = world.Create();
    world.Add(target, new Health(1));
    var writing = world.Query().Read<Position>().WriteLookup<Health>().Prepare();
    var changed = world.Query().Read<Health>().Changed<Health>().Prepare();
    Assert.Equal(1, Chunks(changed));
    Assert.Equal(0, Chunks(changed));
    using (var scope = writing.Write()) {
      foreach (var chunk in scope) {
        Assert.True(chunk.WriteLookup<Health>().Has(target));
        Assert.False(chunk.WriteLookup<Health>().Find(source).HasValue);
        Assert.True(chunk.ReadLookup<Health>().Find(target).HasValue);
      }
    }

    Assert.Equal(0, Chunks(changed));
    using (var scope = writing.Write()) {
      foreach (var chunk in scope) Assert.True(chunk.WriteLookup<Health>().Find(target).HasValue);
    }

    Assert.Equal(1, Chunks(changed));
  }

  [Fact]
  public void Combinations_whose_result_depends_on_the_order_of_the_rows_are_refused() {
    using var world = CreateEnableableRuntime().CreateWorld();
    Assert.Throws<ArgumentException>(() => world.Query().Read<Health>().WriteLookup<Health>().Prepare());
    Assert.Throws<ArgumentException>(() => world.Query().Write<Health>().WriteLookup<Health>().Prepare());
    Assert.Throws<ArgumentException>(() => world.Query().OptionalRead<Health>().WriteLookup<Health>().Prepare());
    Assert.Throws<ArgumentException>(() => world.Query().OptionalWrite<Health>().WriteLookup<Health>().Prepare());
    Assert.Throws<ArgumentException>(() => world.Query().Changed<Health>().WriteLookup<Health>().Prepare());
    Assert.Throws<ArgumentException>(() => world.Query().ReadLookup<Health>().WriteLookup<Health>().Prepare());
    Assert.Throws<ArgumentException>(() => world.Query().Write<Health>().ReadLookup<Health>().Prepare());
    Assert.Throws<ArgumentException>(() => world.Query().ReadLookup<Health>().OptionalWrite<Health>().Prepare());
  }

  [Fact]
  public void Combinations_that_only_read_or_only_select_are_allowed() {
    using var world = CreateEnableableRuntime().CreateWorld();
    world.Query().Read<Health>().ReadLookup<Health>().Prepare();
    world.Query().OptionalRead<Health>().ReadLookup<Health>().Prepare();
    world.Query().Changed<Health>().ReadLookup<Health>().Prepare();
    world.Query().ReadLookup<Health>().ReadLookup<Health>().Prepare();
    world.Query().All<Health>().WriteLookup<Health>().Prepare();
    world.Query().Any<Health>().WriteLookup<Health>().Prepare();
    world.Query().None<Health>().WriteLookup<Health>().WriteLookup<Health>().Prepare();
  }

  [Fact]
  public void A_lookup_must_be_declared_and_grants_only_what_was_declared() {
    using var world = CreateEnableableRuntime().CreateWorld();
    Source(world);
    var query = world.Query().Write<Position>().ReadLookup<Health>().Prepare();
    var twin = world.Query().Write<Position>().ReadLookup<Health>().Prepare();
    Assert.Throws<InvalidOperationException>(() => query.Lookup<Position>());
    Assert.Throws<InvalidOperationException>(() => query.Column<Health>());
    AssertRefused(query, static (chunk, _) => chunk.ReadLookup<Position>());
    AssertRefused(query, static (chunk, _) => chunk.WriteLookup<Health>());
    AssertRefused(query, static (chunk, owner) => chunk.WriteLookup(owner.Lookup<Health>()));
    AssertRefused(query, (chunk, _) => chunk.ReadLookup(twin.Lookup<Health>()));
    AssertRefused(query, static (chunk, _) => chunk.ReadLookup(default(QueryLookup<Health>)));
    var writing = world.Query().Read<Position>().WriteLookup<Health>().Prepare();
    Assert.Throws<InvalidOperationException>(() => writing.Read());
    // Every refusal released its access.
    world.Destroy(world.Create());
  }

  [Fact]
  public void A_lookup_does_not_outlive_the_access_it_came_from() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var source = Source(world);
    world.Add(source, new Health(1));
    var reading = world.Query().Read<Position>().ReadLookup<Health>().Prepare();
    var writing = world.Query().Read<Position>().WriteLookup<Health>().Prepare();
    AssertEnded(static (lookup, target) => lookup.Has(target), static (lookup, target) => lookup.Has(target));
    AssertEnded(static (lookup, target) => lookup.Find(target).HasValue,
      static (lookup, target) => lookup.Find(target).HasValue);
    Assert.Throws<InvalidOperationException>(() => default(ReadLookup<Health>).Has(source));
    Assert.Throws<InvalidOperationException>(() => default(WriteLookup<Health>).Find(source).HasValue);
    return;

    void AssertEnded(ReadQuestion read, WriteQuestion write) {
      Assert.Throws<InvalidOperationException>(() =>
      {
        var kept = default(ReadLookup<Health>);
        using (var scope = reading.Read()) {
          foreach (var chunk in scope) kept = chunk.ReadLookup<Health>();
        }

        return read(kept, source);
      });
      Assert.Throws<InvalidOperationException>(() =>
      {
        var kept = default(WriteLookup<Health>);
        using (var scope = writing.Write()) {
          foreach (var chunk in scope) kept = chunk.WriteLookup<Health>();
        }

        return write(kept, source);
      });
    }
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "Disposing the World early is the scenario; the using still cleans up if the test fails before.")]
  public void Finding_a_tag_reports_a_disposed_World_first() {
    using var world = CreateEnableableRuntime().CreateWorld();
    Source(world);
    var query = world.Query().Read<Position>().ReadLookup<Player>().Prepare();
    Assert.Throws<ObjectDisposedException>(() =>
    {
      var kept = default(ReadLookup<Player>);
      using (var scope = query.Read()) {
        foreach (var chunk in scope) kept = chunk.ReadLookup<Player>();
      }

      world.Dispose();
      _ = kept.Find(default);
    });
  }

  [Fact]
  public void Finding_through_handles_allocates_nothing() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var targets = new Entity[MANY];
    for (var index = 0; index < MANY; index++) {
      targets[index] = Source(world);
      world.Add(targets[index], new Health(1));
      world.Add(targets[index], new Stunned(1));
    }

    var query = world.Query().Read<Position>().WriteLookup<Health>().ReadLookup<Stunned>().Prepare();
    var health = query.Lookup<Health>();
    var stunned = query.Lookup<Stunned>();
    for (var iteration = 0; iteration < 128; iteration++) Traverse(query, health, stunned, targets);
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 256; iteration++) Traverse(query, health, stunned, targets);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    using var read = world.Read();
    Assert.Equal(385, read.Get<Health>(targets[0]).Value);
  }

  private static void Traverse(PreparedQuery query, QueryLookup<Health> health, QueryLookup<Stunned> stunned,
    Entity[] targets) {
    var next = 0;
    using var scope = query.Write();
    foreach (var chunk in scope) {
      var writes = chunk.WriteLookup(health);
      var reads = chunk.ReadLookup(stunned);
      for (var row = 0; row < chunk.Count; row++) {
        var target = targets[next++];
        writes.Find(target).Value.Value += reads.Has(target) ? (int)reads.Find(target).Value.Seconds : 0;
      }
    }
  }

  private static Entity Source(World world) {
    var source = world.Create();
    world.Add(source, new Position(Vector3.Zero));
    return source;
  }

  private static int Chunks(PreparedQuery query) {
    var chunks = 0;
    using var scope = query.Read();
    foreach (var _ in scope) chunks++;
    return chunks;
  }

  private static void AssertRefused(PreparedQuery query, ChunkAction action)
    => Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = query.Write();
      foreach (var chunk in scope) action(chunk, query);
    });

  private delegate bool ReadQuestion(ReadLookup<Health> lookup, Entity target);

  private delegate bool WriteQuestion(WriteLookup<Health> lookup, Entity target);

  private delegate void ChunkAction(QueryWriteChunk chunk, PreparedQuery query);
}
