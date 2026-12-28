// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Queries;

internal static class QueryMatcher {
  /// <summary>
  ///   Whether a query selects from an archetype. One that requires nothing stands for the living entities, so it skips
  ///   the ones that await cleanup; any other sees them, because it asks for something they have.
  /// </summary>
  internal static bool Matches(Archetype archetype, QuerySelector selector)
    => (!archetype.IsAwaitingCleanup || selector.HasAny || selector.All.Length != 0) &&
       Matches(archetype.Signature, selector);

  /// <summary>
  ///   Whether an archetype can hold a selected row. Presence decides here; whether a component that can be
  ///   disabled is enabled is decided row by row, by the binding of the query with the archetype.
  /// </summary>
  internal static bool Matches(ArchetypeSignature signature, QuerySelector selector)
    => ContainsAll(signature.Ids, selector.All) &&
       (!selector.HasAny || Intersects(signature.Ids, selector.Any)) &&
       !Intersects(signature.Ids, selector.Excluding);

  internal static bool ContainsAll(ReadOnlySpan<ComponentTypeId> signature, ReadOnlySpan<ComponentTypeId> required) {
    var found = 0;
    for (var index = 0; index < signature.Length && found < required.Length; index++)
      if (signature[index] == required[found]) {
        found++;
      }
      else if (signature[index].Value > required[found].Value) {
        return false;
      }

    return found == required.Length;
  }

  internal static bool Intersects(ReadOnlySpan<ComponentTypeId> left, ReadOnlySpan<ComponentTypeId> right) {
    var a = 0;
    var b = 0;
    while (a < left.Length &&
           b < right.Length) {
      if (left[a] == right[b]) {
        return true;
      }

      if (left[a].Value < right[b].Value) {
        a++;
      }
      else {
        b++;
      }
    }

    return false;
  }
}
