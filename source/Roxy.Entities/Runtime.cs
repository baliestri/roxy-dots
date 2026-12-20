// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Diagnostics;
using Roxy.Entities.Memory;
using Roxy.Entities.Registration;

namespace Roxy.Entities;

/// <summary>Owns a closed, independent domain of component metadata.</summary>
public sealed class Runtime {
  internal Runtime(ComponentRegistry components, WorkerPool? workers = null, ResourceRegistry? resources = null) {
    Components = components;
    Workers = workers;
    Resources = resources ?? ResourceRegistry.Empty;
  }

  public ComponentRegistry Components { get; }

  /// <summary>The pool the application lent to this runtime, or null. The runtime does not own it.</summary>
  public WorkerPool? Workers { get; }

  internal ResourceRegistry Resources { get; }

  public World CreateWorld()
    => CreateWorld(AlignedNativeAllocator.Shared);

  /// <summary>Creates a new world using the specified native allocator.</summary>
  public World CreateWorld(INativeAllocator allocator) {
    ArgumentNullException.ThrowIfNull(allocator);
    return CreateWorld(allocator, null);
  }

  internal World CreateWorld(INativeAllocator allocator, PreparationFaults? faults)
    => new(Components, allocator, faults, Workers, Resources);
}
