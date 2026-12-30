// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using static Roxy.Entities.AotSmoke.SmokeComponents;
using static Roxy.Entities.AotSmoke.SmokeSystems;

namespace Roxy.Entities.AotSmoke;

/// <summary>
///   Exercises parallel systems as a consumer: a pool the application owns, a system that writes and one that only
///   reads with their chunks spread over its workers, by hand and in a schedule, and the same systems again once
///   the pool is gone.
/// </summary>
internal static class ParallelSmoke {
  private const int ENTITIES = 20_000;
  private const int WORKERS = 2;

  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "Disposing the pool early is the last scenario; the using still cleans up if a check fails.")]
  internal static void Run() {
    using var pool = new WorkerPool(WORKERS);
    var runtime = new RuntimeBuilder().AddModule<SmokeModule>().UseWorkers(pool).Build();
    var expectedWorkers = WorkerPool.IsMultithreadingSupported ? WORKERS : 0;
    Check(ReferenceEquals(runtime.Workers, pool) && pool.Workers == expectedWorkers,
      "The runtime did not keep its pool.");
    using var world = runtime.CreateWorld();
    Populate(world);
    Check(world.GetStatistics().ChunkCount > WORKERS + 1, "The World is too small to spread over the workers.");
    world.SetResource(new Drift { Value = Vector3.UnitX });

    // By hand: velocity is (1, 0, 0), scaled by two, plus a drift of one.
    var glide = GlideSystem.Prepare(world);
    glide.Run(new GlideSystem(2));
    var audit = new Audit();
    AuditSystem.Prepare(world).Run(new AuditSystem(audit));
    Check(audit is { Rows: ENTITIES, Total: 3L * ENTITIES }, "A parallel run did not visit every row once.");

    // In a schedule: the audit is added first and declares that it runs after the glide.
    var scheduled = new Audit();
    using (var schedule = world.Schedule()
             .Group("Simulation", group => group.Add(new AuditSystem(scheduled)).Add(new GlideSystem(1)))
             .Build()) {
      schedule.Run();
    }

    Check(scheduled is { Rows: ENTITIES, Total: 5L * ENTITIES },
      "A scheduled parallel system did not run after the one it waits for.");

    RecordCommands(world);

    // Without its workers the same runner does all the work on the calling thread.
    pool.Dispose();
    glide.Run(new GlideSystem(2));
    var alone = new Audit();
    AuditSystem.Prepare(world).Run(new AuditSystem(alone));
    Check(alone is { Rows: ENTITIES, Total: 8L * ENTITIES },
      "A parallel system did not run on the calling thread once the pool was disposed.");
  }

  // Parallel systems that record: every position is at five by now, so each sprout has a health of five. The
  // first group creates one entity per position, and the second, which sees them, destroys every one of them.
  private static void RecordCommands(World world) {
    var recorded = world.GetStatistics().CommandsRecorded;
    using var schedule = world.Schedule()
      .Group("Sprout", static group => group.Add<SproutSystem>())
      .Group("Wilt", static group => group.Add(new WiltSystem(5)))
      .Build();

    schedule.Run("Sprout");
    Check(world.EntityCount == 2 * ENTITIES, "A parallel system did not create one entity for each row.");
    // A creation and two additions for each row, counted once although they were recorded on several threads.
    Check(world.GetStatistics().CommandsRecorded == recorded + 3L * ENTITIES,
      "Commands recorded by a parallel system were not counted once.");
    Check(CountLinkedToThemselves(world) == ENTITIES,
      "References recorded by a parallel system did not reach the entities it created.");

    schedule.Run("Wilt");
    Check(world.EntityCount == ENTITIES, "A parallel system did not destroy the entities the previous group created.");

    // Both groups in one run leave the World as it was: what the first records exists for the second.
    schedule.Run();
    Check(world.EntityCount == ENTITIES, "A schedule of parallel systems that record did not come full circle.");
  }

  private static int CountLinkedToThemselves(World world) {
    var linked = 0;
    using var scope = world.Query().Read<Link>().Prepare().Read();
    foreach (var chunk in scope) {
      var links = chunk.Read<Link>();
      for (var row = 0; row < links.Length; row++)
        if (links[row].Target == chunk.Entities[row]) {
          linked++;
        }
    }

    return linked;
  }

  private static void Populate(World world) {
    for (var index = 0; index < ENTITIES; index++) {
      var entity = world.Create();
      world.Add(entity, new Position(Vector3.Zero));
      world.Add(entity, new Velocity(Vector3.UnitX));
    }
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }
}
