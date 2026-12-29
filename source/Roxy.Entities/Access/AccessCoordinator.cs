// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Queries;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Access;

/// <summary>
///   Decides which acquisitions of a World may be held at the same time. Outside a batch, any number of reads or
///   one acquisition that can write, all on one thread. Inside a batch, opened while systems run together, any
///   acquisitions whose declared components and requested resources do not conflict, from any thread.
/// </summary>
internal sealed class AccessCoordinator {
  private const int INITIAL_CAPACITY = 8;
  private const int INITIAL_RESOURCES = 4;
  private readonly ulong _firstGeneration;

  // Taken only inside a batch. Outside one every call comes from the single thread that owns the World.
  // A plain monitor, not a Lock: the first time a Lock blocks a thread it allocates its wait event, on whichever
  // thread blocked, so contention could break the allocation contract at any moment. A monitor allocates nothing.
  [SuppressMessage("Performance", "MA0158:Use System.Threading.Lock",
    Justification = "A Lock allocates its wait event the first time it blocks a thread; a monitor never allocates.")]
  [SuppressMessage("ReSharper", "ChangeFieldTypeToSystemThreadingLock",
    Justification = "A Lock allocates its wait event the first time it blocks a thread; a monitor never allocates.")]
  private readonly object _gate = new();

  private int _activeCount;
  private int _batch;
  private int _batchSerial;
  private bool _hasExclusiveAccess;
  private Lease[] _leases;

  internal AccessCoordinator(ulong firstGeneration = 1) {
    ArgumentOutOfRangeException.ThrowIfZero(firstGeneration);
    _firstGeneration = firstGeneration;
    _leases = new Lease[INITIAL_CAPACITY];
  }

  internal bool IsDisposed { get; private set; }

  /// <summary>
  ///   Advances with every acquisition that can write. Each one carries the version it advanced to, and what it
  ///   writes is stamped with that version.
  /// </summary>
  internal ulong ChangeVersion { get; private set; } = 1;

  /// <summary>Whether a batch is open, so acquisitions are checked against each other and may come from any thread.</summary>
  private bool InBatch => Volatile.Read(ref _batch) != 0;

  internal void RestoreChangeVersion(ulong version) {
    ArgumentOutOfRangeException.ThrowIfZero(version);
    ChangeVersion = version;
  }

  /// <summary>
  ///   Acquires access. <paramref name="footprint" /> is the query the acquisition is for; null stands for access
  ///   to the whole World, which declares nothing and so conflicts inside a batch with anything but other reads.
  /// </summary>
  internal AccessToken Acquire(AccessKind kind, QueryDefinition? footprint = null) {
    if (InBatch) {
      lock (_gate) {
        return AcquireInBatch(kind, footprint);
      }
    }

    ObjectDisposedException.ThrowIf(IsDisposed, this);
    ValidateKind(kind);
    if (_activeCount != 0 &&
        (kind != AccessKind.Read || _hasExclusiveAccess)) {
      throw new InvalidOperationException("Access conflicts with an active acquisition.");
    }

    var index = FindAvailableSlot();
    ref var lease = ref _leases[index];
    // Zero marks an unused entry; max-generation entries are never selected again.
    lease.Generation = lease.Generation == 0 ? _firstGeneration : lease.Generation + 1;
    lease.Kind = kind;
    lease.Active = true;
    _activeCount++;
    _hasExclusiveAccess = kind != AccessKind.Read;
    if (_hasExclusiveAccess) {
      ChangeVersion++;
    }

    lease.Version = ChangeVersion;
    return new AccessToken(index, lease.Generation);
  }

  /// <summary>
  ///   Records that an acquisition uses a resource. Inside a batch it fails when another held acquisition uses
  ///   the same resource and either of them writes it; outside a batch it does nothing.
  /// </summary>
  internal void Claim(AccessToken token, Type resource, bool write) {
    if (!InBatch) {
      return;
    }

    lock (_gate) {
      ref var lease = ref _leases[token.Slot];
      for (var index = 0; index < lease.ResourceCount; index++) {
        if (lease.Resources![index].Type != resource) {
          continue;
        }

        if (lease.Resources[index].Write ||
            !write) {
          return;
        }

        // Held for reading and now asked for writing: checked again below, then upgraded in place.
        RejectResourceConflict(token.Slot, resource, write);
        lease.Resources[index].Write = true;
        return;
      }

      RejectResourceConflict(token.Slot, resource, write);
      if (lease.Resources is null ||
          lease.ResourceCount == lease.Resources.Length) {
        Array.Resize(ref lease.Resources, Math.Max(INITIAL_RESOURCES, lease.ResourceCount * 2));
      }

      lease.Resources[lease.ResourceCount++] = new ClaimedResource { Type = resource, Write = write };
    }
  }

