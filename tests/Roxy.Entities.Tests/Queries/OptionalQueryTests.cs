// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.CompilerServices;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Queries;

/// <summary>Exercises component access a query declares without requiring the component.</summary>
public sealed class OptionalQueryTests {
  [Fact]
  public void Optional_access_selects_archetypes_with_and_without_the_component() {
    using var world = CreateRuntime().CreateWorld();
    var plain = world.Create();
    world.Add(plain, new Health(1));
    var placed = world.Create();
    world.Add(placed, new Health(1));
    world.Add(placed, new Position(new Vector3(5, 0, 0)));
    var query = world.Query().Write<Health>().OptionalRead<Position>().Prepare();
    var seen = 0;
    using (var scope = query.Write()) {
      foreach (var chunk in scope) {
        seen += chunk.Count;
        var health = chunk.Write<Health>();
        if (chunk.TryRead<Position>(out var positions)) {
          Assert.True(chunk.Has<Position>());
          Assert.Equal(chunk.Count, positions.Length);
          health[0].Value += (int)positions[0].Value.X;
          Assert.Equal(5, chunk.Read<Position>()[0].Value.X);
        }
        else {
          Assert.False(chunk.Has<Position>());
          Assert.True(positions.IsEmpty);
        }
      }
    }

    Assert.Equal(2, seen);
    using var read = world.Read();
    Assert.Equal(1, read.Get<Health>(plain).Value);
    Assert.Equal(6, read.Get<Health>(placed).Value);
  }

  [Fact]
  public void Optional_write_borrows_a_mutable_span_and_requires_write_access() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    world.Add(entity, new Velocity(Vector3.Zero));
    world.Add(world.Create(), new Health(1));
    var query = world.Query().Read<Health>().OptionalWrite<Velocity>().Prepare();
    Assert.Throws<InvalidOperationException>(() => query.Read());
    var chunksWithVelocity = 0;
    using (var scope = query.Write()) {
      foreach (var chunk in scope) {
        if (!chunk.TryWrite<Velocity>(out var velocities)) {
          continue;
        }

        chunksWithVelocity++;
        velocities[0].Value = Vector3.One;
        Assert.True(chunk.TryRead<Velocity>(out var same));
        Assert.Equal(Vector3.One, same[0].Value);
        Assert.Equal(Vector3.One, chunk.Write<Velocity>()[0].Value);
      }
    }

