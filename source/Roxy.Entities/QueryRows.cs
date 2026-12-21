// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Queries;

namespace Roxy.Entities;

/// <summary>
///   A set of rows of one chunk, taken once per chunk and asked row by row: the rows a query selects, or the rows
///   in which a component is enabled. Access is validated when the set is taken, not on every row, so like a span
///   it must not be used after the acquisition it came from ends.
/// </summary>
public readonly unsafe ref struct QueryRows {
  private readonly QueryArchetypeBinding? _binding;
  private readonly int _count;
  private readonly Kind _kind;
  private readonly byte* _bits;

  private QueryRows(Kind kind, int count, byte* bits, QueryArchetypeBinding? binding) {
    _kind = kind;
    _count = count;
    _bits = bits;
    _binding = binding;
  }

  /// <summary>Whether the row belongs to the set. The row must be one of the chunk the set was taken from.</summary>
  public bool Contains(int row) {
    if ((uint)row >= (uint)_count) {
      throw new ArgumentOutOfRangeException(nameof(row), row, "Row is outside the chunk.");
    }

    return _kind switch {
      Kind.Every => true,
      Kind.Bits => (_bits[row >> 3] & 1 << (row & 7)) != 0,
      Kind.Terms => _binding!.Matches(_bits, row),
      var _ => false
    };
  }

  /// <summary>Every row of the chunk: a query without terms that depend on the row.</summary>
  internal static QueryRows Every(int count)
    => new(Kind.Every, count, null, null);

  /// <summary>No row of the chunk: a component its entities do not have.</summary>
  internal static QueryRows None(int count)
    => new(Kind.None, count, null, null);

  /// <summary>The rows whose bit is set in one bit column, given by its address.</summary>
  internal static QueryRows Bits(int count, byte* column)
    => new(Kind.Bits, count, column, null);

  /// <summary>The rows that satisfy several terms of a binding, evaluated over the payload of the chunk.</summary>
  internal static QueryRows Terms(int count, byte* payload, QueryArchetypeBinding binding)
    => new(Kind.Terms, count, payload, binding);

  // The default value belongs to no chunk and contains nothing.
  private enum Kind {
    None,
    Every,
    Bits,
    Terms
  }
}