  /// <summary>
  ///   The change version of an acquisition: the one it advanced the World to if it can write, the current one
  ///   otherwise. What it writes is stamped with it, and a query remembers it, so neither depends on what other
  ///   acquisitions did to the World's version meanwhile. The caller has checked that the token is active.
  /// </summary>
  internal ulong VersionOf(AccessToken token)
    => _leases[token.Slot].Version;

  internal void EnsureActive(AccessToken token, AccessKind requiredKind) {
    ObjectDisposedException.ThrowIf(IsDisposed, this);
    ValidateKind(requiredKind);
    if (!IsActive(token)) {
      throw new InvalidOperationException("Access token is not active.");
    }

    var kind = _leases[token.Slot].Kind;
    if (kind != requiredKind &&
        !(kind == AccessKind.Write && requiredKind == AccessKind.Read)) {
      throw new InvalidOperationException("Access token does not authorize the required access.");
    }
  }

  /// <summary>
  ///   Requires an active token of write access, or of the exclusive access of a blueprint scope, which writes the
  ///   buffers it has just created.
  /// </summary>
  internal void EnsureCanWrite(AccessToken token) {
    ObjectDisposedException.ThrowIf(IsDisposed, this);
    if (!IsActive(token)) {
      throw new InvalidOperationException("Access token is not active.");
    }

    if (_leases[token.Slot].Kind == AccessKind.Read) {
      throw new InvalidOperationException("Access token does not authorize the required access.");
    }
  }

  internal void Release(AccessToken token) {
    if (InBatch) {
      lock (_gate) {
        ReleaseHeld(token);
      }

      return;
    }

    if (IsDisposed || !IsActive(token)) {
      return;
    }

    ref var lease = ref _leases[token.Slot];
    lease.Active = false;
    _activeCount--;
    if (lease.Kind != AccessKind.Read) {
      _hasExclusiveAccess = false;
    }
  }

  /// <summary>
  ///   Opens a batch with room for <paramref name="slots" /> acquisitions held at once, reserved now so that
  ///   nothing grows while threads read the state of their acquisitions. Requires nothing to be held. Returns the
  ///   identity of the batch, which closes it.
  /// </summary>
  internal int OpenBatch(int slots) {
    ObjectDisposedException.ThrowIf(IsDisposed, this);
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(slots);
    if (InBatch) {
      throw new InvalidOperationException("A batch is already open on this World.");
    }

    EnsureIdle();
    if (_leases.Length < slots) {
      Array.Resize(ref _leases, (int)BitOperations.RoundUpToPowerOf2((uint)slots));
    }

    // Which slot a system gets depends on which thread acquires first, so every slot the batch may use gets its
    // room for claimed resources now: a claim made later, through a slot never used for one, would allocate in
    // the middle of a run that allocates nothing otherwise.
    for (var slot = 0; slot < slots; slot++) _leases[slot].Resources ??= new ClaimedResource[INITIAL_RESOURCES];

    _batchSerial = _batchSerial == int.MaxValue ? 1 : _batchSerial + 1;
    Volatile.Write(ref _batch, _batchSerial);
    return _batchSerial;
  }

  /// <summary>Closes the batch with this identity, once everything acquired in it was released. Repeating does nothing.</summary>
  internal void CloseBatch(int batch) {
    lock (_gate) {
      if (_batch != batch) {
        return;
      }

      if (_activeCount != 0) {
        throw new InvalidOperationException("Acquisitions held in a batch must be released before it closes.");
      }

      _hasExclusiveAccess = false;
      Volatile.Write(ref _batch, 0);
    }
  }

  internal void EnsureIdle() {
    ObjectDisposedException.ThrowIf(IsDisposed, this);
    if (_activeCount != 0) {
      throw new InvalidOperationException("Active acquisitions must be released first.");
    }
  }

  internal void MarkDisposed() {
    if (IsDisposed) {
      return;
    }

    EnsureIdle();
    IsDisposed = true;
  }

  private AccessToken AcquireInBatch(AccessKind kind, QueryDefinition? footprint) {
    ObjectDisposedException.ThrowIf(IsDisposed, this);
    ValidateKind(kind);
    if (kind == AccessKind.Structural) {
      throw new InvalidOperationException(
        "A structural change cannot start while systems run together on this World.");
    }

    for (var index = 0; index < _leases.Length; index++) {
      ref var held = ref _leases[index];
      if (held.Active &&
          Conflicts(in held, kind, footprint, out var subject)) {
        throw new InvalidOperationException(
          $"Access to {subject} conflicts with an acquisition another system holds while they run together.");
      }
    }

    var slot = -1;
    for (var index = 0; index < _leases.Length && slot < 0; index++)
      if (!_leases[index].Active &&
          _leases[index].Generation != ulong.MaxValue) {
        slot = index;
      }

    // The batch reserved its slots; growing now would move what other threads are reading.
    if (slot < 0) {
      throw new InvalidOperationException("The batch has no room for another acquisition held at the same time.");
    }

    ref var lease = ref _leases[slot];
    lease.Generation = lease.Generation == 0 ? _firstGeneration : lease.Generation + 1;
    lease.Kind = kind;
    lease.Footprint = footprint;
    lease.ResourceCount = 0;
    lease.Active = true;
    _activeCount++;
    if (kind != AccessKind.Read) {
      ChangeVersion++;
    }

    lease.Version = ChangeVersion;
    return new AccessToken(slot, lease.Generation);
  }

