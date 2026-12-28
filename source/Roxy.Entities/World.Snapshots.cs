// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Runtime.InteropServices;
using Roxy.Entities.Access;
using Roxy.Entities.Registration;
using Roxy.Entities.Serialization;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

public sealed partial class World {
  // Version 3 says which components are buffers, and version 2 stores the layout hash of each component and resource.
  // Both older versions are still read, without what they lack.
  private const ushort SNAPSHOT_VERSION = 3;
  private const ushort SNAPSHOT_VERSION_WITHOUT_BUFFERS = 2;
  private const ushort SNAPSHOT_VERSION_WITHOUT_LAYOUT = 1;
  private const ushort FLAG_INCLUDE_RESOURCES = 1;

  internal void WriteSnapshot(IBufferWriter<byte> destination, SnapshotOptions? options) {
    EnsureAlive();
    var includeResources = options?.IncludeResources ?? true;
    var token = _access.Acquire(AccessKind.Read);
    try {
      WriteSnapshotCore(destination, includeResources);
    }
    finally {
      _access.Release(token);
    }
  }

  internal void ReadSnapshot(ReadOnlySpan<byte> source, SnapshotOptions? options) {
    EnsureAlive();
    var includeResources = options?.IncludeResources ?? true;
    var token = _access.Acquire(AccessKind.Structural);
    try {
      EnsureEmptyForSnapshot(includeResources);
      ReadSnapshotCore(source, includeResources, options);
    }
    finally {
      _access.Release(token);
    }
  }

  private void EnsureEmptyForSnapshot(bool includeResources) {
    if (_entities.AllocatedSlotCount != 0 ||
        _entities.AliveCount != 0 ||
        includeResources && _resources.Count != 0) {
      throw new InvalidOperationException("Snapshot restoration requires an empty target World.");
    }
  }

  private void WriteSnapshotCore(IBufferWriter<byte> destination, bool includeResources) {
    var mapLength = _components.IdLimit;
    int[]? rentedMap = null;
    int[]? rentedOrder = null;
    var componentToSnapshot = mapLength <= 256
      ? stackalloc int[mapLength]
      : (rentedMap = ArrayPool<int>.Shared.Rent(mapLength)).AsSpan(0, mapLength);
    var snapshotToComponent = mapLength <= 256
      ? stackalloc int[mapLength]
      : (rentedOrder = ArrayPool<int>.Shared.Rent(mapLength)).AsSpan(0, mapLength);

    try {
      componentToSnapshot.Fill(-1);
      var componentCount = CollectSnapshotComponents(componentToSnapshot, snapshotToComponent, out var archetypeCount);
      var resourceCount = includeResources ? CountActiveRegisteredResources() : 0;
      var writer = new SnapshotWriter(destination);

      WriteSnapshotHeader(writer, includeResources, componentCount, archetypeCount, resourceCount);
      WriteComponentTable(writer, snapshotToComponent[..componentCount]);
      WriteEntityTable(writer);
      WriteArchetypeBlocks(writer, componentToSnapshot);
      if (includeResources) {
        WriteResourcesSection(writer);
      }
    }
    finally {
      if (rentedMap is not null) {
        ArrayPool<int>.Shared.Return(rentedMap);
      }

      if (rentedOrder is not null) {
        ArrayPool<int>.Shared.Return(rentedOrder);
      }
    }
  }

  private int CollectSnapshotComponents(Span<int> componentToSnapshot, Span<int> snapshotToComponent,
    out int archetypeCount) {
    var componentCount = 0;
    archetypeCount = 0;
    var archetypes = _archetypes.PublishedSpan;
    foreach (var archetype in archetypes) {
      if (CountNonEmptyChunks(archetype) == 0) {
        continue;
      }

      archetypeCount++;
      var ids = archetype.Signature.Ids;
      foreach (var id in ids) {
        if (componentToSnapshot[id.Value] >= 0) {
          continue;
        }

        var component = _components.Resolve(id);
        if (_components.HasAmbiguousName(component.DisplayName)) {
          throw new InvalidOperationException(
            $"Component display name '{component.DisplayName}' is registered to multiple types.");
        }

        componentToSnapshot[id.Value] = componentCount;
        snapshotToComponent[componentCount++] = id.Value;
      }
    }

    return componentCount;
  }

