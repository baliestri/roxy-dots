// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;
using Roxy.Entities.Resources;

namespace Roxy.Entities.Serialization;

/// <summary>What one restore does to the handles inside the data: the caller's remapper, then the registered mappers.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly struct SnapshotReferences(SnapshotOptions? options, ulong sourceWorldId, ulong targetWorldId) {
  private readonly bool _mapsReferences = options?.MapEntityReferences ?? true;
  private readonly IEntityRemapper? _remapper = options?.EntityRemapper;

  internal bool HasRemapper => _remapper is not null;

  /// <summary>Changes consecutive values of a component: those of a column, or the elements of one buffer.</summary>
  internal void ApplyToValues(in RegisteredComponent component, Span<byte> values, int count, int stride) {
    // The remapper sees the bytes as they were saved; the mappers only change handles it left on the source.
    _remapper?.RemapComponent(component.DisplayName, values, count, stride, sourceWorldId, targetWorldId);
    if (_mapsReferences) {
      component.References?.MapColumn(values, new EntityReferenceMap(sourceWorldId, targetWorldId));
    }
  }

  internal void RemapResource(in RegisteredResource resource, Span<byte> value)
    => _remapper?.RemapResource(resource.DisplayName, value, sourceWorldId, targetWorldId);

  internal void MapStoredResource(in RegisteredResource resource, ResourceStore store) {
    if (_mapsReferences) {
      resource.References?.MapResource(store, new EntityReferenceMap(sourceWorldId, targetWorldId));
    }
  }
}
