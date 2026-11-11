// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

public sealed partial class World {
  internal bool IsEnabled<T>(AccessToken token, Entity entity) where T : unmanaged, IEnableableComponent {
    var chunk = ResolveComponent<T>(token, entity, AccessKind.Read, out var component, out var row);
    return chunk.IsEnabled(RequireEnableColumn(chunk, component), row);
  }

  internal void SetEnabled<T>(AccessToken token, Entity entity, bool enabled)
    where T : unmanaged, IEnableableComponent {
    var chunk = ResolveComponent<T>(token, entity, AccessKind.Write, out var component, out var row);
    var column = RequireEnableColumn(chunk, component);
    chunk.SetEnabled(column, row, enabled);
    // Setting the state counts as a change of the component, whether or not the state is a new one.
    chunk.Stamp(column, ChangeVersion);
  }

  private static EnableColumnLayout RequireEnableColumn(ChunkDescriptor chunk, RegisteredComponent component)
    => chunk.Archetype.Layout.TryGetEnableColumn(component.Id, out var column)
      ? column
      : throw new InvalidOperationException("Component is absent or cannot be disabled.");
}
