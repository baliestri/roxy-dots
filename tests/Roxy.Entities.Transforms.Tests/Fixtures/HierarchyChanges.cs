// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Transforms.Tests.Fixtures;

/// <summary>The same changes, made on the World at once or recorded and played back when it is disposed.</summary>
internal sealed class HierarchyChanges(World world, bool recorded) : IDisposable {
  private readonly CommandBuffer _commands = world.CreateCommandBuffer();

  public void Dispose() {
    var result = _commands.Playback();
    _commands.Dispose();
    Assert.True(result.Succeeded);
  }

  internal void Attach(Entity child, Entity parent) {
    if (recorded) {
      _commands.Add(child, new Parent { Value = parent });
    }
    else {
      world.Add(child, new Parent { Value = parent });
    }
  }

  internal void Move(Entity child, Entity parent) {
    if (recorded) {
      _commands.Set(child, new Parent { Value = parent });
      return;
    }

    using var write = world.Write();
    write.Set(child, new Parent { Value = parent });
  }

  internal void Detach(Entity child) {
    if (recorded) {
      _commands.Remove<Parent>(child);
    }
    else {
      world.Remove<Parent>(child);
    }
  }

  internal void Destroy(Entity entity) {
    if (recorded) {
      _commands.Destroy(entity);
    }
    else {
      world.Destroy(entity);
    }
  }
}
