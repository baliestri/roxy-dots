// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Diagnostics;
using Roxy.Entities.Memory;

namespace Roxy.Entities;

/// <summary>Owns a closed, independent domain of component metadata.</summary>
public sealed class Runtime {
  internal Runtime(ComponentRegistry components)
    => Components = components;

  public ComponentRegistry Components { get; }

  public World CreateWorld()
    => CreateWorld(AlignedNativeAllocator.Shared);

  internal World CreateWorld(INativeAllocator allocator, PreparationFaults? faults = null)
    => new(Components, allocator, faults);
}
