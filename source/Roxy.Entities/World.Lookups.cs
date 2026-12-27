// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Access;
using Roxy.Entities.Queries;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

public sealed partial class World {
  internal bool LookupHas(AccessToken token, QueryLookupEntry lookup, Entity entity)
    => TryLocate(token, AccessKind.Read, entity, out var chunk, out var row) &&
       chunk.Archetype.Contains(lookup.Id) && IsEnabled(chunk, lookup, row);

  /// <summary>The address of the component of an entity, or zero when a lookup finds none.</summary>
  internal nint LookupRead(AccessToken token, QueryLookupEntry lookup, Entity entity) {
    if (lookup.IsTag) {
      // An access that ended is reported before what was asked of it.
      EnsureAlive();
      _access.EnsureActive(token, AccessKind.Read);
      throw new InvalidOperationException("Tags have no data storage.");
    }

    return TryLocate(token, AccessKind.Read, entity, out var chunk, out var row) &&
           chunk.Archetype.Layout.TryGetColumn(lookup.Id, out var column) && IsEnabled(chunk, lookup, row)
      ? chunk.AddressOf(column, row)
      : 0;
  }

  /// <summary>Like <see cref="LookupRead" />, for writing: a component that is found is stamped as changed.</summary>
  internal nint LookupWrite(AccessToken token, QueryLookupEntry lookup, Entity entity) {
    if (!TryLocate(token, AccessKind.Write, entity, out var chunk, out var row) ||
        !chunk.Archetype.Layout.TryGetColumn(lookup.Id, out var column) ||
        !IsEnabled(chunk, lookup, row)) {
      return 0;
    }

    chunk.Stamp(column, _access.VersionOf(token));
    return chunk.AddressOf(column, row);
  }

  private bool TryLocate(AccessToken token, AccessKind kind, Entity entity,
    [NotNullWhen(true)] out ChunkDescriptor? chunk, out int row) {
    EnsureAlive();
    _access.EnsureActive(token, kind);
    if (entity.WorldId != Id ||
        !_entities.TryLocate(entity.Index, entity.Generation, out var location)) {
      chunk = null;
      row = 0;
      return false;
    }

    chunk = _chunks.Resolve(location.ChunkId);
    row = checked((int)location.Row);
    return true;
  }

  private static bool IsEnabled(ChunkDescriptor chunk, QueryLookupEntry lookup, int row)
    => !lookup.IsEnableable ||
       chunk.Archetype.Layout.TryGetEnableColumn(lookup.Id, out var column) && chunk.IsEnabled(column, row);
}
