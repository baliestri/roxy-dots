// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Identity;
using Roxy.Entities.Memory;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

/// <summary>Owns independent entity storage and explicit access lifetimes.</summary>
public sealed partial class World : IDisposable {
  private readonly AccessCoordinator _access;
  private readonly ArchetypeRegistry _archetypes;
  private readonly ChunkStore _chunks;
  private readonly ComponentRegistry _components;
  private readonly Archetype _emptyArchetype;
  private readonly EntityTable _entities;
  private readonly PreparationFaults _faults;
  private readonly TransitionPlanner _transitions;

  internal World(ComponentRegistry components, INativeAllocator allocator, PreparationFaults? faults) {
    Id = WorldIdIssuer.Shared.Next();
    _components = components;
    _faults = faults ?? new PreparationFaults();
    _entities = new EntityTable(faults: _faults);
    _access = new AccessCoordinator();
    _archetypes = new ArchetypeRegistry(_components, faults: _faults);
    _transitions = new TransitionPlanner(_archetypes, _faults);
    _chunks = new ChunkStore(allocator, _faults);
    _emptyArchetype = _archetypes.GetOrCreate([]);
  }

  public ulong Id { get; }

  public uint EntityCount {
    get
    {
      EnsureAlive();
      return _entities.AliveCount;
    }
  }

  public void Dispose() {
    if (_access.IsDisposed) {
      return;
    }

    _access.MarkDisposed();
    _chunks.Dispose();
  }

  private void EnsureAlive()
    => ObjectDisposedException.ThrowIf(_access.IsDisposed, this);
}
