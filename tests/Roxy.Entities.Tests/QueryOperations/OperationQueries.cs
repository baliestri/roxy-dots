// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.QueryOperations;

/// <summary>Queries with every kind of term, by name so that a theory can list them.</summary>
internal static class OperationQueries {
  private readonly static Dictionary<string, Func<QueryBuilder, QueryBuilder>> _all = new(StringComparer.Ordinal) {
    ["nothing"] = static query => query,
    ["All Health"] = static query => query.All<Health>(),
    ["Read Position, None Player"] = static query => query.Read<Position>().None<Player>(),
    ["Any Health Player"] = static query => query.Any<Health>().Any<Player>(),
    ["OptionalRead Health"] = static query => query.OptionalRead<Health>(),
    ["All Stunned"] = static query => query.All<Stunned>(),
    ["None Stunned"] = static query => query.None<Stunned>(),
    ["All Health, None Stunned"] = static query => query.All<Health>().None<Stunned>(),
    ["Any Stunned Visible"] = static query => query.Any<Stunned>().Any<Visible>(),
    ["Any Stunned Player"] = static query => query.Any<Stunned>().Any<Player>(),
    ["All Stunned, None Visible"] = static query => query.All<Stunned>().None<Visible>(),
    ["All Stunned Visible"] = static query => query.All<Stunned>().All<Visible>(),
    ["Changed Health"] = static query => query.Changed<Health>(),
    ["Changed Visible"] = static query => query.Changed<Visible>(),
    ["All Body"] = static query => query.All<Body>(),
    ["All Body, None AwaitingCleanup"] = static query => query.All<Body>().None<AwaitingCleanup>(),
    ["All Body AwaitingCleanup"] = static query => query.All<Body>().All<AwaitingCleanup>(),
    ["All Item"] = static query => query.All<Item>(),
    ["None Item Voice"] = static query => query.None<Item>().None<Voice>()
  };

  internal static IEnumerable<string> Names => _all.Keys;

  internal static PreparedQuery Prepare(World world, string name)
    => _all[name](world.Query()).Prepare();

  /// <summary>Prepares a selection with more filters.</summary>
  internal static PreparedQuery Prepare(World world, string name, Func<QueryBuilder, QueryBuilder> filter)
    => filter(_all[name](world.Query())).Prepare();
}
