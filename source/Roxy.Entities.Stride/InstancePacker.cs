// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Collections;
using Roxy.Entities.Memory;
using Stride.Core.Mathematics;

namespace Roxy.Entities.Stride;

/// <summary>
///   Copies the transforms of the entities with <typeparamref name="TTag" />, and their inverses, into contiguous
///   native buffers. It never calls the engine, so it can be tested without one.
/// </summary>
internal sealed class InstancePacker<TTag> : IDisposable where TTag : unmanaged, IComponent {
  // The engine measures its buffers in bytes with an int.
  internal const int MAX_CAPACITY = int.MaxValue / BYTES_PER_MATRIX;

  private const int BYTES_PER_MATRIX = 64;

  // InstanceTransform cannot be disabled, so only the tag can leave rows of a selected chunk out.
  private readonly static bool _tagCanBeDisabled = default(TTag) is IEnableableComponent;

  private readonly INativeAllocator _allocator;
  private readonly QueryColumn<InstanceTransform> _column;
  private readonly PreparedQuery _query;
  private NativeArray<Matrix> _inverses;
  private NativeArray<Matrix> _worlds;

  internal InstancePacker(World world, int initialCapacity, INativeAllocator? allocator = null) {
    ArgumentNullException.ThrowIfNull(world);
    ArgumentOutOfRangeException.ThrowIfLessThan(initialCapacity, 1);
    ArgumentOutOfRangeException.ThrowIfGreaterThan(initialCapacity, MAX_CAPACITY);
    _allocator = allocator ?? NativeAllocators.Persistent;
    _query = world.Query().All<TTag>().Read<InstanceTransform>().Prepare();
    _column = _query.Column<InstanceTransform>();
    (_worlds, _inverses) = Allocate(initialCapacity);
  }

  /// <summary>The box around the origins that the last <see cref="Pack" /> found.</summary>
  internal BoundingBox Bounds { get; private set; } = BoundingBox.Empty;

  internal int Capacity => _worlds.Length;

  /// <summary>How many instances the last <see cref="Pack" /> found.</summary>
  internal int Count { get; private set; }

  internal ReadOnlySpan<Matrix> Inverses => _inverses.AsReadOnlySpan()[..Count];

  internal ReadOnlySpan<Matrix> Worlds => _worlds.AsReadOnlySpan()[..Count];

  public void Dispose() {
    Count = 0;
    _worlds.Dispose();
    _inverses.Dispose();
  }

  /// <summary>Packs the selected transforms at the start of the buffers. On failure, the previous ones remain.</summary>
  internal void Pack() {
    using var scope = _query.Read();
    var upperBound = 0L;
    foreach (var chunk in scope) upperBound += chunk.Count;
    EnsureCapacity(upperBound);

    var worlds = _worlds.AsSpan();
    var inverses = _inverses.AsSpan();
    var bounds = BoundingBox.Empty;
    var packed = 0;
    foreach (var chunk in scope) {
      var source = chunk.Read(_column);
      var rows = _tagCanBeDisabled ? chunk.SelectedRows() : default;
      for (var row = 0; row < source.Length; row++) {
        if (_tagCanBeDisabled && !rows.Contains(row)) {
          continue;
        }

        ref readonly var transform = ref source[row];
        worlds[packed] = transform.ToMatrix();
        inverses[packed] = transform.InverseOrDefault().ToMatrix();
        var origin = new Vector3(transform.OriginX, transform.OriginY, transform.OriginZ);
        BoundingBox.Merge(ref bounds, ref origin, out bounds);
        packed++;
      }
    }

    Bounds = bounds;
    Count = packed;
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

  private (NativeArray<Matrix> Worlds, NativeArray<Matrix> Inverses) Allocate(int capacity) {
    var worlds = new NativeArray<Matrix>(capacity, _allocator);
    try {
      return (worlds, new NativeArray<Matrix>(capacity, _allocator));
    }
    catch {
      worlds.Dispose();
      throw;
    }
  }

  private void EnsureCapacity(long required) {
    if (required <= Capacity) {
      return;
    }

    // Every pack rewrites the contents, so nothing is copied. Allocating first keeps the old buffers on failure.
    var (worlds, inverses) = Allocate(Grow(Capacity, required));
    _worlds.Dispose();
    _inverses.Dispose();
    _worlds = worlds;
    _inverses = inverses;
  }
}
