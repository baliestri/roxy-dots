// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Access;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

public sealed partial class World {
  /// <summary>
  ///   Adds a buffer with a copy of <paramref name="elements" />. Fails, changing nothing, when the entity already has
  ///   it, when memory runs out, or while any access is active. <see cref="Add{T}(Entity)" /> adds an empty one.
  /// </summary>
  public void AddBuffer<T>(Entity entity, ReadOnlySpan<T> elements) where T : unmanaged, IBufferElement {
    EnsureAlive();
    var token = _access.Acquire(AccessKind.Structural);
    try {
      RequireLocation(entity);
      AddBufferUnderAccess(token, entity, _components.Resolve<T>(), MemoryMarshal.AsBytes(elements));
    }
    finally {
      _access.Release(token);
    }
  }

  /// <summary>Finds a buffer of an entity that a scope reads or writes. Writing stamps its column.</summary>
  internal nint GetBuffer<T>(AccessToken token, Entity entity, AccessKind kind, out int inlineCapacity)
    where T : unmanaged, IBufferElement {
    var chunk = ResolveComponent<T>(token, entity, kind, out var component, out var row);
    if (!chunk.Archetype.Layout.TryGetColumn(component.Id, out var column)) {
      throw chunk.Archetype.IsAwaitingCleanup
        ? NotAlive()
        : new InvalidOperationException("Component is absent or has no data storage.");
    }

    if (kind == AccessKind.Write) {
      chunk.Stamp(column, _access.VersionOf(token));
    }

    inlineCapacity = component.InlineCapacity;
    return chunk.AddressOf(column, row);
  }

  /// <summary>Moves a buffer to memory with more room, for a holder of write or exclusive access.</summary>
  internal unsafe void GrowBuffer(AccessToken token, BufferHeader* header, int elementSize, int inlineCapacity,
    long required, ReadOnlySpan<byte> appended) {
    EnsureAlive();
    _access.EnsureCanWrite(token);
    _chunks.Buffers.Grow(header, elementSize, inlineCapacity, required, appended);
  }

  /// <summary>
  ///   Gives back the spare room of a buffer that is outside its chunk, for a holder of write or exclusive access.
  /// </summary>
  internal unsafe void TrimBuffer(AccessToken token, BufferHeader* header, int elementSize, int inlineCapacity) {
    EnsureAlive();
    _access.EnsureCanWrite(token);
    _chunks.Buffers.Trim(header, elementSize, inlineCapacity);
  }

  /// <summary>
  ///   Replaces the elements of a buffer of an entity, or adds to its end. The elements must not come from a buffer of
  ///   this World. The entity stays where it is.
  /// </summary>
  private unsafe void ChangeBufferUnderAccess(AccessToken token, Entity entity, RegisteredComponent component,
    ReadOnlySpan<byte> elements, bool append) {
    _access.EnsureActive(token, AccessKind.Structural);
    var location = RequireLocation(entity);
    var chunk = _chunks.Resolve(location.ChunkId);
    var column = chunk.Archetype.Layout.GetColumn(component.Id);
    var header = (BufferHeader*)chunk.AddressOf(column, checked((int)location.Row));
    if (append) {
      _chunks.Buffers.Append(header, component.ElementSize, component.InlineCapacity, elements);
    }
    else {
      _chunks.Buffers.Replace(header, component.ElementSize, component.InlineCapacity, elements);
    }

    chunk.Stamp(column, ChangeVersion);
  }

  private unsafe void AddBufferUnderAccess(AccessToken token, Entity entity, RegisteredComponent component,
    ReadOnlySpan<byte> elements) {
    _access.EnsureActive(token, AccessKind.Structural);
    var location = RequireLocation(entity);
    var source = _chunks.Resolve(location.ChunkId);
    if (source.Archetype.IsAwaitingCleanup) {
      throw NotAlive();
    }

    var plan = _transitions.Add(source.Archetype, component);
    var header = default(BufferHeader);
    var published = false;
    try {
      // The elements may come from a buffer of this entity, so they are copied before its row moves.
      var inline = elements.Length <= (long)component.InlineCapacity * component.ElementSize;
      if (!inline) {
        _chunks.Buffers.Create(&header, component.ElementSize, elements);
      }

      using var append = _chunks.PrepareAppend(plan.Destination);
      _chunks.PrepareRemoval(source);
      CopyShared(plan, source, checked((int)location.Row), append);
      var row = (BufferHeader*)append.Chunk.AddressOf(plan.Destination.Layout.GetColumn(component.Id), append.Row);
      *row = header;
      if (inline) {
        row->Length = elements.Length / component.ElementSize;
        elements.CopyTo(new Span<byte>(row + 1, elements.Length));
      }

      published = true;
      PublishMigration(entity, location, source, append);
    }
    finally {
      if (!published) {
        _chunks.Buffers.Release(&header, component.ElementSize);
      }
    }
  }
}
