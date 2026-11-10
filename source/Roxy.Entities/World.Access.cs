// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;

namespace Roxy.Entities;

public sealed partial class World {
  public ReadScope Read() {
    EnsureAlive();
    return new ReadScope(this, _access.Acquire(AccessKind.Read));
  }

  public WriteScope Write() {
    EnsureAlive();
    return new WriteScope(this, _access.Acquire(AccessKind.Write));
  }

  internal void Release(AccessToken token)
    => _access.Release(token);
}
