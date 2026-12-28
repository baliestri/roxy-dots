// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Roxy.Entities.Collections;
using Roxy.Entities.Memory;

namespace Roxy.Entities.Godot;

/// <summary>
///   Copies the transforms of the entities with <typeparamref name="TTag" /> into one contiguous native buffer.
///   It never calls the engine, so it can be tested without one.
/// </summary>
internal sealed class InstancePacker<TTag> : IDisposable where TTag : unmanaged, IComponent {
  // The engine takes the buffer as a span of floats, whose length is an int.
  internal const int MAX_CAPACITY = int.MaxValue / FLOATS_PER_INSTANCE;

  private const int FLOATS_PER_INSTANCE = 12;

  // InstanceTransform cannot be disabled, so only the tag can leave rows of a selected chunk out.
  [SuppressMessage("ReSharper", "SuspiciousTypeConversion.Global",
    Justification = "Tags that can be disabled are declared by applications, not by this library.")]
  private readonly static bool _tagCanBeDisabled = default(TTag) is IEnableableComponent;

  private readonly INativeAllocator _allocator;
  private readonly QueryColumn<InstanceTransform> _column;
  private readonly PreparedQuery _query;
  private NativeArray<InstanceTransform> _instances;

  internal InstancePacker(World world, int initialCapacity, INativeAllocator? allocator = null) {
    ArgumentNullException.ThrowIfNull(world);
    ArgumentOutOfRangeException.ThrowIfLessThan(initialCapacity, 1);
    ArgumentOutOfRangeException.ThrowIfGreaterThan(initialCapacity, MAX_CAPACITY);
    _allocator = allocator ?? NativeAllocators.Persistent;
    _query = world.Query().All<TTag>().Read<InstanceTransform>().Prepare();
    _column = _query.Column<InstanceTransform>();
    _instances = new NativeArray<InstanceTransform>(initialCapacity, _allocator);
  }

  /// <summary>The whole buffer, including the unused tail: the engine requires its full length.</summary>
  internal ReadOnlySpan<float> Buffer => MemoryMarshal.Cast<InstanceTransform, float>(_instances.AsReadOnlySpan());

  internal int Capacity => _instances.Length;

  public void Dispose()
    => _instances.Dispose();

  /// <summary>Packs the selected transforms at the start of the buffer and returns how many there are.</summary>
  internal int Pack() {
    using var scope = _query.Read();
    var upperBound = 0L;
    foreach (var chunk in scope) upperBound += chunk.Count;
    EnsureCapacity(upperBound);

    var target = _instances.AsSpan();
    var packed = 0;
    foreach (var chunk in scope) {
      var source = chunk.Read(_column);
      if (_tagCanBeDisabled) {
        packed += CopySelected(source, chunk.SelectedRows(), target[packed..]);
        continue;
      }

      source.CopyTo(target[packed..]);
      packed += source.Length;
    }

    return packed;
  }

  /// <summary>Doubles <paramref name="current" /> until it holds <paramref name="required" /> instances.</summary>
  internal static int Grow(int current, long required) {
    if (required > MAX_CAPACITY) {
      throw new InvalidOperationException($"A crowd cannot have more than {MAX_CAPACITY} instances.");
    }

    var capacity = (long)current;
    while (capacity < required) capacity *= 2;
    return (int)Math.Min(capacity, MAX_CAPACITY);
  }

  private static int CopySelected(ReadOnlySpan<InstanceTransform> source, QueryRows rows,
    Span<InstanceTransform> target) {
    var packed = 0;
    for (var row = 0; row < source.Length; row++)
      if (rows.Contains(row)) {
        target[packed++] = source[row];
      }

    return packed;
  }

  private void EnsureCapacity(long required) {
    if (required <= Capacity) {
      return;
    }

    // Every pack rewrites the contents, so nothing is copied. Allocating first keeps the old buffer on failure.
    var next = new NativeArray<InstanceTransform>(Grow(Capacity, required), _allocator);
    _instances.Dispose();
    _instances = next;
  }
}
