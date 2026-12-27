// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Registration;

internal sealed class ResourceRegistry {
  private readonly Dictionary<string, RegisteredResource> _byName;
  private readonly RegisteredResource[] _items;
  private readonly SavedTypeResolver<RegisteredResource> _saved;

  internal ResourceRegistry(IEnumerable<RegisteredResource> resources, FormerNames? formerNames = null) {
    _items = [.. resources];
    _byName = new Dictionary<string, RegisteredResource>(_items.Length, StringComparer.Ordinal);
    foreach (var item in _items) _byName.Add(item.DisplayName, item);

    _saved = new SavedTypeResolver<RegisteredResource>(_items, formerNames ?? new FormerNames("resource"));
  }

  internal static ResourceRegistry Empty { get; } = new([]);

  internal ReadOnlySpan<RegisteredResource> Items => _items;

  /// <summary>Finds what a resource of a snapshot becomes, and fails when nothing was declared for it.</summary>
  internal RestoredType<RegisteredResource> ResolveSaved(in SavedSchema saved)
    => _saved.Resolve(in saved, _byName.TryGetValue(saved.Name, out var registered) ? registered : null);
}
