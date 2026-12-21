// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections;
using System.Collections.Immutable;

namespace Roxy.Entities.CodeAnalysis.Models;

/// <summary>An immutable array compared element by element, so incremental steps can cache models that hold it.</summary>
internal readonly struct EquatableArray<T>(ImmutableArray<T> items) : IEquatable<EquatableArray<T>>, IEnumerable<T>
  where T : IEquatable<T> {
  internal int Count => Items.Length;

  internal T this[int index] => Items[index];

  // A default instance behaves as an empty array.
  private ImmutableArray<T> Items => items.IsDefault ? ImmutableArray<T>.Empty : items;

  public bool Equals(EquatableArray<T> other)
    => Items.AsSpan().SequenceEqual(other.Items.AsSpan());

  public override bool Equals(object? obj)
    => obj is EquatableArray<T> other && Equals(other);

  public override int GetHashCode() {
    var hash = 17;
    foreach (var item in Items) hash = unchecked(hash * 31 + item.GetHashCode());
    return hash;
  }

  public ImmutableArray<T>.Enumerator GetEnumerator()
    => Items.GetEnumerator();

  IEnumerator<T> IEnumerable<T>.GetEnumerator()
    => ((IEnumerable<T>)Items).GetEnumerator();

  IEnumerator IEnumerable.GetEnumerator()
    => ((IEnumerable)Items).GetEnumerator();
}