  private int CountActiveRegisteredResources() {
    var count = 0;
    var items = _registeredResources.Items;
    for (var index = 0; index < items.Length; index++)
      if (items[index].ExistsIn(_resources)) {
        count++;
      }

    return count;
  }

  private void WriteSnapshotHeader(SnapshotWriter writer, bool includeResources, int componentCount, int archetypeCount,
    int resourceCount) {
    writer.WriteBytes("ROXY"u8);
    writer.WriteUInt16(SNAPSHOT_VERSION);
    writer.WriteUInt16(includeResources ? FLAG_INCLUDE_RESOURCES : (ushort)0);
    writer.WriteUInt64(Id);
    writer.WriteUInt64(_access.ChangeVersion);
    writer.WriteInt32(componentCount);
    writer.WriteUInt32(_entities.AllocatedSlotCount);
    writer.WriteUInt32(_entities.FreeHead);
    writer.WriteInt32(archetypeCount);
    writer.WriteInt32(resourceCount);
  }

  private void WriteComponentTable(SnapshotWriter writer, ReadOnlySpan<int> componentIds) {
    foreach (var componentId in componentIds) {
      var component = _components.Resolve(new ComponentTypeId(componentId));
      writer.WriteString(component.DisplayName);
      writer.WriteInt32(component.SavedSize);
      writer.WriteUInt64(component.LayoutHash);
      writer.WriteBoolean(component.IsTag);
      writer.WriteBoolean(component.IsEnableable);
      writer.WriteBoolean(component.IsBuffer);
    }
  }

  private void WriteEntityTable(SnapshotWriter writer) {
    var slotCount = _entities.AllocatedSlotCount;
    for (var index = 0u; index < slotCount; index++) {
      var slot = _entities.ReadSlot(index);
      writer.WriteUInt32(slot.Generation);
      writer.WriteUInt32(slot.NextFree);
    }
  }

  private void WriteArchetypeBlocks(SnapshotWriter writer, ReadOnlySpan<int> componentToSnapshot) {
    var archetypes = _archetypes.PublishedSpan;
    foreach (var archetype in archetypes) {
      var chunkCount = CountNonEmptyChunks(archetype);
      if (chunkCount == 0) {
        continue;
      }

      var ids = archetype.Signature.Ids;
      writer.WriteInt32(ids.Length);
      foreach (var componentTypeId in ids) writer.WriteInt32(componentToSnapshot[componentTypeId.Value]);

      writer.WriteInt32(chunkCount);
      var chunks = archetype.Chunks;
      foreach (var chunkDescriptor in chunks)
        if (chunkDescriptor.Count > 0) {
          WriteChunkBlock(writer, archetype, chunkDescriptor);
        }
    }
  }

  private void WriteChunkBlock(SnapshotWriter writer, Archetype archetype, ChunkDescriptor chunk) {
    var rowCount = chunk.Count;
    writer.WriteInt32(rowCount);
    for (var row = 0; row < rowCount; row++) {
      var entity = chunk.ReadEntity(row);
      writer.WriteUInt32(entity.Index);
      writer.WriteUInt32(entity.Generation);
    }

    var ids = archetype.Signature.Ids;
    var layout = archetype.Layout;
    foreach (var componentTypeId in ids) {
      var component = _components.Resolve(componentTypeId);
      if (component.IsBuffer) {
        WriteBufferColumn(writer, chunk, layout.GetColumn(component.Id), component.ElementSize);
      }
      else if (!component.IsTag) {
        var column = layout.GetColumn(component.Id);
        writer.WriteBytes(chunk.RawColumnBytes(column, rowCount));
        writer.WriteUInt64(chunk.GetVersion(column));
      }

      if (component.IsEnableable) {
        layout.TryGetEnableColumn(component.Id, out var enableColumn);
        writer.WriteBytes(chunk.RawEnableBytes(enableColumn, ChunkLayout.BitBytes(rowCount)));
        if (component.IsTag) {
          writer.WriteUInt64(chunk.GetVersion(enableColumn));
        }
      }
    }
  }

