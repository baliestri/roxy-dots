// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Queries;

public sealed class QueryColumnTests {
  [Fact]
  public void Handles_return_the_same_data_as_typed_overloads() {
    using var world = CreateRuntime().CreateWorld();
    for (var index = 0; index < 1025; index++) {
      var entity = world.Create();
      world.Add(entity, new Position(new Vector3(index)));
      world.Add(entity, new Velocity(new Vector3(1)));
    }

    var query = world.Query().Write<Position>().Read<Velocity>().Prepare();
    var position = query.Column<Position>();
    var velocity = query.Column<Velocity>();
    using (var scope = query.Write()) {
      foreach (var chunk in scope) {
        var positions = chunk.Write(position);
        var velocities = chunk.Read(velocity);
        Assert.True(positions == chunk.Write<Position>());
        Assert.True(velocities == chunk.Read<Velocity>());
        Assert.True(chunk.Read(position) == chunk.Read<Position>());
        for (var row = 0; row < positions.Length; row++) positions[row].Value += velocities[row].Value;
      }
    }

    var readOnly = world.Query().Read<Position>().Prepare();
    var column = readOnly.Column<Position>();
    var sum = 0f;
    using (var scope = readOnly.Read()) {
      foreach (var chunk in scope) {
        Assert.True(chunk.Read(column) == chunk.Read<Position>());
        foreach (var value in chunk.Read(column)) sum += value.Value.X;
      }
    }

    Assert.Equal(1025f * 1024 / 2 + 1025, sum);
  }

  [Fact]
  public void Invalid_handles_are_rejected() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(Vector3.One));
    world.Add(entity, new Velocity(Vector3.One));
    var query = world.Query().Read<Position>().Prepare();
    var other = world.Query().Write<Position>().Read<Velocity>().Prepare();
    Assert.Throws<InvalidOperationException>(() => query.Column<Velocity>());
    Assert.Throws<InvalidOperationException>(() => query.Column<Player>());
    var foreign = other.Column<Position>();
    var chunks = 0;
    using (var scope = query.Read()) {
      foreach (var chunk in scope) {
        chunks++;
        try {
          chunk.Read(foreign);
          Assert.Fail("A handle of another query must be rejected.");
        }
        catch (InvalidOperationException) { }

        try {
          chunk.Read(default(QueryColumn<Position>));
          Assert.Fail("A default handle must be rejected.");
        }
        catch (InvalidOperationException) { }
      }
    }

    var readOnlyColumn = other.Column<Velocity>();
    using (var scope = other.Write()) {
      foreach (var chunk in scope) {
        chunks++;
        Assert.Equal(1, chunk.Read(readOnlyColumn).Length);
        try {
          chunk.Write(readOnlyColumn);
          Assert.Fail("A read-only column must not be writable.");
        }
        catch (InvalidOperationException) { }

        try {
          chunk.Write(default(QueryColumn<Position>));
          Assert.Fail("A default handle must be rejected.");
        }
        catch (InvalidOperationException) { }
      }
    }

    // Both loops must have visited a chunk, otherwise the rejections above were never exercised.
    Assert.Equal(2, chunks);
  }

  [Fact]
  public void Disposed_world_rejects_handle_creation() {
    var world = CreateRuntime().CreateWorld();
    var query = world.Query().Read<Position>().Prepare();
    world.Dispose();
    Assert.Throws<ObjectDisposedException>(() => query.Column<Position>());
  }

  [Fact]
  public void Warm_handle_traversal_allocates_nothing() {
    using var world = CreateRuntime().CreateWorld();
    for (var index = 0; index < 1025; index++) world.Add(world.Create(), new Health(1));
    var query = world.Query().Read<Health>().Prepare();
    var column = query.Column<Health>();
    long checksum = 0;
    for (var iteration = 0; iteration < 128; iteration++) checksum += Sum(query, column);
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 1000; iteration++) checksum += Sum(query, column);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    Assert.Equal(1128L * 1025, checksum);
  }

  private static int Sum(PreparedQuery query, QueryColumn<Health> column) {
    var sum = 0;
    using var scope = query.Read();
    foreach (var chunk in scope) {
      foreach (var value in chunk.Read(column)) sum += value.Value;
    }

    return sum;
  }
}
