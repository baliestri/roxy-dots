// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;

namespace Roxy.Entities;

/// <summary>An exclusive write acquisition. Copies share the same generational lifetime.</summary>
public readonly ref struct WriteScope {
  private readonly World? _owner;
  private readonly AccessToken _token;

  internal WriteScope(World owner, AccessToken token) {
    _owner = owner;
    _token = token;
  }

  public void Dispose()
    => _owner?.Release(_token);
}