  private void WriteResourcesSection(SnapshotWriter writer) {
    var items = _registeredResources.Items;
    foreach (var item in items) {
      if (!item.ExistsIn(_resources)) {
        continue;
      }

      writer.WriteString(item.DisplayName);
      writer.WriteInt32(item.StorageSize);
      writer.WriteUInt64(item.LayoutHash);
      if (item.StorageSize <= 0) {
        continue;
      }

      var span = writer.GetSpan(item.StorageSize)[..item.StorageSize];
      item.TryCopy(_resources, span);
      writer.Advance(item.StorageSize);
    }
  }

  private void ReadSnapshotCore(ReadOnlySpan<byte> source, bool includeResources, SnapshotOptions? options) {
    var reader = new SnapshotReader(source);
    var header = ReadSnapshotHeader(ref reader);
    var references = new SnapshotReferences(options, header.SourceWorldId, Id);
    var hasLayout = header.Version != SNAPSHOT_VERSION_WITHOUT_LAYOUT;
    var components = ReadComponentTable(ref reader, in header);
    ReadEntityTable(ref reader, header.EntitySlotCount, header.FreeHead);
    ReadArchetypeBlocks(ref reader, header.ArchetypeCount, components, in references);
    _entities.ValidateRestoredTable();
    FreeRestoredWithNothingToCleanUp();
    ReadResourcesSection(ref reader, header.ResourceCount,
      includeResources && (header.Flags & FLAG_INCLUDE_RESOURCES) != 0, hasLayout, in references);

    if (reader.Remaining != 0) {
      throw new InvalidDataException("Unexpected trailing bytes in snapshot.");
    }

    _access.RestoreChangeVersion(header.ChangeVersion);
  }

  private static SnapshotHeader ReadSnapshotHeader(ref SnapshotReader reader) {
    var magic = reader.ReadBytes(4);
    if (!magic.SequenceEqual("ROXY"u8)) {
      throw new InvalidDataException("Snapshot magic header is invalid.");
    }

    var version = reader.ReadUInt16();
    if (version is not (SNAPSHOT_VERSION or SNAPSHOT_VERSION_WITHOUT_BUFFERS or SNAPSHOT_VERSION_WITHOUT_LAYOUT)) {
      throw new InvalidDataException($"Unsupported snapshot format version '{version}'.");
    }

    var flags = reader.ReadUInt16();
    var sourceWorldId = reader.ReadUInt64();
    var changeVersion = reader.ReadUInt64();
    var componentCount = reader.ReadInt32();
    var entitySlotCount = reader.ReadUInt32();
    var freeHead = reader.ReadUInt32();
    var archetypeCount = reader.ReadInt32();
    var resourceCount = reader.ReadInt32();

    if (changeVersion == 0 ||
        componentCount < 0 ||
        archetypeCount < 0 ||
        resourceCount < 0) {
      throw new InvalidDataException("Snapshot header contains invalid metadata counts.");
    }

    return new SnapshotHeader(version, flags, sourceWorldId, changeVersion, componentCount, entitySlotCount, freeHead,
      archetypeCount, resourceCount);
  }

