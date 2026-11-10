// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Queries;

namespace Roxy.Entities;

public sealed partial class World {
  internal QueryPlan PrepareQuery(QueryDefinition definition) {
    EnsureAlive();
    var token = _access.Acquire(AccessKind.Structural);
    try {
      return _queries.Prepare(definition, _archetypes.Archetypes);
    }
    finally {
      _access.Release(token);
    }
  }
}
