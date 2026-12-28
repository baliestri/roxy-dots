// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Collections;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   The same elements per entity in four places: a buffer inside the chunk, a buffer outside it, a component with an
///   array of fixed length, and one native list per entity. Every list has the room it needs before the interval, so
///   no variant pays for growth.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification =
    "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
internal static class BufferBenchmarks {
  private const int ELEMENTS = 8;

  internal static void Run(bool quick) {
    int[] sizes = quick ? [1025] : [1025, 100_000];
    var samples = Program.Samples(quick);
    foreach (var size in sizes) {
      RunBuffer<Inline>(FormattableString.Invariant($"inline n={size}"), size, samples);
      RunBuffer<Outside>(FormattableString.Invariant($"outside n={size}"), size, samples);
      RunFixed(size, samples);
      RunLists(size, samples);
    }
  }

  // Every entity gets the values 0 to 7.
  private static long ExpectedSum(int size)
    => (long)size * ELEMENTS * (ELEMENTS - 1) / 2;

  private static World CreateWorld()
    => new RuntimeBuilder()
      .RegisterBuffer<Inline>(nameof(Inline), inlineCapacity: ELEMENTS)
      .RegisterBuffer<Outside>(nameof(Outside), inlineCapacity: 0)
      .RegisterComponent<Fixed>(nameof(Fixed))
      .Build().CreateWorld();

  private static void Measure(string operation, string name, int size, int samples, Action reset, Action body,
    Func<long> checksum)
    => BenchmarkMeasurement.Run($"buffer/{operation} {name}", size * ELEMENTS, samples, reset, body, checksum,
      ExpectedSum(size), static () => { });

  private static void RunBuffer<T>(string name, int size, int samples) where T : unmanaged, IBufferElement {
    using var world = CreateWorld();
    for (var index = 0; index < size; index++) world.Add<T>(world.Create());
    var write = world.Query().Write<T>().Prepare();
    var read = world.Query().Read<T>().Prepare();
    var written = write.Buffers<T>();
    var readable = read.Buffers<T>();
    long sum = 0;
    Measure("append", name, size, samples, () => Clear(write, written), () => Append(write, written),
      () => Sum(read, readable));
    Measure("read", name, size, samples, () => sum = 0, () => sum = Sum(read, readable), () => sum);
  }

  private static void Clear<T>(PreparedQuery query, QueryBuffers<T> handle) where T : unmanaged, IBufferElement {
    using var scope = query.Write();
    foreach (var chunk in scope) {
      var buffers = chunk.WriteBuffers(handle);
      for (var row = 0; row < buffers.Count; row++) buffers[row].Clear();
    }
  }

  private static void Append<T>(PreparedQuery query, QueryBuffers<T> handle) where T : unmanaged, IBufferElement {
    using var scope = query.Write();
    foreach (var chunk in scope) {
      var buffers = chunk.WriteBuffers(handle);
      for (var row = 0; row < buffers.Count; row++) {
        var buffer = buffers[row];
        for (var value = 0; value < ELEMENTS; value++) buffer.Add(Unsafe.BitCast<int, T>(value));
      }
    }
  }

  private static long Sum<T>(PreparedQuery query, QueryBuffers<T> handle) where T : unmanaged, IBufferElement {
    long sum = 0;
    using var scope = query.Read();
    foreach (var chunk in scope) {
      var buffers = chunk.ReadBuffers(handle);
      for (var row = 0; row < buffers.Count; row++)
        foreach (var element in buffers[row].AsReadOnlySpan())
          sum += Unsafe.BitCast<T, int>(element);
    }

    return sum;
  }

  private static void RunFixed(int size, int samples) {
    using var world = CreateWorld();
    for (var index = 0; index < size; index++) world.Add<Fixed>(world.Create());
    var write = world.Query().Write<Fixed>().Prepare();
    var read = world.Query().Read<Fixed>().Prepare();
    var name = FormattableString.Invariant($"fixed array n={size}");
    long sum = 0;
    Measure("append", name, size, samples, () => ClearFixed(write), () => AppendFixed(write), () => SumFixed(read));
    Measure("read", name, size, samples, () => sum = 0, () => sum = SumFixed(read), () => sum);
  }

  private static void ClearFixed(PreparedQuery query) {
    using var scope = query.Write();
    foreach (var chunk in scope) chunk.Write<Fixed>().Clear();
  }

  private static void AppendFixed(PreparedQuery query) {
    using var scope = query.Write();
    foreach (var chunk in scope)
      foreach (ref var row in chunk.Write<Fixed>())
        for (var value = 0; value < ELEMENTS; value++)
          row.Values[row.Count++] = value;
  }

  private static long SumFixed(PreparedQuery query) {
    long sum = 0;
    using var scope = query.Read();
    foreach (var chunk in scope)
      foreach (ref readonly var row in chunk.Read<Fixed>())
        foreach (var value in ((ReadOnlySpan<int>)row.Values)[..row.Count])
          sum += value;
    return sum;
  }

  private static void RunLists(int size, int samples) {
    var lists = new NativeList<int>[size];
    for (var index = 0; index < size; index++) lists[index] = new NativeList<int>(ELEMENTS);
    var name = FormattableString.Invariant($"native lists n={size}");
    long sum = 0;
    Measure("append", name, size, samples, () =>
    {
      foreach (var list in lists) list.Clear();
    }, () => AppendLists(lists), () => SumLists(lists));
    Measure("read", name, size, samples, () => sum = 0, () => sum = SumLists(lists), () => sum);
    foreach (var list in lists) list.Dispose();
  }

  private static void AppendLists(NativeList<int>[] lists) {
    foreach (var list in lists)
      for (var value = 0; value < ELEMENTS; value++)
        list.Add(value);
  }

  private static long SumLists(NativeList<int>[] lists) {
    long sum = 0;
    foreach (var list in lists)
      foreach (var value in list.AsReadOnlySpan())
        sum += value;
    return sum;
  }

  [BufferElement(InlineCapacity = ELEMENTS)]
  [SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Local",
    Justification = "Both elements are read as the integers they hold, so that one scenario serves the two.")]
  private readonly record struct Inline(int Value) : IBufferElement;

  [BufferElement(InlineCapacity = 0)]
  [SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Local",
    Justification = "Both elements are read as the integers they hold, so that one scenario serves the two.")]
  private readonly record struct Outside(int Value) : IBufferElement;

  [Component]
  [StructLayout(LayoutKind.Sequential)]
  private struct Fixed : IComponent {
    internal int Count;
    internal EightValues Values;
  }

  [InlineArray(ELEMENTS)]
  private struct EightValues {
    private int _first;
  }
}
