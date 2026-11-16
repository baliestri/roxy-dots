// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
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
    Check(ReferenceEquals(runtime.Workers, pool) && pool.Workers == WORKERS, "The runtime did not keep its pool.");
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

    // Without its workers the same runner does all the work on the calling thread.
    pool.Dispose();
    glide.Run(new GlideSystem(2));
    var alone = new Audit();
    AuditSystem.Prepare(world).Run(new AuditSystem(alone));
    Check(alone is { Rows: ENTITIES, Total: 8L * ENTITIES },
      "A parallel system did not run on the calling thread once the pool was disposed.");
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