  private void ReleaseHeld(AccessToken token) {
    if (IsDisposed || !IsActive(token)) {
      return;
    }

    ref var lease = ref _leases[token.Slot];
    lease.Active = false;
    lease.Footprint = null;
    lease.ResourceCount = 0;
    _activeCount--;
  }

  // Two accesses conflict when one of them may write what the other touches. An access that declares nothing may
  // touch anything, so only two reads are compatible with it.
  private static bool Conflicts(in Lease held, AccessKind kind, QueryDefinition? footprint, out string subject) {
    if (held.Footprint is null ||
        footprint is null) {
      subject = "the whole World";
      return held.Kind != AccessKind.Read || kind != AccessKind.Read;
    }

    foreach (var entry in footprint.Access.Entries)
      if (Conflicts(held.Footprint, entry.Id, entry.Mode == QueryAccessMode.Write)) {
        subject = $"'{footprint.Components.Resolve(entry.Id).DisplayName}'";
        return true;
      }

    foreach (var entry in footprint.Lookups.Entries)
      if (Conflicts(held.Footprint, entry.Id, entry.Mode == QueryAccessMode.Write)) {
        subject = $"'{footprint.Components.Resolve(entry.Id).DisplayName}'";
        return true;
      }

    foreach (var id in footprint.Changed)
      if (Conflicts(held.Footprint, id, false)) {
        subject = $"'{footprint.Components.Resolve(id).DisplayName}'";
        return true;
      }

    subject = string.Empty;
    return false;
  }

  private static bool Conflicts(QueryDefinition held, ComponentTypeId id, bool write) {
    foreach (var entry in held.Access.Entries)
      if (entry.Id == id) {
        return write || entry.Mode == QueryAccessMode.Write;
      }

    foreach (var entry in held.Lookups.Entries)
      if (entry.Id == id) {
        return write || entry.Mode == QueryAccessMode.Write;
      }

    // A change filter reads the versions of its component.
    return write && held.Changed.Contains(id);
  }

  private void RejectResourceConflict(int slot, Type resource, bool write) {
    for (var index = 0; index < _leases.Length; index++) {
      ref var held = ref _leases[index];
      if (index == slot ||
          !held.Active) {
        continue;
      }

      // An access to the whole World may use any resource.
      var conflict = held.Footprint is null
        ? write || held.Kind != AccessKind.Read
        : HoldsResource(in held, resource, write);
      if (conflict) {
        throw new InvalidOperationException(
          $"Access to the resource '{resource.Name}' conflicts with an acquisition another system holds while they run together.");
      }
    }
  }

  private static bool HoldsResource(in Lease held, Type resource, bool write) {
    for (var index = 0; index < held.ResourceCount; index++)
      if (held.Resources![index].Type == resource) {
        return write || held.Resources[index].Write;
      }

    return false;
  }

  private int FindAvailableSlot() {
    for (var index = 0; index < _leases.Length; index++) {
      ref var lease = ref _leases[index];
      if (!lease.Active &&
          lease.Generation != ulong.MaxValue) {
        return index;
      }
    }

    // Grow only after every existing entry is active or retired. Allocation precedes state changes.
    var firstNewSlot = _leases.Length;
    Array.Resize(ref _leases, checked(_leases.Length * 2));
    return firstNewSlot;
  }

  private bool IsActive(AccessToken token)
    => token.Slot >= 0 && token.Slot < _leases.Length && token.Generation != 0 &&
       _leases[token.Slot].Active && _leases[token.Slot].Generation == token.Generation;

  private static void ValidateKind(AccessKind kind) {
    if (kind is not (AccessKind.Read or AccessKind.Write or AccessKind.Structural)) {
      throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown access kind.");
    }
  }

  private struct ClaimedResource {
    internal Type Type;
    internal bool Write;
  }

  private struct Lease {
    internal ulong Generation;
    internal ulong Version;
    internal bool Active;
    internal AccessKind Kind;

    // Inside a batch only: the query the acquisition is for, or null for the whole World, and the resources it
    // used. The array is kept between acquisitions of the slot.
    internal QueryDefinition? Footprint;
    internal ClaimedResource[]? Resources;
    internal int ResourceCount;
  }
}
