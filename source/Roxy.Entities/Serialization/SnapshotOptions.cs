// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Serialization;

/// <summary>Configures binary snapshot serialization and restoration behavior.</summary>
public sealed class SnapshotOptions {
  /// <summary>Gets whether registered resources are written to or restored from the snapshot. Defaults to true.</summary>
  public bool IncludeResources { get; init; } = true;

  /// <summary>Gets an optional remapper that patches embedded <see cref="Entity" /> handles during restore.</summary>
  public IEntityRemapper? EntityRemapper { get; init; }

  /// <summary>
  ///   Gets whether a restore makes the <see cref="Entity" /> handles inside components and resources name the target
  ///   <see cref="World" />, using the mappers registered for each type. Runs after <see cref="EntityRemapper" />.
  ///   Defaults to true; writing ignores it.
  /// </summary>
  public bool MapEntityReferences { get; init; } = true;
}
