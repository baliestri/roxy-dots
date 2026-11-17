// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Access;

internal sealed class AccessCoordinator {
  private const int INITIAL_CAPACITY = 8;
  private readonly ulong _firstGeneration;
  private int _activeCount;
  private bool _hasExclusiveAccess;
  private Lease[] _leases;

  internal AccessCoordinator(ulong firstGeneration = 1) {
    ArgumentOutOfRangeException.ThrowIfZero(firstGeneration);
    _firstGeneration = firstGeneration;
    _leases = new Lease[INITIAL_CAPACITY];
  }

  internal bool IsDisposed { get; private set; }

  /// <summary>
  ///   Advances with every acquisition that can write. Such access is exclusive, so while it is held this value
  ///   identifies it, and everything it writes is stamped with it.
  /// </summary>
  internal ulong ChangeVersion { get; private set; } = 1;

  internal AccessToken Acquire(AccessKind kind) {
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

    return new AccessToken(index, lease.Generation) { Version = ChangeVersion };
  }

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

  internal void Release(AccessToken token) {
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

  private struct Lease {
    internal ulong Generation;
    internal bool Active;
    internal AccessKind Kind;
  }
}
