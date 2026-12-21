// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;

namespace Roxy.Entities;

public sealed partial class World {
  /// <summary>
  ///   The version of the most recent acquisition that could write. While such an acquisition is active, it is the
  ///   version every write is stamped with.
  /// </summary>
  internal ulong ChangeVersion => _access.ChangeVersion;

  /// <summary>The change version of a held acquisition, which is what it stamps and what a query remembers.</summary>
  internal ulong VersionOf(AccessToken token)
    => _access.VersionOf(token);

  /// <summary>The change version of the column of <typeparamref name="T" /> in the chunk that holds the entity.</summary>
  internal ulong GetColumnVersion<T>(Entity entity) where T : unmanaged, IComponent {
    var location = RequireLocation(entity);
    var component = _components.Resolve<T>();
    var chunk = _chunks.Resolve(location.ChunkId);
    var layout = chunk.Archetype.Layout;
    if (!chunk.Archetype.Contains(component.Id)) {
      throw new InvalidOperationException("Component is absent.");
    }

    if (!component.IsTag) {
      return chunk.GetVersion(layout.GetColumn(component.Id));
    }

    // A tag only has a version when it can be disabled: its state is all that can change.
    return layout.TryGetEnableColumn(component.Id, out var bits)
      ? chunk.GetVersion(bits)
      : throw new InvalidOperationException("Tag has no data storage and cannot be disabled.");
  }
}
