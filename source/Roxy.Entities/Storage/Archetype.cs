// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

// Task 8 adds the chunk occupancy part without introducing descriptors here.
// ReSharper disable once PartialTypeWithSinglePart
internal sealed partial class Archetype {
  internal Archetype(uint id, ArchetypeSignature signature, ChunkLayout layout) {
    Id = id;
    Signature = signature;
    Layout = layout;
  }

  internal uint Id { get; }
  internal ArchetypeSignature Signature { get; }
  internal ChunkLayout Layout { get; }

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
