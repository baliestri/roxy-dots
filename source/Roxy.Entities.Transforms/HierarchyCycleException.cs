// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Transforms;

/// <summary>
///   Thrown by <see cref="TransformSystem" /> when an entity is its own ancestor. The run changed nothing, and every run
///   throws until a <see cref="Parent" /> of the cycle is set to another entity or removed.
/// </summary>
public sealed class HierarchyCycleException : InvalidOperationException {
  internal HierarchyCycleException(Entity[] entities)
    : base("A cycle in the hierarchy makes an entity its own ancestor: " +
           $"{string.Join(" -> ", entities.Select(static entity => $"{entity.Index}:{entity.Generation}"))}. " +
           "Each entity, given as index and generation, is a child of the next one.")
    => Entities = entities;

  /// <summary>
  ///   The entities of the cycle. Each one is a child of the next, and the last is the first again. An entity that is its
  ///   own parent gives the shortest cycle.
  /// </summary>
  public IReadOnlyList<Entity> Entities { get; }
}
