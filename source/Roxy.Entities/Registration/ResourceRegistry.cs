// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Registration;

internal sealed class ResourceRegistry {
  private readonly Dictionary<string, RegisteredResource> _byName;
  private readonly RegisteredResource[] _items;

  internal ResourceRegistry(IEnumerable<RegisteredResource> resources) {
    _items = [.. resources];
    _byName = new Dictionary<string, RegisteredResource>(_items.Length, StringComparer.Ordinal);
    foreach (var item in _items) _byName.Add(item.DisplayName, item);
  }

  internal static ResourceRegistry Empty { get; } = new([]);

  internal ReadOnlySpan<RegisteredResource> Items => _items;

  internal bool TryResolve(string displayName, out RegisteredResource resource)
    => _byName.TryGetValue(displayName, out resource);
}
