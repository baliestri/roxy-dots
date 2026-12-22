// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Roxy.Entities.Access;
using Roxy.Entities.Dispatch;
using Roxy.Entities.Memory;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Correctness;

/// <summary>
///   The gates that threads share on paths with an allocation contract must not allocate when one thread blocks
///   on another. A <see cref="Lock" /> allocates its wait event the first time it blocks a thread, so a run that
///   allocated nothing could allocate as soon as two threads met at the wrong moment. Each test holds a gate from
///   another thread, the way the runtime takes it, and measures the thread that waits for it.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification =
    "Each call runs synchronously inside AllocatedWhileBlocked, before anything it captures is disposed.")]
public sealed class GateContentionAllocationTests {
  private readonly static TimeSpan _held = TimeSpan.FromMilliseconds(100);

  [Fact]
  public void Waiting_for_the_access_gate_of_a_World_in_a_batch_allocates_nothing() {
    var coordinator = new AccessCoordinator();
    var batch = coordinator.OpenBatch(4);

    var allocated = AllocatedWhileBlocked(GateOf(coordinator),
      () => coordinator.Release(coordinator.Acquire(AccessKind.Read)));

    coordinator.CloseBatch(batch);
    Assert.Equal(0L, allocated);
  }

  [Fact]
  public void Waiting_for_the_gate_of_the_job_scheduler_allocates_nothing() {
    var scheduler = new JobScheduler(static () => { });

    var allocated = AllocatedWhileBlocked(GateOf(scheduler), () => scheduler.IsCompleted(0, 0));

    Assert.Equal(0L, allocated);
  }

  [Fact]
  public void Waiting_for_the_gate_of_job_payload_storage_allocates_nothing() {
    var storage = new JobPayloadStorage<int>();

    var allocated = AllocatedWhileBlocked(GateOf(storage), () => storage.Release(storage.Rent(7)));

    Assert.Equal(0L, allocated);
  }

  [Fact]
  public void Waiting_for_the_gate_of_command_staging_allocates_nothing() {
    using var world = new RuntimeBuilder().Build().CreateWorld();
    using var staging = new CommandStaging(world);

    var allocated = AllocatedWhileBlocked(GateOf(staging), () => staging.Return(staging.Rent(1)));

    Assert.Equal(0L, allocated);
  }

  [Fact]
  public void Waiting_for_the_gate_of_an_arena_allocates_nothing() {
    using var arena = new ArenaAllocator();

    var allocated = AllocatedWhileBlocked(GateOf(arena), () => _ = arena.UsedBytes);

    Assert.Equal(0L, allocated);
  }

  private static object GateOf(object owner)
    => owner.GetType().GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;

  /// <summary>
  ///   Runs <paramref name="call" /> once to warm it up, then again while another thread holds
  ///   <paramref name="gate" />, and returns what the calling thread allocated during the second call.
  /// </summary>
  private static long AllocatedWhileBlocked(object gate, Action call) {
    call();

    using var held = new ManualResetEventSlim();
    using var measuring = new ManualResetEventSlim();
    var holder = new Thread(() =>
    {
      Enter(gate);
      try {
        held.Set();
        measuring.Wait(TestContext.Current.CancellationToken);
        Thread.Sleep(_held);
      }
      finally {
        Exit(gate);
      }
    });
    holder.Start();
    held.Wait(TestContext.Current.CancellationToken);

    var before = AllocationMeasurement.Start();
    var started = Stopwatch.GetTimestamp();
    measuring.Set();
    call();
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    var waited = Stopwatch.GetElapsedTime(started);
    holder.Join();

    // Otherwise the call did not wait for the gate, and the measurement would prove nothing.
    Assert.True(waited >= _held / 2, $"The call waited only {waited.TotalMilliseconds} ms for the gate.");
    return allocated;
  }

  // The same way the runtime takes the gate, whichever type it has.
  private static void Enter(object gate) {
    if (gate is Lock typed) {
      typed.Enter();
    }
    else {
      Monitor.Enter(gate);
    }
  }

  private static void Exit(object gate) {
    if (gate is Lock typed) {
      typed.Exit();
    }
    else {
      Monitor.Exit(gate);
    }
  }
}
