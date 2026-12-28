// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

internal sealed partial class Archetype {
  internal Archetype(uint id, ArchetypeSignature signature, ChunkLayout layout) {
    Id = id;
    Signature = signature;
    Layout = layout;
  }

  internal uint Id { get; }
  internal ArchetypeSignature Signature { get; }
  internal ChunkLayout Layout { get; }

  /// <summary>Whether destroying an entity leaves something to clean up.</summary>
  internal bool HasCleanup { get; init; }

  /// <summary>Whether its entities were destroyed, and have only cleanup components left.</summary>
  internal bool IsAwaitingCleanup { get; init; }

  internal bool Contains(ComponentTypeId id) {
    var ids = Signature.Ids;
    var lower = 0;
    var upper = ids.Length - 1;
    while (lower <= upper) {
      var middle = lower + (upper - lower) / 2;
      if (ids[middle] == id) {
        return true;
      }

      if (ids[middle].Value < id.Value) {
        lower = middle + 1;
      }
      else {
        upper = middle - 1;
      }
    }

    return false;
  }
}
