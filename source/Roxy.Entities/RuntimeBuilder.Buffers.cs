// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

public sealed partial class RuntimeBuilder {
  /// <summary>
  ///   Registers <typeparamref name="T" /> as the element of a buffer. Snapshots match it by
  ///   <paramref name="displayName" />. Equivalent repeated registrations are idempotent; conflicting ones fail. It also
  ///   fails for a type that can be disabled, and when one entity would not fit in a chunk.
  /// </summary>
  /// <param name="displayName">The stable name of the element type.</param>
  /// <param name="layoutHash">
  ///   A value that changes whenever the meaning of the element's bytes changes. Zero means no hash, which skips the
  ///   check of snapshots.
  /// </param>
  /// <param name="inlineCapacity">
  ///   How many elements each entity holds inside its chunk. Null stands for as many as fit in 128 bytes.
  /// </param>
  [SuppressMessage("ReSharper", "SuspiciousTypeConversion.Global",
    Justification = "Types with these interfaces are declared by applications, not by this library.")]
  public RuntimeBuilder RegisterBuffer<T>(string displayName, ulong layoutHash = 0, int? inlineCapacity = null)
    where T : unmanaged, IBufferElement {
    ThrowIfBuilt();
    ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
    ThrowIfReserved<T>(displayName);
    var elementSize = Unsafe.SizeOf<T>();
    var capacity = inlineCapacity ?? BufferHeader.DefaultInlineCapacity(elementSize);
    ArgumentOutOfRangeException.ThrowIfNegative(capacity, nameof(inlineCapacity));
    if (default(T) is IEnableableComponent) {
      throw new InvalidOperationException("A buffer cannot be disabled.");
    }

    var rowSize = BufferHeader.RowSize(elementSize, capacity);
    if (elementSize > ChunkLayout.PAYLOAD_BYTES ||
        rowSize > ChunkLayout.PAYLOAD_BYTES - ChunkLayout.ALIGNMENT) {
      throw new InvalidOperationException("The inline elements of one buffer do not fit in a chunk.");
    }

    var key = ComponentKey<T>.Value;
    if (_byType.TryGetValue(key, out var existing)) {
      if (existing.InlineCapacity != capacity ||
          !string.Equals(existing.DisplayName, displayName, StringComparison.Ordinal) ||
          !TryMergeLayoutHash(existing.LayoutHash, layoutHash, out var merged)) {
        throw new InvalidOperationException("Conflicting component registration.");
      }

      _byType[key] = existing with { LayoutHash = merged };
      return this;
    }

    var id = new ComponentTypeId(checked(_byType.Count + 1));
    _byType.Add(key, new RegisteredComponent(typeof(T), id, (int)rowSize, false, displayName) {
      ElementSize = elementSize,
      InlineCapacity = capacity,
      IsCleanup = default(T) is ICleanupComponent,
      IsLink = default(T) is ILinkComponent,
      LayoutHash = layoutHash
    });
    return this;
  }
}
