// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Transforms;

/// <summary>
///   A query with a change filter, and the same one without it, for the run after one that did not finish: what that one
///   already saw counts as seen, although nothing was done about it.
/// </summary>
internal sealed class ChangeQuery(PreparedQuery changed, PreparedQuery everything) {
  internal PreparedQuery Select(bool all)
    => all ? everything : changed;
}
