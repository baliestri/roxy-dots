// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Serialization;

/// <summary>Configures binary snapshot serialization and restoration behavior.</summary>
public sealed class SnapshotOptions {
  /// <summary>Gets or sets whether registered resources are written to or restored from the snapshot. Defaults to true.</summary>
  public bool IncludeResources { get; set; } = true;

  /// <summary>Gets or sets an optional remapper that patches embedded <see cref="Entity" /> handles during restore.</summary>
  public IEntityRemapper? EntityRemapper { get; set; }
}
