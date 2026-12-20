// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;

namespace Roxy.Entities.Serialization;

/// <summary>Reads and writes compact, versioned binary snapshots of a <see cref="World" />.</summary>
public static class WorldSnapshot {
  /// <summary>Writes a binary snapshot of <paramref name="world" /> into <paramref name="destination" />.</summary>
  public static void Write(World world, IBufferWriter<byte> destination, SnapshotOptions? options = null) {
    ArgumentNullException.ThrowIfNull(world);
    ArgumentNullException.ThrowIfNull(destination);
    world.WriteSnapshot(destination, options);
  }

  /// <summary>Writes a binary snapshot of <paramref name="world" /> into <paramref name="destination" />.</summary>
  public static void Write(World world, Stream destination, SnapshotOptions? options = null) {
    ArgumentNullException.ThrowIfNull(world);
    ArgumentNullException.ThrowIfNull(destination);

    var buffer = new ArrayBufferWriter<byte>(4096);
    world.WriteSnapshot(buffer, options);
    destination.Write(buffer.WrittenSpan);
  }

  /// <summary>Restores a binary snapshot from <paramref name="source" /> into an empty <paramref name="target" />.</summary>
  public static void Read(World target, ReadOnlySpan<byte> source, SnapshotOptions? options = null) {
    ArgumentNullException.ThrowIfNull(target);
    target.ReadSnapshot(source, options);
  }

  /// <summary>Restores a binary snapshot from <paramref name="source" /> into an empty <paramref name="target" />.</summary>
  public static void Read(World target, Stream source, SnapshotOptions? options = null) {
    ArgumentNullException.ThrowIfNull(target);
    ArgumentNullException.ThrowIfNull(source);

    using var memory = new MemoryStream();
    source.CopyTo(memory);
    if (memory.TryGetBuffer(out var segment)) {
      target.ReadSnapshot(segment.AsSpan(), options);
      return;
    }

    target.ReadSnapshot(memory.ToArray(), options);
  }
}
