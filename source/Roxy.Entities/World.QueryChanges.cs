// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Roxy.Entities.Access;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

public sealed partial class World {
  // Only one change can happen at a time, so its lists are kept here and used again.
  private SelectedRows? _selectedRows;

  /// <summary>
  ///   Destroys every entity the query selects, as <see cref="Destroy(Entity)" /> does for one. It destroys all of them
  ///   or, when it throws, none. Counts as a traversal of the query. Fails when the query selects entities that await
  ///   cleanup or while any access is active.
  /// </summary>
  public void Destroy(PreparedQuery query) {
    var token = AcquireChange(query);
    try {
      var selected = Select(query);
      RequireAlive(selected);
      var waiting = 0u;
      foreach (ref var source in selected.Sources)
        if (source.Archetype.HasCleanup) {
          source.Plan = _transitions.Destroy(source.Archetype);
          waiting += (uint)source.Rows;
        }

      selected.Reserve();
      // Nothing from here on allocates or fails.
      selected.Publish();
      Complete(query, token, selected);
      _awaitingCleanupCount += waiting;
    }
    finally {
      EndChange(token);
    }
  }

  /// <summary>
  ///   Adds <typeparamref name="T" /> with its data set to zero bytes, or a tag, to every entity the query selects. It
  ///   changes all of them or, when it throws, none. Counts as a traversal of the query. Fails when any of the entities
  ///   already has it or awaits cleanup, or while any access is active.
  /// </summary>
  public void Add<T>(PreparedQuery query) where T : unmanaged, IComponent
    => AddCore(query, default(T), false);

  /// <summary>
  ///   Adds <typeparamref name="T" /> with a shallow copy of <paramref name="value" /> to every entity the query selects.
  ///   Tags are rejected. Otherwise like <see cref="Add{T}(PreparedQuery)" />.
  /// </summary>
  public void Add<T>(PreparedQuery query, in T value) where T : unmanaged, IComponent
    => AddCore(query, in value, true);

  /// <summary>
  ///   Adds a buffer to every entity the query selects, each with its own copy of <paramref name="elements" />.
  ///   Otherwise like <see cref="Add{T}(PreparedQuery)" />, which adds empty ones.
  /// </summary>
  public void AddBuffer<T>(PreparedQuery query, ReadOnlySpan<T> elements) where T : unmanaged, IBufferElement {
    var token = AcquireChange(query);
    try {
      var component = _components.Resolve<T>();
      var selected = PrepareAddition(query, component);
      var bytes = MemoryMarshal.AsBytes(elements);
      var isInline = bytes.Length <= (long)component.InlineCapacity * component.ElementSize;
      if (!isInline) {
        foreach (ref readonly var source in selected.Sources)
          for (var row = 0; row < source.Rows; row++)
            _reservedBuffers.Add(bytes);
      }

      // Nothing from here on allocates or fails.
      selected.Publish();
      // Before anything moves, because the elements may come from an entity that does.
      WriteBuffers(selected, component, bytes, isInline);
      _reservedBuffers.Commit();
      Complete(query, token, selected);
    }
    finally {
      _reservedBuffers.Cancel();
      EndChange(token);
    }
  }

  /// <summary>
  ///   Removes <typeparamref name="T" /> and its data from every entity the query selects, as
  ///   <see cref="Remove{T}(Entity)" /> does for one. It changes all of them or, when it throws, none. Counts as a
  ///   traversal of the query. Fails when any of the entities lacks it or while any access is active.
  /// </summary>
  public void Remove<T>(PreparedQuery query) where T : unmanaged, IComponent {
    RegisteredComponent.ThrowIfReserved<T>();
    var token = AcquireChange(query);
    try {
      var component = _components.Resolve<T>();
      var selected = Select(query);
      foreach (ref readonly var source in selected.Sources)
        if (!source.Archetype.Contains(component.Id)) {
          throw source.Archetype.IsAwaitingCleanup
            ? SelectsAwaitingCleanup()
            : new InvalidOperationException($"The query selects entities that lack '{component.DisplayName}'.");
        }

      var freed = 0u;
      foreach (ref var source in selected.Sources)
        // The tag and the component that leaves are all it has.
        if (source.Archetype.IsAwaitingCleanup &&
            source.Archetype.Signature.Ids.Length == 2) {
          freed += (uint)source.Rows;
        }
        else {
          source.Plan = _transitions.Remove(source.Archetype, component);
        }

      selected.Reserve();
      // Nothing from here on allocates or fails.
      selected.Publish();
      Complete(query, token, selected);
      _awaitingCleanupCount -= freed;
    }
    finally {
      EndChange(token);
    }
  }

