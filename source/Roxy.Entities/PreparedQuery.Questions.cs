// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Queries;

namespace Roxy.Entities;

public sealed partial class PreparedQuery {
  /// <summary>
  ///   Counts the entities a traversal that began now would select, with change filters and disabled components. Asking
  ///   does not count as a traversal. Fails while the World is being written or changed.
  /// </summary>
  [SuppressMessage("ReSharper", "ForCanBeConvertedToForeach",
    Justification = "Enumerating the bindings through their interface would allocate.")]
  public int Count() {
    var token = _owner.AcquireQuestion(Plan);
    try {
      var count = 0;
      for (var index = 0; index < Plan.Bindings.Count; index++) {
        var binding = Plan.Bindings[index];
        foreach (var chunk in binding.Archetype.Chunks)
          if (binding.IsChanged(chunk, LastTraversal)) {
            count = checked(count + binding.CountMatches(chunk));
          }
      }

      return count;
    }
    finally {
      _owner.Release(token);
    }
  }

  /// <summary>
  ///   Whether a traversal that began now would select nothing. It stops at the first entity, and follows the rules of
  ///   <see cref="Count" />.
  /// </summary>
  public bool IsEmpty() {
    var token = _owner.AcquireQuestion(Plan);
    try {
      return !new QueryCursor(Plan, LastTraversal).MoveNext();
    }
    finally {
      _owner.Release(token);
    }
  }

  /// <summary>
  ///   Returns the only entity a traversal that began now would select. Throws <see cref="InvalidOperationException" />
  ///   when it would select none or more than one, and otherwise follows the rules of <see cref="Count" />.
  /// </summary>
  public Entity Single() {
    var token = _owner.AcquireQuestion(Plan);
    try {
      var cursor = new QueryCursor(Plan, LastTraversal);
      if (!cursor.MoveNext()) {
        throw new InvalidOperationException("The query selects no entity.");
      }

      // The cursor stops only at chunks that have a selected row.
      var binding = cursor.CurrentBinding;
      var chunk = cursor.CurrentChunk;
      var row = binding.FindMatch(chunk, 0);
      return binding.FindMatch(chunk, row + 1) < chunk.Count || cursor.MoveNext()
        ? throw new InvalidOperationException("The query selects more than one entity.")
        : chunk.ReadEntity(row);
    }
    finally {
      _owner.Release(token);
    }
  }
}
