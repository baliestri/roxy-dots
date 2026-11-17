// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

internal sealed class ArchetypeSignature : IEquatable<ArchetypeSignature> {
  private readonly int _hashCode;
  private readonly ComponentTypeId[] _ids;

  private ArchetypeSignature(ComponentTypeId[] ids) {
    _ids = ids;
    var hash = new HashCode();
    foreach (var id in ids) hash.Add(id);

    _hashCode = hash.ToHashCode();
  }

  internal ReadOnlySpan<ComponentTypeId> Ids => _ids;

  public bool Equals(ArchetypeSignature? other)
    => other is not null && Ids.SequenceEqual(other.Ids);

  internal static ArchetypeSignature Create(ReadOnlySpan<ComponentTypeId> ids) {
    var canonical = ids.ToArray();
    Array.Sort(canonical, static (left, right) => left.Value.CompareTo(right.Value));
    var count = 0;
    foreach (var id in canonical)
      if (count == 0 ||
          canonical[count - 1] != id) {
        canonical[count++] = id;
      }

    if (count != canonical.Length) {
      Array.Resize(ref canonical, count);
    }

    return new ArchetypeSignature(canonical);
  }

  public override bool Equals(object? obj)
    => obj is ArchetypeSignature other && Equals(other);

  public override int GetHashCode()
    => _hashCode;
}