  private RestoredType<RegisteredComponent>[] ReadComponentTable(ref SnapshotReader reader,
    in SnapshotHeader header) {
    if (header.ComponentCount == 0) {
      return [];
    }

    var hasLayout = header.Version != SNAPSHOT_VERSION_WITHOUT_LAYOUT;
    var hasBuffers = header.Version == SNAPSHOT_VERSION;
    var resolved = new RestoredType<RegisteredComponent>[header.ComponentCount];
    for (var index = 0; index < resolved.Length; index++) {
      var name = reader.ReadString();
      var size = reader.ReadInt32();
      var layoutHash = hasLayout ? reader.ReadUInt64() : 0;
      var saved = new SavedSchema(name, size, layoutHash) {
        IsTag = reader.ReadBoolean(),
        IsEnableable = reader.ReadBoolean(),
        IsBuffer = hasBuffers && reader.ReadBoolean()
      };
      // Dropping is the only way a size that belongs to no type here gets past the table.
      if (size is < 0 or > ChunkLayout.PAYLOAD_BYTES) {
        throw new InvalidDataException("Invalid component size in snapshot.");
      }

      if (saved.IsBuffer &&
          (saved.IsTag || saved.IsEnableable || size == 0)) {
        throw new InvalidDataException("Invalid buffer in snapshot.");
      }

      resolved[index] = _components.ResolveSaved(in saved);
    }

    return resolved;
  }

  private void ReadEntityTable(ref SnapshotReader reader, uint slotCount, uint freeHead) {
    _entities.RestoreTable(slotCount, freeHead);
    for (var index = 0u; index < slotCount; index++) {
      var generation = reader.ReadUInt32();
      var nextFree = reader.ReadUInt32();
      _entities.RestoreSlotMetadata(index, generation, nextFree);
    }
  }

  private void ReadArchetypeBlocks(ref SnapshotReader reader, int archetypeCount,
    RestoredType<RegisteredComponent>[] components, in SnapshotReferences references) {
    for (var archIndex = 0; archIndex < archetypeCount; archIndex++) {
      var sigCount = reader.ReadInt32();
      if (sigCount < 0 ||
          sigCount > components.Length) {
        throw new InvalidDataException("Invalid archetype component count in snapshot.");
      }

      var columns = new RestoredType<RegisteredComponent>[sigCount];
      for (var index = 0; index < sigCount; index++) {
        var compIndex = reader.ReadInt32();
        if ((uint)compIndex >= (uint)components.Length) {
          throw new InvalidDataException("Invalid component table index in snapshot archetype.");
        }

        columns[index] = components[compIndex];
      }

      DropWhatIsNotCleanedUp(columns);
      var archetype = _archetypes.GetOrCreate(CollectTargetIds(columns));
      var chunkCount = reader.ReadInt32();
      if (chunkCount <= 0) {
        throw new InvalidDataException("Invalid chunk count in snapshot archetype.");
      }

      for (var chunkIndex = 0; chunkIndex < chunkCount; chunkIndex++)
        ReadChunkBlock(ref reader, archetype, columns, in references);
    }
  }

  // A type can have stopped being a cleanup component since the snapshot. A destroyed entity then has nothing left to
  // clean up in it, and keeps the others.
  private void DropWhatIsNotCleanedUp(RestoredType<RegisteredComponent>[] columns) {
    var awaitingCleanup = _components.AwaitingCleanup.Id;
    if (!Array.Exists(columns, column => !column.IsDropped && column.Target.Id == awaitingCleanup)) {
      return;
    }

    foreach (ref var column in columns.AsSpan())
      if (column is { IsDropped: false, Target.IsCleanup: false } &&
          column.Target.Id != awaitingCleanup) {
        column = column with { IsDropped = true };
      }
  }

  // Such an entity would await a removal that nobody can make. It waits for the whole table to be restored, because
  // freeing it changes the list of free slots.
  private void FreeRestoredWithNothingToCleanUp() {
    if (_awaitingCleanupCount == 0) {
      return;
    }

    var archetype = _archetypes.GetOrCreate([_components.AwaitingCleanup.Id]);
    while (archetype.Chunks.Count != 0) {
      var chunk = archetype.Chunks[^1];
      var row = chunk.Count - 1;
      Free(chunk.ReadEntity(row), new EntityLocation(chunk.Id, (uint)row), chunk);
      _awaitingCleanupCount--;
    }
  }

