// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;

namespace Roxy.Entities;

public sealed partial class World {
  /// <summary>
  ///   Creates the resource of type <typeparamref name="T" /> or replaces its value with a shallow copy of
  ///   <paramref name="value" />. A World keeps at most one resource per type, in native memory it owns. Requires
  ///   no active access, so a reference borrowed from a scope stays valid until that scope ends.
  /// </summary>
  public void SetResource<T>(in T value) where T : unmanaged {
    EnsureAlive();
    var token = _access.Acquire(AccessKind.Structural);
    try {
      _resources.Set(in value);
    }
    finally {
      _access.Release(token);
    }
  }

  /// <summary>Removes the resource and frees its memory. Returns false when it did not exist.</summary>
  public bool RemoveResource<T>() where T : unmanaged {
    EnsureAlive();
    var token = _access.Acquire(AccessKind.Structural);
    try {
      return _resources.Remove<T>();
    }
    finally {
      _access.Release(token);
    }
  }

  /// <summary>Whether the resource exists. It borrows nothing and is allowed during any access.</summary>
  public bool HasResource<T>() where T : unmanaged {
    EnsureAlive();
    return _resources.Contains<T>();
  }

  /// <summary>Borrows the resource under an active acquisition of at least <paramref name="requiredKind" />.</summary>
  internal ref T GetResource<T>(AccessToken token, AccessKind requiredKind) where T : unmanaged {
    EnsureAlive();
    _access.EnsureActive(token, requiredKind);
    _access.Claim(token, typeof(T), requiredKind != AccessKind.Read);
    return ref _resources.Get<T>();
  }
}
