// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Access;

/// <summary>
///   A batch of a World, open until disposed. Disposing a copy of an older batch does not close a newer one, and
///   disposing twice does nothing. The default value belongs to no World and closes nothing.
/// </summary>
internal readonly struct AccessBatch(AccessCoordinator? coordinator, int identity) : IDisposable {
  public void Dispose()
    => coordinator?.CloseBatch(identity);
}
