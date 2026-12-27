// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Registration;

/// <summary>The older names declared for the components or the resources of a runtime, and the names it drops.</summary>
internal sealed class FormerNames(string kind) {
  private readonly HashSet<string> _dropped = new(StringComparer.Ordinal);
  private readonly Dictionary<string, List<FormerType>> _types = new(StringComparer.Ordinal);

  /// <summary>"component" or "resource", for the errors.</summary>
  internal string Kind => kind;

  internal IReadOnlyDictionary<string, List<FormerType>> Types => _types;

  internal IReadOnlySet<string> Dropped => _dropped;

  internal void Add(string name, in FormerType type) {
    ArgumentException.ThrowIfNullOrWhiteSpace(name);
    if (!_types.TryGetValue(name, out var types)) {
      _types.Add(name, types = []);
    }

    foreach (var existing in types)
      if (existing.IsSameAs(in type)) {
        return;
      }

    types.Add(type);
  }

  internal void Drop(string name) {
    ArgumentException.ThrowIfNullOrWhiteSpace(name);
    _dropped.Add(name);
  }
}