  private static ReadOnlySpan<ComponentTypeId> CollectTargetIds(RestoredType<RegisteredComponent>[] columns) {
    var ids = new ComponentTypeId[columns.Length];
    var count = 0;
    foreach (ref readonly var column in columns.AsSpan()) {
      if (column.IsDropped) {
        continue;
      }

      var id = column.Target.Id;
      if (ids.AsSpan(0, count).Contains(id)) {
        var other = Array.Find(columns, candidate => !candidate.IsDropped && candidate.Target.Id == id);
        throw new InvalidOperationException(
          $"Snapshot components '{other.Saved.Name}' and '{column.Saved.Name}' of the same entity both become '{column.Target.DisplayName}'.");
      }

      ids[count++] = id;
    }

    return ids.AsSpan(0, count);
  }

  // The target can hold fewer rows per chunk than the source did: a component can have grown, and bit columns make the
  // capacity depend on the order of the components. A saved chunk is then split, reading it again from its start for
  // each part.
  private void ReadChunkBlock(ref SnapshotReader reader, Archetype archetype,
    RestoredType<RegisteredComponent>[] columns, in SnapshotReferences references) {
    var rowCount = reader.ReadInt32();
    if (rowCount is <= 0 or > ChunkLayout.MAX_CAPACITY) {
      throw new InvalidDataException("Invalid chunk row count in snapshot.");
    }

    var start = reader;
    var capacity = archetype.Layout.Capacity;
    for (var firstRow = 0; firstRow < rowCount; firstRow += capacity) {
      reader = start;
      var rows = new SavedRows(rowCount, firstRow, Math.Min(capacity, rowCount - firstRow));
      ReadChunkRows(ref reader, archetype, columns, rows, in references);
    }
  }

  private void ReadChunkRows(ref SnapshotReader reader, Archetype archetype,
    RestoredType<RegisteredComponent>[] columns, SavedRows rows, in SnapshotReferences references) {
    var chunk = _chunks.AllocateRestoredChunk(archetype, rows.Count);
    var entities = new SnapshotReader(rows.Take(ref reader, 2 * sizeof(uint)));
    for (var row = 0; row < rows.Count; row++) {
      var index = entities.ReadUInt32();
      var generation = entities.ReadUInt32();
      _entities.BindRestoredEntity(index, generation, new EntityLocation(chunk.Id, (uint)row));
      chunk.WriteEntity(row, new Entity(Id, index, generation));
    }

    if (archetype.IsAwaitingCleanup) {
      _awaitingCleanupCount += (uint)rows.Count;
    }

    foreach (ref readonly var column in columns.AsSpan())
      if (column.IsDropped) {
        SkipChunkComponentData(ref reader, column.Saved, rows);
      }
      else {
        ReadChunkComponentData(ref reader, chunk, archetype.Layout, in column, rows, in references);
      }
  }

  private static void SkipChunkComponentData(ref SnapshotReader reader, in SavedSchema saved, SavedRows rows) {
    if (saved.IsBuffer) {
      ReadBufferElements(ref reader, saved.Size, rows, out var _);
      reader.ReadUInt64();
    }
    else if (!saved.IsTag) {
      rows.Take(ref reader, saved.Size);
      reader.ReadUInt64();
    }

    if (saved.IsEnableable) {
      reader.ReadBytes(ChunkLayout.BitBytes(rows.SavedCount));
      if (saved.IsTag) {
        reader.ReadUInt64();
      }
    }
  }

  private void ReadChunkComponentData(ref SnapshotReader reader, ChunkDescriptor chunk, ChunkLayout layout,
    in RestoredType<RegisteredComponent> restored, SavedRows rows, in SnapshotReferences references) {
    var component = restored.Target;
    if (component.IsBuffer) {
      ReadBufferColumn(ref reader, chunk, layout.GetColumn(component.Id), in restored, rows, in references);
    }
    else if (!component.IsTag) {
      var column = layout.GetColumn(component.Id);
      var destination = chunk.RawColumnBytes(column, rows.Count);
      var source = rows.Take(ref reader, restored.Saved.Size);
      if (restored.Conversion is null) {
        source.CopyTo(destination);
      }
      else {
        restored.Conversion.Convert(source, destination);
      }

      references.ApplyToValues(in component, destination, rows.Count, component.StorageSize);
      chunk.SetVersion(column.Index, reader.ReadUInt64());
    }

    ReadEnableBits(ref reader, chunk, layout, in restored, rows);
  }

