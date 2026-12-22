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
  // Version 2 stores the layout hash of each component and resource; version 1 is still read, without it.
  private const ushort SNAPSHOT_VERSION = 2;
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
      ReadSnapshotCore(source, includeResources, options?.EntityRemapper);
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
    var mapLength = checked(_components.Count + 1);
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
      writer.WriteInt32(component.StorageSize);
      writer.WriteUInt64(component.LayoutHash);
      writer.WriteBoolean(component.IsTag);
      writer.WriteBoolean(component.IsEnableable);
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
      if (!component.IsTag) {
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

  private void ReadSnapshotCore(ReadOnlySpan<byte> source, bool includeResources, IEntityRemapper? remapper) {
    var reader = new SnapshotReader(source);
    var header = ReadSnapshotHeader(ref reader);
    var hasLayout = header.Version != SNAPSHOT_VERSION_WITHOUT_LAYOUT;
    var components = ReadComponentTable(ref reader, header.ComponentCount, hasLayout);
    ReadEntityTable(ref reader, header.EntitySlotCount, header.FreeHead);
    ReadArchetypeBlocks(ref reader, header.ArchetypeCount, components, header.SourceWorldId, remapper);
    _entities.ValidateRestoredTable();
    ReadResourcesSection(ref reader, header.ResourceCount,
      includeResources && (header.Flags & FLAG_INCLUDE_RESOURCES) != 0, hasLayout, header.SourceWorldId, remapper);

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
    if (version is not (SNAPSHOT_VERSION or SNAPSHOT_VERSION_WITHOUT_LAYOUT)) {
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

  private RegisteredComponent[] ReadComponentTable(ref SnapshotReader reader, int componentCount, bool hasLayout) {
    if (componentCount == 0) {
      return [];
    }

    var resolved = new RegisteredComponent[componentCount];
    for (var index = 0; index < componentCount; index++) {
      var name = reader.ReadString();
      var size = reader.ReadInt32();
      var layoutHash = hasLayout ? reader.ReadUInt64() : 0;
      var isTag = reader.ReadBoolean();
      var isEnableable = reader.ReadBoolean();

      if (!_components.TryResolveByName(name, out var target)) {
        throw new InvalidOperationException($"Snapshot component '{name}' is not registered in the target runtime.");
      }

      if (target.StorageSize != size ||
          target.IsTag != isTag ||
          target.IsEnableable != isEnableable) {
        throw new InvalidOperationException($"Snapshot component '{name}' schema does not match target runtime.");
      }

      if (!LayoutsMatch(layoutHash, target.LayoutHash)) {
        throw new InvalidOperationException(
          $"Snapshot component '{name}' has a different field layout than in the target runtime.");
      }

      resolved[index] = target;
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
    RegisteredComponent[] resolvedComponents, ulong sourceWorldId, IEntityRemapper? remapper) {
    for (var archIndex = 0; archIndex < archetypeCount; archIndex++) {
      var sigCount = reader.ReadInt32();
      if (sigCount < 0 ||
          sigCount > resolvedComponents.Length) {
        throw new InvalidDataException("Invalid archetype component count in snapshot.");
      }

      var snapshotIndices = new int[sigCount];
      var targetIds = new ComponentTypeId[sigCount];
      for (var index = 0; index < sigCount; index++) {
        var compIndex = reader.ReadInt32();
        if ((uint)compIndex >= (uint)resolvedComponents.Length) {
          throw new InvalidDataException("Invalid component table index in snapshot archetype.");
        }

        snapshotIndices[index] = compIndex;
        targetIds[index] = resolvedComponents[compIndex].Id;
      }

      var archetype = _archetypes.GetOrCreate(targetIds);
      var chunkCount = reader.ReadInt32();
      if (chunkCount <= 0) {
        throw new InvalidDataException("Invalid chunk count in snapshot archetype.");
      }

      for (var chunkIndex = 0; chunkIndex < chunkCount; chunkIndex++)
        ReadChunkBlock(ref reader, archetype, snapshotIndices, resolvedComponents, sourceWorldId, remapper);
    }
  }

  private void ReadChunkBlock(ref SnapshotReader reader, Archetype archetype, int[] snapshotIndices,
    RegisteredComponent[] resolvedComponents, ulong sourceWorldId, IEntityRemapper? remapper) {
    var rowCount = reader.ReadInt32();
    var layout = archetype.Layout;
    if (rowCount <= 0 ||
        rowCount > layout.Capacity) {
      throw new InvalidDataException("Invalid chunk row count in snapshot.");
    }

    var chunk = _chunks.AllocateRestoredChunk(archetype, rowCount);
    for (var row = 0; row < rowCount; row++) {
      var index = reader.ReadUInt32();
      var generation = reader.ReadUInt32();
      _entities.BindRestoredEntity(index, generation, new EntityLocation(chunk.Id, (uint)row));
      chunk.WriteEntity(row, new Entity(Id, index, generation));
    }

    foreach (var snapshotIndex in snapshotIndices)
      ReadChunkComponentData(ref reader, chunk, layout, resolvedComponents[snapshotIndex], rowCount,
        sourceWorldId, remapper);
  }

  private void ReadChunkComponentData(ref SnapshotReader reader, ChunkDescriptor chunk, ChunkLayout layout,
    RegisteredComponent component, int rowCount, ulong sourceWorldId, IEntityRemapper? remapper) {
    if (!component.IsTag) {
      var column = layout.GetColumn(component.Id);
      var destination = chunk.RawColumnBytes(column, rowCount);
      reader.ReadBytes(destination.Length).CopyTo(destination);
      remapper?.RemapComponent(component.DisplayName, destination, rowCount, component.StorageSize, sourceWorldId, Id);
      chunk.SetVersion(column.Index, reader.ReadUInt64());
    }

    if (component.IsEnableable) {
      layout.TryGetEnableColumn(component.Id, out var enableColumn);
      chunk.RawEnableBytes(enableColumn, layout.EnableColumnBytes).Clear();
      var bitBytes = ChunkLayout.BitBytes(rowCount);
      reader.ReadBytes(bitBytes).CopyTo(chunk.RawEnableBytes(enableColumn, bitBytes));
      if (component.IsTag) {
        chunk.SetVersion(enableColumn.VersionIndex, reader.ReadUInt64());
      }
    }
  }

  private void ReadResourcesSection(ref SnapshotReader reader, int resourceCount, bool applyResources,
    bool hasLayout, ulong sourceWorldId, IEntityRemapper? remapper) {
    for (var index = 0; index < resourceCount; index++) {
      var name = reader.ReadString();
      var size = reader.ReadInt32();
      var layoutHash = hasLayout ? reader.ReadUInt64() : 0;
      var payload = reader.ReadBytes(size);
      if (!applyResources) {
        continue;
      }

      if (!_registeredResources.TryResolve(name, out var resource) ||
          resource.StorageSize != size) {
        throw new InvalidOperationException(
          $"Snapshot resource '{name}' is missing or has an incompatible size in the target runtime.");
      }

      if (!LayoutsMatch(layoutHash, resource.LayoutHash)) {
        throw new InvalidOperationException(
          $"Snapshot resource '{name}' has a different field layout than in the target runtime.");
      }

      ApplyRestoredResource(resource, payload, sourceWorldId, remapper);
    }
  }

  private void ApplyRestoredResource(RegisteredResource resource, ReadOnlySpan<byte> payload, ulong sourceWorldId,
    IEntityRemapper? remapper) {
    if (remapper is null ||
        payload.IsEmpty) {
      resource.Write(_resources, payload);
      return;
    }

    byte[]? rented = null;
    var buffer = payload.Length <= 256
      ? stackalloc byte[payload.Length]
      : (rented = ArrayPool<byte>.Shared.Rent(payload.Length)).AsSpan(0, payload.Length);
    try {
      payload.CopyTo(buffer);
      remapper.RemapResource(resource.DisplayName, buffer, sourceWorldId, Id);
      resource.Write(_resources, buffer);
    }
    finally {
      if (rented is not null) {
        ArrayPool<byte>.Shared.Return(rented);
      }
    }
  }

  // Zero on either side means the hash is unknown there: a version 1 snapshot, or a type registered without one.
  private static bool LayoutsMatch(ulong snapshot, ulong target)
    => snapshot == 0 || target == 0 || snapshot == target;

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
