// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;

namespace Roxy.Entities.Dispatch;

/// <summary>
///   Runs the systems of one batch of a concurrent group at the same time, each recording into a staging buffer of
///   its own, and hands what they recorded to the buffer of the group in the order of the group. It belongs to a
///   group and is reused from one run to the next.
/// </summary>
internal sealed class BatchDispatch : IPoolWork {
  // Room in the batch for what one system holds at once: its query scope, and what it opens besides.
  private const int ACQUISITIONS_PER_SYSTEM = 4;

  // A plain monitor, not a Lock: .NET 8 has no Lock, and a monitor allocates nothing when a thread blocks on it.
  [SuppressMessage("Performance", "MA0158:Use System.Threading.Lock",
    Justification = "Lock does not exist on net8.0; one gate type serves every target.")]
  [SuppressMessage("ReSharper", "ChangeFieldTypeToSystemThreadingLock",
    Justification = "Lock does not exist on net8.0; one gate type serves every target.")]
  private readonly object _faultGate = new();

  private int _count;
  private ExceptionDispatchInfo? _fault;
  private int _faultIndex = int.MaxValue;
  private int _next;
  private StagingSet? _staging;
  private int _start;
  private IScheduledSystem[]? _systems;

  /// <summary>
  ///   Takes systems until none is left. A failure does not stop the others: every system of the batch runs, so
  ///   what happened does not depend on which thread was faster.
  /// </summary>
  void IPoolWork.Run(int slot) {
    while (true) {
      var index = Interlocked.Increment(ref _next) - 1;
      if (index >= _count) {
        return;
      }

      // The whole run of the system is one segment: what it creates stays a target until it returns.
      var commands = _staging![index];
      commands.BeginSegment();
      try {
        _systems![_start + index].Run(commands);
      }
      catch (Exception exception) {
        // Not swallowed: the failure of the system first in the group is thrown once the batch finished.
        Fail(index, exception);
      }
    }
  }

  /// <summary>
  ///   Runs <paramref name="count" /> systems from <paramref name="start" /> at the same time and returns when all
  ///   of them finished. Without workers, or with a pool that cannot take the work, they run one after another
  ///   through the same path. If any failed, the failure of the one first in the group is thrown and nothing they
  ///   recorded reaches <paramref name="commands" />.
  /// </summary>
  internal void Run(World world, IScheduledSystem[] systems, int start, int count, CommandBuffer commands) {
    var pool = commands.Owner.Staging;
    _staging = pool.Rent(count);
    _systems = systems;
    _start = start;
    _count = count;
    _next = 0;
    try {
      using (world.OpenBatch(count * ACQUISITIONS_PER_SYSTEM)) {
        if (world.Workers is not { } workers ||
            !workers.TryRun(this, count - 1)) {
          ((IPoolWork)this).Run(0);
        }
      }

      TakeFault()?.Throw();
      Deliver(commands);
    }
    finally {
      pool.Return(_staging);
      _staging = null;
      _systems = null;
      TakeFault();
    }
  }

  // Room is made first, so the handover cannot stop halfway.
  private void Deliver(CommandBuffer commands) {
    var records = 0;
    var payload = 0;
    var created = 0;
    for (var index = 0; index < _count; index++) {
      var recorded = _staging![index].Since(default);
      records = checked(records + recorded.RecordCount);
      payload = checked(payload + recorded.PayloadBytes);
      created = checked(created + recorded.CreatedCount);
    }

    commands.Reserve(records, payload, created);
    for (var index = 0; index < _count; index++)
      commands.Append(_staging![index], _staging[index].Since(default));
  }

  private void Fail(int index, Exception exception) {
    lock (_faultGate) {
      if (index < _faultIndex) {
        _faultIndex = index;
        _fault = ExceptionDispatchInfo.Capture(exception);
      }
    }
  }

  private ExceptionDispatchInfo? TakeFault() {
    lock (_faultGate) {
      var fault = _fault;
      _fault = null;
      _faultIndex = int.MaxValue;
      return fault;
    }
  }
}
