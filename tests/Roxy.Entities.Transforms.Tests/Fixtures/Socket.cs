// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Transforms.Tests.Fixtures;

/// <summary>A cleanup component of the application, which outlives its entity until the application removes it.</summary>
[Component]
internal struct Socket : ICleanupComponent {
  internal int Handle;
}
