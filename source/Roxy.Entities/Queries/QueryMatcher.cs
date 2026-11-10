// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Queries;

internal static class QueryMatcher {
  internal static bool Matches(ArchetypeSignature signature, QuerySelector selector)
    => ContainsAll(signature.Ids, selector.All) &&
       (!selector.HasAny || Intersects(signature.Ids, selector.Any)) &&
       !Intersects(signature.Ids, selector.None);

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
