// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Identity;
using Roxy.Entities.Memory;
using Roxy.Entities.Queries;
using Roxy.Entities.Registration;
using Roxy.Entities.Resources;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

/// <summary>Owns independent entity storage and explicit access lifetimes.</summary>
public sealed partial class World : IDisposable {
  private readonly AccessCoordinator _access;
  private readonly ArchetypeRegistry _archetypes;
  private readonly ChunkStore _chunks;
  private readonly ComponentRegistry _components;
  private readonly CreationPlanner _creations;
  private readonly Archetype _emptyArchetype;
  private readonly EntityTable _entities;
  private readonly PreparationFaults _faults;
  private readonly QueryRegistry _queries;
  private readonly ResourceRegistry _registeredResources;
  private readonly ResourceStore _resources;
  private readonly TransitionPlanner _transitions;

  // The entities that were destroyed and still have cleanup components. The entity table counts them as alive.
  private uint _awaitingCleanupCount;

  internal World(ComponentRegistry components, INativeAllocator allocator, PreparationFaults? faults,
    WorkerPool? workers = null, ResourceRegistry? registeredResources = null) {
    Id = WorldIdIssuer.Shared.Next();
    Workers = workers;
    _components = components;
    _registeredResources = registeredResources ?? ResourceRegistry.Empty;
    faults ??= new PreparationFaults();
    _faults = faults;
    _entities = new EntityTable(faults: faults);
    _access = new AccessCoordinator();
    _queries = new QueryRegistry(_components, faults);
    _archetypes = new ArchetypeRegistry(_components, faults: faults, queries: _queries);
    _transitions = new TransitionPlanner(_archetypes, faults);
    _creations = new CreationPlanner(_archetypes, faults);
    _chunks = new ChunkStore(allocator, faults);
    _reservedBuffers = new BufferReservations(_chunks.Buffers);
    _resources = new ResourceStore(allocator);
    _emptyArchetype = _archetypes.GetOrCreate([]);
  }

  /// <summary>
  ///   Identifies this World in the entities it creates. It is unique within the process and never zero.
  /// </summary>
  public ulong Id { get; }

  /// <summary>The pool of the runtime that created this World, or null. Disposing the World leaves it alone.</summary>
  internal WorkerPool? Workers { get; }

  /// <summary>
  ///   The number of living entities. The ones that await cleanup are in
  ///   <see cref="WorldStatistics.AwaitingCleanupCount" />.
  /// </summary>
  public uint EntityCount {
    get
    {
      EnsureAlive();
      return _entities.AliveCount - _awaitingCleanupCount;
    }
  }

  /// <summary>Releases the native storage. Entities and scopes of this World cannot be used afterwards.</summary>
  public void Dispose() {
    if (_access.IsDisposed) {
      return;
    }

    _access.MarkDisposed();
    _staging?.Dispose();
    _chunks.Dispose();
    _resources.Dispose();
  }

  /// <summary>
  ///   Whether the entity belongs to this World and is alive. Handles of other Worlds are accepted. A destroyed entity is
  ///   not alive, even while it has cleanup components; see <see cref="IsAwaitingCleanup" />.
  /// </summary>
  public bool Exists(Entity entity) {
    EnsureAlive();
    return entity.WorldId == Id && _entities.TryLocate(entity.Index, entity.Generation, out var location) &&
           (_awaitingCleanupCount == 0 || !_chunks.Resolve(location.ChunkId).Archetype.IsAwaitingCleanup);
  }

  /// <summary>
  ///   Whether the entity belongs to this World and was destroyed, but still has cleanup components. It is freed when the
  ///   last one is removed. Handles of other Worlds are accepted.
  /// </summary>
  public bool IsAwaitingCleanup(Entity entity) {
    EnsureAlive();
    return _awaitingCleanupCount != 0 && entity.WorldId == Id &&
           _entities.TryLocate(entity.Index, entity.Generation, out var location) &&
           _chunks.Resolve(location.ChunkId).Archetype.IsAwaitingCleanup;
  }

  internal EntityLocation RequireLocation(Entity entity) {
    EnsureAlive();
    if (entity.WorldId == 0 ||
        entity.Generation == 0) {
      throw new InvalidOperationException("Entity handle is invalid.");
    }

    if (entity.WorldId != Id) {
      throw new ArgumentException("Entity belongs to another World.", nameof(entity));
    }

    if (!_entities.TryLocate(entity.Index, entity.Generation, out var location)) {
      throw NotAlive();
    }

    return location;
  }

  /// <summary>
  ///   The error of a destroyed entity. One that awaits cleanup gives it too, for everything but the cleanup components
  ///   it still has.
  /// </summary>
  private static InvalidOperationException NotAlive()
    => new("Entity is not alive.");

  private void EnsureAlive()
    => ObjectDisposedException.ThrowIf(_access.IsDisposed, this);
}
