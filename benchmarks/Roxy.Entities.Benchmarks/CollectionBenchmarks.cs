// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Collections;
using Roxy.Entities.Memory;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   Each native collection against its managed counterpart doing the same operations, and an arena against the
///   persistent allocator. Every collection is created with the capacity it needs before the interval, so no
///   variant pays for growth, and is cleared in reset.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification =
    "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the collections are disposed.")]
internal static class CollectionBenchmarks {
  private const int BLOCK_BYTES = 64;
  private const int BLOCK_ALIGNMENT = 16;

  internal static void Run(bool quick) {
    int[] sizes = quick ? [1025] : [1025, 100_000];
    var samples = Program.Samples(quick);
    foreach (var size in sizes) {
      RunList(size, samples);
      RunMap(size, samples);
      RunQueue(size, samples);
      RunAllocators(size, samples);
    }
  }

  private static long SumOfIndices(int size)
    => (long)size * (size - 1) / 2;

  private static void RunList(int size, int samples) {
    using var native = new NativeList<int>(size);
    var managed = new List<int>(size);
    var expected = SumOfIndices(size);
    BenchmarkMeasurement.Run(FormattableString.Invariant($"collection/list-add managed n={size}"), size, samples,
      managed.Clear, () => AddAll(managed, size), () => Sum(managed), expected, static () => { });
    BenchmarkMeasurement.Run(FormattableString.Invariant($"collection/list-add native n={size}"), size, samples,
      native.Clear, () => AddAll(native, size), () => Sum(native.AsReadOnlySpan()), expected,
      static () => { });
  }

  private static void AddAll(List<int> list, int size) {
    for (var index = 0; index < size; index++) list.Add(index);
  }

  private static void AddAll(NativeList<int> list, int size) {
    for (var index = 0; index < size; index++) list.Add(index);
  }

  private static long Sum(List<int> list) {
    long sum = 0;
    foreach (var value in list) sum += value;
    return sum;
  }

  private static long Sum(ReadOnlySpan<int> values) {
    long sum = 0;
    foreach (var value in values) sum += value;
    return sum;
  }

  /// <summary>Inserts keys <c>0..n - 1</c>, then looks every one of them up in a separate scenario.</summary>
  private static void RunMap(int size, int samples) {
    using var native = new NativeHashMap<int, int>(size);
    var managed = new Dictionary<int, int>(size);
    var expected = SumOfIndices(size);
    BenchmarkMeasurement.Run(FormattableString.Invariant($"collection/map-insert managed n={size}"), size, samples,
      managed.Clear, () => InsertAll(managed, size), () => managed.Count, size, static () => { });
    BenchmarkMeasurement.Run(FormattableString.Invariant($"collection/map-insert native n={size}"), size, samples,
      native.Clear, () => InsertAll(native, size), () => native.Count, size, static () => { });

    long found = 0;
    BenchmarkMeasurement.Run(FormattableString.Invariant($"collection/map-lookup managed n={size}"), size, samples,
      () => found = 0, () => found = LookupAll(managed, size), () => found, expected, static () => { });
    BenchmarkMeasurement.Run(FormattableString.Invariant($"collection/map-lookup native n={size}"), size, samples,
      () => found = 0, () => found = LookupAll(native, size), () => found, expected, static () => { });
  }

  private static void InsertAll(Dictionary<int, int> map, int size) {
    for (var index = 0; index < size; index++) map[index] = index;
  }

  private static void InsertAll(NativeHashMap<int, int> map, int size) {
    for (var index = 0; index < size; index++) map[index] = index;
  }

  private static long LookupAll(Dictionary<int, int> map, int size) {
    long sum = 0;
    for (var index = 0; index < size; index++)
      if (map.TryGetValue(index, out var value)) {
        sum += value;
      }

    return sum;
  }

  private static long LookupAll(NativeHashMap<int, int> map, int size) {
    long sum = 0;
    for (var index = 0; index < size; index++)
      if (map.TryGetValue(index, out var value)) {
        sum += value;
      }

    return sum;
  }

  /// <summary>Enqueues <c>0..n - 1</c> and dequeues them all; an operation is one of each.</summary>
  private static void RunQueue(int size, int samples) {
    using var native = new NativeQueue<int>(size);
    var managed = new Queue<int>(size);
    var expected = SumOfIndices(size);
    long drained = 0;
    BenchmarkMeasurement.Run(FormattableString.Invariant($"collection/queue-cycle managed n={size}"), size, samples,
      () => drained = 0, () => drained = Cycle(managed, size), () => drained, expected, static () => { });
    BenchmarkMeasurement.Run(FormattableString.Invariant($"collection/queue-cycle native n={size}"), size, samples,
      () => drained = 0, () => drained = Cycle(native, size), () => drained, expected, static () => { });
  }

  private static long Cycle(Queue<int> queue, int size) {
    for (var index = 0; index < size; index++) queue.Enqueue(index);
    long sum = 0;
    while (queue.TryDequeue(out var value)) sum += value;
    return sum;
  }

  private static long Cycle(NativeQueue<int> queue, int size) {
    for (var index = 0; index < size; index++) queue.Enqueue(index);
    long sum = 0;
    while (queue.TryDequeue(out var value)) sum += value;
    return sum;
  }

  /// <summary>
  ///   Allocates <c>n</c> blocks of 64 bytes and releases them: one by one with the persistent allocator, and all at
  ///   once by resetting an arena whose chunks were retained by the warm-ups.
  /// </summary>
  private static void RunAllocators(int size, int samples) {
    var addresses = new nint[size];
    using var arena = new ArenaAllocator();
    var persistent = NativeAllocators.Persistent;
    BenchmarkMeasurement.Run(FormattableString.Invariant($"allocator/persistent allocate-free n={size}"), size,
      samples, static () => { }, () => AllocateAndFree(persistent, addresses), () => CountAllocated(addresses), size,
      static () => { });
    BenchmarkMeasurement.Run(FormattableString.Invariant($"allocator/arena allocate-reset n={size}"), size, samples,
      static () => { }, () => AllocateAndReset(arena, addresses), () => CountAllocated(addresses), size,
      static () => { });
    Console.WriteLine(FormattableString.Invariant($"  arena reserved={arena.ReservedBytes} B"));
  }

  private static void AllocateAndFree(INativeAllocator allocator, nint[] addresses) {
    for (var index = 0; index < addresses.Length; index++)
      addresses[index] = allocator.Allocate(BLOCK_BYTES, BLOCK_ALIGNMENT);

    foreach (var address in addresses) allocator.Free(address);
  }

  private static void AllocateAndReset(ArenaAllocator arena, nint[] addresses) {
    for (var index = 0; index < addresses.Length; index++)
      addresses[index] = arena.Allocate(BLOCK_BYTES, BLOCK_ALIGNMENT);

    arena.Reset();
  }

  /// <summary>Counts the blocks that were handed out; the addresses are no longer valid, only compared with zero.</summary>
  private static long CountAllocated(nint[] addresses) {
    long count = 0;
    foreach (var address in addresses)
      if (address != 0) {
        count++;
      }

    return count;
  }
}
