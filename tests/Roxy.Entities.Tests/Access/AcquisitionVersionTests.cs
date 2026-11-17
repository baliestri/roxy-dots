// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.CompilerServices;
using Roxy.Entities.Access;

namespace Roxy.Entities.Tests.Access;

/// <summary>
///   Exercises the change version an acquisition carries: what it writes is stamped with it, and a query
///   remembers it. While acquisitions are exclusive it is the version of the World, as it always was.
/// </summary>
public sealed class AcquisitionVersionTests {
  [Fact]
  public void A_token_stays_sixteen_bytes()
    => Assert.Equal(16, Unsafe.SizeOf<AccessToken>());

  [Fact]
  public void A_read_carries_the_current_version_and_does_not_advance_it() {
    var coordinator = new AccessCoordinator();
    var before = coordinator.ChangeVersion;
    var read = coordinator.Acquire(AccessKind.Read);
    Assert.Equal(before, coordinator.VersionOf(read));
    Assert.Equal(before, coordinator.ChangeVersion);
    coordinator.Release(read);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void An_acquisition_that_can_write_carries_the_version_it_advanced_to(bool structural) {
    var kind = structural ? AccessKind.Structural : AccessKind.Write;
    var coordinator = new AccessCoordinator();
    var before = coordinator.ChangeVersion;
    var token = coordinator.Acquire(kind);
    var version = coordinator.VersionOf(token);
    Assert.Equal(before + 1, version);
    Assert.Equal(version, coordinator.ChangeVersion);
    coordinator.Release(token);
    // Each one has a version of its own.
    var next = coordinator.Acquire(kind);
    Assert.Equal(version + 1, coordinator.VersionOf(next));
    coordinator.Release(next);
  }

  [Fact]
  public void A_query_write_stamps_the_version_of_its_acquisition() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(Vector3.Zero));
    var query = world.Query().Write<Position>().Prepare();
    var watcher = world.Query().Read<Position>().Changed<Position>().Prepare();
    Assert.Equal(1, Chunks(watcher));
    Assert.Equal(0, Chunks(watcher));

    using (var scope = query.Write()) {
      foreach (var chunk in scope) chunk.Write<Position>()[0].Value = Vector3.One;
    }

    // The stamp is newer than what the watcher remembers; the writer itself does not see it again.
    Assert.Equal(1, Chunks(watcher));
    var writerSeesItself = world.Query().Write<Position>().Changed<Position>().Prepare();
    using (var scope = writerSeesItself.Write()) {
      foreach (var chunk in scope) chunk.Write<Position>();
    }

    using (var scope = writerSeesItself.Write()) {
      foreach (var chunk in scope) Assert.Fail($"A chunk of {chunk.Count} rows was seen by the query that wrote it.");
    }
  }

  private static int Chunks(PreparedQuery query) {
    var chunks = 0;
    using var scope = query.Read();
    foreach (var _ in scope) chunks++;
    return chunks;
  }
}