    Assert.Equal(1, chunksWithVelocity);
    using var read = world.Read();
    Assert.Equal(Vector3.One, read.Get<Velocity>(entity).Value);
  }

  [Fact]
  public void Plain_access_to_an_absent_optional_column_is_rejected() {
    using var world = CreateRuntime().CreateWorld();
    world.Add(world.Create(), new Health(1));
    var reading = world.Query().Read<Health>().OptionalRead<Position>().Prepare();
    var writing = world.Query().Read<Health>().OptionalWrite<Position>().Prepare();
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = reading.Read();
      foreach (var chunk in scope) _ = chunk.Read<Position>();
    });
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = writing.Write();
      foreach (var chunk in scope) _ = chunk.Write<Position>();
    });
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = writing.Write();
      foreach (var chunk in scope) _ = chunk.Read(writing.Column<Position>());
    });
    // Every failed traversal released its access.
    world.Destroy(world.Create());
  }

  [Fact]
  public void Optional_read_does_not_authorize_writing() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    world.Add(entity, new Position(Vector3.Zero));
    var query = world.Query().Write<Health>().OptionalRead<Position>().Prepare();
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = query.Write();
      foreach (var chunk in scope) chunk.TryWrite<Position>(out var _);
    });
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = query.Write();
      foreach (var chunk in scope) chunk.TryWrite(query.Column<Position>(), out var _);
    });
    // Asking for a component the query never declared is still rejected, optional or not.
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = query.Write();
      foreach (var chunk in scope) chunk.TryRead<Velocity>(out var _);
    });
  }

  [Fact]
  public void Column_handles_resolve_optional_columns_per_chunk() {
    using var world = CreateRuntime().CreateWorld();
    var placed = world.Create();
    world.Add(placed, new Health(1));
    world.Add(placed, new Position(new Vector3(2, 0, 0)));
    world.Add(world.Create(), new Health(1));
    var query = world.Query().Read<Health>().OptionalWrite<Position>().Prepare();
    var position = query.Column<Position>();
    var present = 0;
    var absent = 0;
    using (var scope = query.Write()) {
      foreach (var chunk in scope)
        if (chunk.TryWrite(position, out var values)) {
          present++;
          values[0].Value.X++;
          Assert.True(chunk.TryRead(position, out var same));
          Assert.Equal(3, same[0].Value.X);
        }
        else {
          absent++;
          Assert.False(chunk.TryRead(position, out var none));
          Assert.True(none.IsEmpty);
        }
    }

    Assert.Equal((1, 1), (present, absent));
  }

  [Fact]
  public void Read_scope_resolves_optional_columns_through_handles_too() {
    using var world = CreateRuntime().CreateWorld();
    var placed = world.Create();
    world.Add(placed, new Health(1));
    world.Add(placed, new Position(new Vector3(7, 0, 0)));
    world.Add(world.Create(), new Health(1));
    var query = world.Query().Read<Health>().OptionalRead<Position>().Prepare();
    var position = query.Column<Position>();
    float found = 0;
    var absent = 0;
    using (var scope = query.Read()) {
      foreach (var chunk in scope)
        if (chunk.TryRead(position, out var values)) {
          found += values[0].Value.X;
          Assert.Equal(7, chunk.Read(position)[0].Value.X);
        }
        else {
          absent++;
          Assert.True(values.IsEmpty);
        }
    }

    Assert.Equal((7, 1), (found, absent));
  }

  [Fact]
  public void Query_with_only_optional_access_selects_every_entity() {
    using var world = CreateRuntime().CreateWorld();
    world.Create();
    world.Add(world.Create(), new Health(1));
    world.Add<Player>(world.Create());
    var query = world.Query().OptionalRead<Health>().Prepare();
    var entities = 0;
    var withHealth = 0;
    using var scope = query.Read();
    foreach (var chunk in scope) {
      entities += chunk.Count;
      withHealth += chunk.TryRead<Health>(out var health) ? health.Length : 0;
      Assert.Equal(chunk.Entities.Length, chunk.Count);
    }

    Assert.Equal((3, 1), (entities, withHealth));
  }

  [Fact]
  public void Archetypes_created_after_preparation_are_bound_with_or_without_the_optional_component() {
    using var world = CreateRuntime().CreateWorld();
    var query = world.Query().Read<Health>().OptionalRead<Position>().Prepare();
    world.Add(world.Create(), new Health(1));
    var placed = world.Create();
    world.Add(placed, new Health(1));
    world.Add(placed, new Position(Vector3.One));
    var present = 0;
    var absent = 0;
    using (var scope = query.Read()) {
      foreach (var chunk in scope)
        if (chunk.TryRead<Position>(out var _)) {
          present++;
        }
        else {
          absent++;
        }
    }

    Assert.Equal((1, 1), (present, absent));
    world.ValidateInvariants();
  }

  [Fact]
  public void Has_reports_any_component_of_the_chunk_including_tags() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    world.Add<Player>(entity);
    var query = world.Query().Read<Health>().Prepare();
    using var scope = query.Read();
    foreach (var chunk in scope) {
      Assert.True(chunk.Has<Health>());
      Assert.True(chunk.Has<Player>());
      Assert.False(chunk.Has<Position>());
    }
  }

  [Fact]
  public void Contradictory_optional_declarations_are_rejected_at_preparation() {
    using var world = CreateRuntime().CreateWorld();
    Assert.Throws<ArgumentException>(() => world.Query().Read<Health>().OptionalRead<Health>().Prepare());
    Assert.Throws<ArgumentException>(() => world.Query().OptionalWrite<Health>().Write<Health>().Prepare());
    Assert.Throws<ArgumentException>(() => world.Query().OptionalRead<Health>().OptionalWrite<Health>().Prepare());
    Assert.Throws<ArgumentException>(() => world.Query().OptionalRead<Health>().None<Health>().Prepare());
    Assert.Throws<InvalidOperationException>(() => world.Query().OptionalRead<Player>());
    Assert.Throws<InvalidOperationException>(() => world.Query().OptionalWrite<Player>());
    // Repeating the same optional declaration is as harmless as repeating a required one.
    world.Query().OptionalRead<Health>().OptionalRead<Health>().Prepare();
    // Requiring the component with All while borrowing it optionally is allowed.
    world.Query().All<Health>().OptionalRead<Health>().Prepare();
  }

  [Fact]
  public void Optional_references_expose_their_value_only_when_there_is_one() {
    var health = new Health(4);
    var read = new OptionalRead<Health>(in health);
    var write = new OptionalWrite<Health>(ref health);
    Assert.True(read.HasValue);
    Assert.True(write.HasValue);
    Assert.True(Unsafe.AreSame(in read.Value, in health));
    write.Value.Value = 9;
    Assert.Equal(9, read.Value.Value);
    Assert.False(default(OptionalRead<Health>).HasValue);
    Assert.False(default(OptionalWrite<Health>).HasValue);
    Assert.Throws<InvalidOperationException>(static () => default(OptionalRead<Health>).Value.Value);
    Assert.Throws<InvalidOperationException>(static () => default(OptionalWrite<Health>).Value.Value);
  }

  [Fact]
  public void Traversal_with_optional_access_allocates_nothing() {
    using var world = CreateRuntime().CreateWorld();
    for (var index = 0; index < 1025; index++) {
      var entity = world.Create();
      world.Add(entity, new Health(1));
      if (index % 2 == 0) {
        world.Add(entity, new Position(Vector3.One));
      }
    }

    var query = world.Query().Write<Health>().OptionalRead<Position>().Prepare();
    var position = query.Column<Position>();
    long checksum = 0;
    for (var iteration = 0; iteration < 128; iteration++) checksum += Traverse(query, position);
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 1000; iteration++) checksum += Traverse(query, position);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    Assert.True(checksum > 0);
  }

  private static long Traverse(PreparedQuery query, QueryColumn<Position> position) {
    long sum = 0;
    using var scope = query.Write();
    foreach (var chunk in scope) {
      var health = chunk.Write<Health>();
      var bonus = chunk.TryRead(position, out var positions) && chunk.TryRead<Position>(out var _)
        ? (int)positions[0].Value.X
        : 0;
      for (var row = 0; row < health.Length; row++) sum += health[row].Value + bonus;
    }

    return sum;
  }
}
