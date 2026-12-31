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

  /// <summary>Whether a component of its entities names others that belong to them.</summary>
  internal bool HasLinks { get; init; }

  /// <summary>Whether its entities were destroyed, and have only cleanup components left.</summary>
  internal bool IsAwaitingCleanup { get; init; }

  /// <summary>
  ///   Finds where new entities have the data of a component. Fails for a tag, for a buffer, and for a component that they
  ///   do not have.
  /// </summary>
  internal ColumnLayout RequireValueColumn(RegisteredComponent component) {
    if (component.IsTag) {
      throw new InvalidOperationException("Tags have no data storage.");
    }

    return component.IsBuffer ? throw RegisteredComponent.BufferUsedAsValue() : RequireNewColumn(component.Id);
  }

  /// <summary>Finds where new entities have a component with data. Fails for one that they do not have.</summary>
  internal ColumnLayout RequireNewColumn(ComponentTypeId id)
    => Layout.TryGetColumn(id, out var column)
      ? column
      : throw new InvalidOperationException("The new entities do not have the component.");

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
