// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Queries;

internal sealed class QueryPlan {
  private readonly List<QueryArchetypeBinding> _bindings = [];
  private readonly QueryRegistry _owner;

  internal QueryPlan(QueryRegistry owner, int id, QueryDefinition definition) {
    _owner = owner;
    Id = id;
    Definition = definition;
    Bindings = _bindings.AsReadOnly();
  }

  internal int Id { get; }
  internal QueryDefinition Definition { get; }
  internal IReadOnlyList<QueryArchetypeBinding> Bindings { get; }

  internal void EnsureBindingCapacity(int capacity) {
    var before = _bindings.Capacity;
    _bindings.EnsureCapacity(capacity);
    if (_bindings.Capacity != before) {
      _owner.OnGrowth();
    }
  }

  // Preparation has already validated counts and reserved all required capacity.
  internal void PublishBinding(QueryArchetypeBinding binding)
    => _bindings.Add(binding);
}