  private void AddCore<T>(PreparedQuery query, in T value, bool supplied) where T : unmanaged, IComponent {
    RegisteredComponent.ThrowIfReserved<T>();
    var token = AcquireChange(query);
    try {
      // The value may alias a World column; copy it before any storage changes.
      var snapshot = value;
      var component = _components.Resolve<T>();
      if (supplied && component.IsBuffer) {
        throw RegisteredComponent.BufferUsedAsValue();
      }

      if (supplied && component.IsTag) {
        throw new InvalidOperationException("Tags have no data storage.");
      }

      var selected = PrepareAddition(query, component);
      // Nothing from here on allocates or fails.
      selected.Publish();
      if (!component.IsTag) {
        WriteValues(selected, component,
          supplied ? MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref snapshot, 1)) : []);
      }

      Complete(query, token, selected);
    }
    finally {
      EndChange(token);
    }
  }

  [SuppressMessage("ReSharper", "ParameterOnlyUsedForPreconditionCheck.Local",
    Justification = "The query is an authorization check: one of another World must fail before access is taken.")]
  private AccessToken AcquireChange(PreparedQuery query) {
    EnsureAlive();
    ArgumentNullException.ThrowIfNull(query);
    return query.BelongsTo(this)
      ? _access.Acquire(AccessKind.Structural)
      : throw new ArgumentException("Query belongs to another World.", nameof(query));
  }

  private SelectedRows Select(PreparedQuery query) {
    var selected = _selectedRows ??= new SelectedRows(_chunks, _entities);
    selected.Select(query.Plan, query.LastTraversal);
    return selected;
  }

  // Checks every entity before any archetype is created for the first of them.
  private SelectedRows PrepareAddition(PreparedQuery query, RegisteredComponent component) {
    var selected = Select(query);
    RequireAlive(selected);
    foreach (ref readonly var source in selected.Sources)
      if (source.Archetype.Contains(component.Id)) {
        throw new InvalidOperationException($"The query selects entities that already have '{component.DisplayName}'.");
      }

    foreach (ref var source in selected.Sources) source.Plan = _transitions.Add(source.Archetype, component);
    selected.Reserve();
    return selected;
  }

  private static void RequireAlive(SelectedRows selected) {
    foreach (ref readonly var source in selected.Sources)
      if (source.Archetype.IsAwaitingCleanup) {
        throw SelectsAwaitingCleanup();
      }
  }

  private static InvalidOperationException SelectsAwaitingCleanup()
    => new("The query selects entities that are not alive, because they await cleanup.");

  private void Complete(PreparedQuery query, AccessToken token, SelectedRows selected) {
    selected.Move(ChangeVersion);
    query.Remember(token);
  }

  // What was published is not reserved anymore, so after a change that succeeded this only clears the lists.
  private void EndChange(AccessToken token) {
    _selectedRows?.Cancel();
    _access.Release(token);
  }

  // Zero bytes when there is no value.
  private static unsafe void WriteValues(SelectedRows selected, RegisteredComponent component,
    ReadOnlySpan<byte> value) {
    foreach (var (chunk, first, count) in selected.Reserved) {
      var address = (void*)chunk.AddressOf(chunk.Archetype.Layout.GetColumn(component.Id), first);
      var rows = new Span<byte>(address, checked(count * component.StorageSize));
      if (value.IsEmpty) {
        rows.Clear();
      }
      else {
        CreationTemplate.Repeat(value, rows);
      }
    }
  }

  private unsafe void WriteBuffers(SelectedRows selected, RegisteredComponent component, ReadOnlySpan<byte> elements,
    bool isInline) {
    var written = 0;
    var header = new BufferHeader { Length = elements.Length / component.ElementSize };
    if (!isInline) {
      header.OutsideCapacity = header.Length;
    }

    foreach (var (chunk, first, count) in selected.Reserved) {
      var address = (byte*)chunk.AddressOf(chunk.Archetype.Layout.GetColumn(component.Id), first);
      for (var row = 0; row < count; row++) {
        var target = (BufferHeader*)(address + (long)row * component.StorageSize);
        *target = header;
        if (isInline) {
          elements.CopyTo(new Span<byte>(target + 1, elements.Length));
        }
        else {
          target->Address = _reservedBuffers.AddressOf(written++);
        }
      }
    }
  }
}
