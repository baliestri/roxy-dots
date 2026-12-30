// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.InteropServices;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.QueryOperations;

/// <summary>Every kind of change, by name: through a query, for one entity, and the filters that make it valid.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct OperationChange(
  Action<World, PreparedQuery> ByQuery,
  Action<World, Entity> ByEntity,
  Func<QueryBuilder, QueryBuilder> Guard) {
  private readonly static Dictionary<string, OperationChange> _all = new(StringComparer.Ordinal) {
    ["Destroy"] = new OperationChange(static (world, query) => world.Destroy(query),
      static (world, entity) => world.Destroy(entity),
      static query => query.None<AwaitingCleanup>()),
    ["Add tag"] = Add<Player>(),
    ["Add Position"] = AddValue(new Position(new Vector3(7, 8, 9))),
    ["Add default Health"] = Add<Health>(),
    ["Add Stunned"] = AddValue(new Stunned(2.5f)),
    ["Add Visible"] = Add<Visible>(),
    ["Add Sound"] = AddValue(new Sound(77)),
    ["Add empty buffer"] = Add<Item>(),
    ["Add inline buffer"] = AddItems(3),
    ["Add full inline buffer"] = AddItems(INLINE_ITEMS),
    ["Add outside buffer"] = AddItems(20),
    ["Remove Health"] = Remove<Health>(),
    ["Remove tag"] = Remove<Player>(),
    ["Remove Stunned"] = Remove<Stunned>(),
    ["Remove buffer"] = Remove<Item>(),
    ["Remove Body"] = Remove<Body>(),
    ["Remove cleanup buffer"] = Remove<Voice>()
  };

  internal static IEnumerable<string> Names => _all.Keys;

  internal static OperationChange Get(string name)
    => _all[name];

  internal static PreparedQuery Prepare(World world, string selection, string change, bool guarded)
    => OperationQueries.Prepare(world, selection, guarded ? _all[change].Guard : static query => query);

  /// <summary>Applies the change to each entity, and returns whether none refused it.</summary>
  internal bool TryApply(World world, IEnumerable<Entity> entities) {
    try {
      foreach (var entity in entities) ByEntity(world, entity);
      return true;
    }
    catch (InvalidOperationException) {
      return false;
    }
  }

  private static OperationChange Add<T>() where T : unmanaged, IComponent
    => new(static (world, query) => world.Add<T>(query), static (world, entity) => world.Add<T>(entity),
      static query => query.None<T>().None<AwaitingCleanup>());

  private static OperationChange AddValue<T>(T value) where T : unmanaged, IComponent
    => new((world, query) => world.Add(query, in value), (world, entity) => world.Add(entity, in value),
      static query => query.None<T>().None<AwaitingCleanup>());

  private static OperationChange AddItems(int count)
    => new((world, query) => world.AddBuffer(query, Items(count)),
      (world, entity) => world.AddBuffer(entity, Items(count)),
      static query => query.None<Item>().None<AwaitingCleanup>());

  private static OperationChange Remove<T>() where T : unmanaged, IComponent
    => new(static (world, query) => world.Remove<T>(query), static (world, entity) => world.Remove<T>(entity),
      static query => query.All<T>());
}
