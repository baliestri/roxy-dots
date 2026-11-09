// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>Owns a closed, independent domain of component metadata.</summary>
public sealed class Runtime {
  internal Runtime(ComponentRegistry components)
    => Components = components;

  public ComponentRegistry Components { get; }
}
