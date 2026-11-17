// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace Roxy.Entities.Tests.Queries;

/// <summary>
///   Exercises the version each chunk keeps per column. Asking for write access stamps the column, whether or not
///   a value changes; reading never does. The versions are read through an internal accessor.
/// </summary>
public sealed class ChangeTrackingTests {
  private const int MANY = 3000;

  [Fact]
  public void World_version_advances_with_access_that_can_write_and_not_with_reads() {
    using var world = CreateRuntime().CreateWorld();
    // Preparing a query takes exclusive access for a moment, so both are prepared before the first reading.
    var reading = world.Query().Read<Health>().Prepare();
    var writing = world.Query().Write<Health>().Prepare();
    var start = world.ChangeVersion;
    using (world.Read()) {
    }

    using (reading.Read()) {
    }

    Assert.Equal(start, world.ChangeVersion);
    using (world.Write()) {
    }

    Assert.Equal(start + 1, world.ChangeVersion);
    using (writing.Write()) {
    }

    Assert.Equal(start + 2, world.ChangeVersion);
    world.Create();
    Assert.Equal(start + 3, world.ChangeVersion);
  }

  [Fact]
  public void Write_span_of_a_query_stamps_only_the_columns_and_chunks_it_borrows() {
    using var world = CreateRuntime().CreateWorld();
    var plain = world.Create();
    world.Add(plain, new Health(1));
    var placed = world.Create();
    world.Add(placed, new Health(1));
    world.Add(placed, new Position(Vector3.Zero));
    var plainBefore = world.GetColumnVersion<Health>(plain);
    var placedHealth = world.GetColumnVersion<Health>(placed);
    var placedPosition = world.GetColumnVersion<Position>(placed);
    var query = world.Query().Write<Health>().None<Position>().Prepare();
    using (var scope = query.Write()) {
      foreach (var chunk in scope) chunk.Write<Health>();
    }

    Assert.Equal(world.ChangeVersion, world.GetColumnVersion<Health>(plain));
    Assert.True(world.GetColumnVersion<Health>(plain) > plainBefore);
    Assert.Equal(placedHealth, world.GetColumnVersion<Health>(placed));
    Assert.Equal(placedPosition, world.GetColumnVersion<Position>(placed));
  }

  [Fact]
  public void Every_way_of_borrowing_a_write_span_stamps_its_column() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    world.Add(entity, new Position(Vector3.Zero));
    var query = world.Query().Write<Health>().OptionalWrite<Position>().Prepare();
    var health = query.Column<Health>();
    var position = query.Column<Position>();

