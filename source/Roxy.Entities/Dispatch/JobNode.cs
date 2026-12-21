// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.ExceptionServices;

namespace Roxy.Entities.Dispatch;

internal sealed class JobNode {
  internal int ActiveWorkers;
  internal int BatchCount;
  internal int DependentCount;
  internal JobRef[] Dependents = new JobRef[4];
  internal ExceptionDispatchInfo? Fault;
  internal bool IsParallel;
  internal int NextIndex;
  internal bool Observed;
  internal int PayloadSlot;
  internal object? PayloadStorage;
  internal int RemainingDependencies;
  internal IJobRunner? Runner;
  internal int Slot;
  internal JobState State;
  internal int TotalCount;
  internal int Version = 1;

  internal void AddDependent(int slot, int version) {
    if (DependentCount == Dependents.Length) {
      Array.Resize(ref Dependents, Dependents.Length * 2);
    }

    Dependents[DependentCount++] = new JobRef(slot, version);
  }

  internal void ResetForSchedule(IJobRunner? runner, object? payloadStorage, int payloadSlot, int totalCount,
    int batchCount, bool isParallel) {
    Runner = runner;
    PayloadStorage = payloadStorage;
    PayloadSlot = payloadSlot;
    TotalCount = totalCount;
    BatchCount = batchCount;
    IsParallel = isParallel;
    NextIndex = 0;
    ActiveWorkers = 0;
    RemainingDependencies = 0;
    DependentCount = 0;
    Fault = null;
    Observed = false;
  }

  internal void ReleasePayload() {
    var runner = Runner;
    var storage = PayloadStorage;
    if (runner is not null &&
        storage is not null) {
      runner.Release(storage, PayloadSlot);
    }

    Runner = null;
    PayloadStorage = null;
    PayloadSlot = 0;
  }
}