  private static void ReadEnableBits(ref SnapshotReader reader, ChunkDescriptor chunk, ChunkLayout layout,
    in RestoredType<RegisteredComponent> restored, SavedRows rows) {
    var saved = restored.Saved.IsEnableable;
    if (!layout.TryGetEnableColumn(restored.Target.Id, out var enableColumn)) {
      // The component can no longer be disabled, so its saved state has nowhere to go.
      if (saved) {
        reader.ReadBytes(ChunkLayout.BitBytes(rows.SavedCount));
      }

      return;
    }

    var destination = chunk.RawEnableBytes(enableColumn, layout.EnableColumnBytes);
    destination.Clear();
    if (saved) {
      rows.CopyBits(ref reader, destination);
    }
    else {
      rows.SetBits(destination);
    }

    if (restored.Saved.IsTag) {
      chunk.SetVersion(enableColumn.VersionIndex, reader.ReadUInt64());
    }
  }

  private void ReadResourcesSection(ref SnapshotReader reader, int resourceCount, bool applyResources,
    bool hasLayout, in SnapshotReferences references) {
    Dictionary<Type, string>? restored = null;
    for (var index = 0; index < resourceCount; index++) {
      var name = reader.ReadString();
      var size = reader.ReadInt32();
      var layoutHash = hasLayout ? reader.ReadUInt64() : 0;
      var payload = reader.ReadBytes(size);
      if (!applyResources) {
        continue;
      }

      var resource = _registeredResources.ResolveSaved(new SavedSchema(name, size, layoutHash));
      if (resource.IsDropped) {
        continue;
      }

      restored ??= [];
      if (!restored.TryAdd(resource.Target.Type, name)) {
        throw new InvalidOperationException(
          $"Snapshot resources '{restored[resource.Target.Type]}' and '{name}' both become '{resource.Target.DisplayName}'.");
      }

      ApplyRestoredResource(in resource, payload, in references);
    }
  }

  private void ApplyRestoredResource(in RestoredType<RegisteredResource> restored, ReadOnlySpan<byte> payload,
    in SnapshotReferences references) {
    var resource = restored.Target;
    if (restored.Conversion is null &&
        !references.HasRemapper ||
        payload.IsEmpty) {
      resource.Write(_resources, payload);
      references.MapStoredResource(in resource, _resources);
      return;
    }

    byte[]? rented = null;
    var size = resource.StorageSize;
    var buffer = size <= 256
      ? stackalloc byte[size]
      : (rented = ArrayPool<byte>.Shared.Rent(size)).AsSpan(0, size);
    try {
      if (restored.Conversion is null) {
        payload.CopyTo(buffer);
      }
      else {
        restored.Conversion.Convert(payload, buffer);
      }

      references.RemapResource(in resource, buffer);
      resource.Write(_resources, buffer);
      references.MapStoredResource(in resource, _resources);
    }
    finally {
      if (rented is not null) {
        ArrayPool<byte>.Shared.Return(rented);
      }
    }
  }

  private static int CountNonEmptyChunks(Archetype archetype) {
    var count = 0;
    var chunks = archetype.Chunks;
    foreach (var chunkDescriptor in chunks)
      if (chunkDescriptor.Count > 0) {
        count++;
      }

    return count;
  }

  [StructLayout(LayoutKind.Auto)]
  private readonly record struct SnapshotHeader(
    ushort Version,
    ushort Flags,
    ulong SourceWorldId,
    ulong ChangeVersion,
    int ComponentCount,
    uint EntitySlotCount,
    uint FreeHead,
    int ArchetypeCount,
    int ResourceCount);
}