    AssertStamps<Health>(world, entity, () => Traverse(query, static chunk => chunk.Write<Health>()));
    AssertStamps<Health>(world, entity, () => Traverse(query, chunk => chunk.Write(health)));
    AssertStamps<Health>(world, entity, () => Traverse(query, static chunk => chunk.TryWrite<Health>(out var _)));
    AssertStamps<Health>(world, entity, () => Traverse(query, chunk => chunk.TryWrite(health, out var _)));
    AssertStamps<Position>(world, entity,
      () => Traverse(query, static chunk => chunk.TryWrite<Position>(out var _)));
    AssertStamps<Position>(world, entity, () => Traverse(query, chunk => chunk.TryWrite(position, out var _)));
  }

  [Fact]
  public void Reading_never_stamps() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    var writing = world.Query().Write<Health>().Prepare();
    var reading = world.Query().Read<Health>().Prepare();
    var column = writing.Column<Health>();
    var before = world.GetColumnVersion<Health>(entity);
    // A write scope that only reads a column it could write leaves the column unstamped.
    using (var scope = writing.Write()) {
      foreach (var chunk in scope) {
        chunk.Read<Health>();
        chunk.Read(column);
        chunk.TryRead<Health>(out var _);
        chunk.TryRead(column, out var _);
        _ = chunk.Count + chunk.Entities.Length;
        chunk.Has<Health>();
      }
    }

    using (var scope = reading.Read()) {
      foreach (var chunk in scope) chunk.Read<Health>();
    }

    using (var read = world.Read()) {
      _ = read.Get<Health>(entity).Value;
      read.Has<Health>(entity);
    }

    using (var write = world.Write()) {
      write.Has<Health>(entity);
    }

    Assert.Equal(before, world.GetColumnVersion<Health>(entity));
  }

  [Fact]
  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification = "AssertStamps invokes the delegate synchronously and returns before the World is disposed.")]
  public void Write_scope_of_the_World_stamps_the_column_it_reaches() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    world.Add(entity, new Position(Vector3.Zero));
    var position = world.GetColumnVersion<Position>(entity);
    AssertStamps<Health>(world, entity, () =>
    {
      using var write = world.Write();
      // Borrowing a mutable reference counts even when nothing is assigned.
      _ = write.Get<Health>(entity).Value;
    });
    AssertStamps<Health>(world, entity, () =>
    {
      using var write = world.Write();
      write.Set(entity, new Health(2));
    });
    Assert.Equal(position, world.GetColumnVersion<Position>(entity));
  }

  [Fact]
  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification = "AssertStamps invokes the delegate synchronously and returns before the buffer is disposed.")]
  public void Set_command_stamps_the_column_at_playback() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    using var commands = world.CreateCommandBuffer();
    commands.Set(entity, new Health(2));
    // Recording changes nothing.
    var recorded = world.GetColumnVersion<Health>(entity);
    AssertStamps<Health>(world, entity, () => commands.Playback());
    Assert.True(world.GetColumnVersion<Health>(entity) > recorded);
  }

  [Fact]
  public void An_arriving_entity_stamps_every_column_of_the_chunk_it_arrives_in() {
    using var world = CreateRuntime().CreateWorld();
    var resident = world.Create();
    world.Add(resident, new Health(1));
    world.Add(resident, new Position(Vector3.Zero));
    var health = world.GetColumnVersion<Health>(resident);
    var position = world.GetColumnVersion<Position>(resident);

    // Another entity migrates into the same archetype, first by Add and then by Remove.
    var arriving = world.Create();
    world.Add(arriving, new Health(2));
    Assert.Equal(health, world.GetColumnVersion<Health>(resident));
    world.Add(arriving, new Position(Vector3.One));
    Assert.Equal(world.ChangeVersion, world.GetColumnVersion<Health>(resident));
    Assert.Equal(world.ChangeVersion, world.GetColumnVersion<Position>(resident));
    Assert.True(world.GetColumnVersion<Position>(resident) > position);

    var leaving = world.Create();
    world.Add(leaving, new Health(3));
    world.Add(leaving, new Position(Vector3.One));
    world.Add(leaving, new Velocity(Vector3.One));
    var beforeRemove = world.GetColumnVersion<Health>(resident);
    world.Remove<Velocity>(leaving);
    Assert.True(world.GetColumnVersion<Health>(resident) > beforeRemove);
    Assert.Equal(world.ChangeVersion, world.GetColumnVersion<Position>(resident));
  }

  [Fact]
  public void Arrival_through_commands_stamps_like_direct_changes() {
    using var world = CreateRuntime().CreateWorld();
    var resident = world.Create();
    world.Add(resident, new Health(1));
    var before = world.GetColumnVersion<Health>(resident);
    using var commands = world.CreateCommandBuffer();
    commands.Add(commands.Create(), new Health(5));
    Assert.True(commands.Playback().Succeeded);
    Assert.True(world.GetColumnVersion<Health>(resident) > before);
    Assert.Equal(world.ChangeVersion, world.GetColumnVersion<Health>(resident));
  }

  [Fact]
  public void A_leaving_entity_does_not_stamp_the_chunk_it_leaves() {
    using var world = CreateRuntime().CreateWorld();
    var resident = world.Create();
    world.Add(resident, new Health(1));
    var destroyed = world.Create();
    world.Add(destroyed, new Health(2));
    var migrated = world.Create();
    world.Add(migrated, new Health(3));
    var stripped = world.Create();
    world.Add(stripped, new Health(4));
    var before = world.GetColumnVersion<Health>(resident);
    // Three ways of leaving the chunk: destruction, and migration by Add and by Remove.
    world.Destroy(destroyed);
    world.Add(migrated, new Position(Vector3.Zero));
    world.Remove<Health>(stripped);
    // The values of the entities that stayed did not change, whatever row they now occupy.
    Assert.Equal(before, world.GetColumnVersion<Health>(resident));
    using var read = world.Read();
    Assert.Equal(1, read.Get<Health>(resident).Value);
  }

  [Fact]
  public void Writing_one_entity_stamps_its_chunk_and_not_the_others_of_the_archetype() {
    using var world = CreateRuntime().CreateWorld();
    var entities = new Entity[MANY];
    for (var index = 0; index < MANY; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Health(index));
    }

    Assert.True(world.GetStatistics().ChunkCount > 2);
    var first = world.GetColumnVersion<Health>(entities[0]);
    using (var write = world.Write()) {
      write.Set(entities[^1], new Health(-1));
    }

    Assert.Equal(first, world.GetColumnVersion<Health>(entities[0]));
    Assert.Equal(world.ChangeVersion, world.GetColumnVersion<Health>(entities[^1]));
    // Entities of the same chunk share the version: the unit is the chunk, not the entity.
    Assert.Equal(world.ChangeVersion, world.GetColumnVersion<Health>(entities[^2]));
  }

  [Fact]
  public void A_new_entity_is_stamped_with_the_version_of_its_creation() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    Assert.Equal(world.ChangeVersion, world.GetColumnVersion<Health>(entity));
    Assert.True(world.GetColumnVersion<Health>(entity) > 0);
  }

  [Fact]
  public void Version_of_an_absent_or_dataless_component_is_rejected() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add<Player>(entity);
    Assert.Throws<InvalidOperationException>(() => world.GetColumnVersion<Health>(entity));
    Assert.Throws<InvalidOperationException>(() => world.GetColumnVersion<Player>(entity));
  }

  private static void Traverse(PreparedQuery query, TraverseChunk visit) {
    using var scope = query.Write();
    foreach (var chunk in scope) visit(chunk);
  }

  // Every write access gets a version of its own, so a stamp is always the current version of the World.
  private static void AssertStamps<T>(World world, Entity entity, Action write) where T : unmanaged, IComponent {
    var before = world.GetColumnVersion<T>(entity);
    write();
    Assert.True(world.GetColumnVersion<T>(entity) > before);
    Assert.Equal(world.ChangeVersion, world.GetColumnVersion<T>(entity));
  }

  private delegate void TraverseChunk(QueryWriteChunk chunk);
}
