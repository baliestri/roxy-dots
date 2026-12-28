# Native collections and allocators

`NativeArray<T>`, `NativeList<T>`, `NativeHashMap<TKey, TValue>`, and `NativeQueue<T>` keep unmanaged values in
native memory, outside the garbage-collected heap. They are structs that hold a pointer, so copying one, into a
[job](Jobs.md) for instance, shares the same memory. Each takes its memory from an `INativeAllocator`: the
shared persistent allocator by default, or an `ArenaAllocator` that releases everything at once.

The collections are in the `Roxy.Entities.Collections` namespace and the allocators in `Roxy.Entities.Memory`.

## Example

This complete `Program.cs` fills a list and a map from a parallel job's output, drains a queue, and allocates
everything from an arena that is reset for the next frame:

```csharp
using System;
using Roxy.Entities;
using Roxy.Entities.Collections;
using Roxy.Entities.Memory;

using var workers = new WorkerPool(3);
using var arena = new ArenaAllocator(chunkBytes: 64 * 1024);

for (var frame = 0; frame < 2; frame++)
{
  arena.Reset(); // everything allocated from the arena in the previous frame is gone

  var squares = new NativeArray<int>(8, arena);
  var evens = new NativeList<int>(initialCapacity: 4, arena);
  var byValue = new NativeHashMap<int, int>(initialCapacity: 8, arena);
  var pending = new NativeQueue<int>(initialCapacity: 4, arena);

  // The job gets a copy of the array, and the copy writes into the same memory.
  new SquareJob { Squares = squares }.Schedule(workers, squares.Length, batchCount: 2).Complete();

  foreach (var square in squares.AsReadOnlySpan())
  {
    if (square % 2 == 0)
    {
      evens.Add(square);
    }

    byValue[square] = (int)Math.Sqrt(square);
    pending.Enqueue(square);
  }

  var drained = 0;
  while (pending.TryDequeue(out var _))
  {
    drained++;
  }

  Console.WriteLine($"{evens.Length} {byValue[49]} {drained} {byValue.ContainsKey(50)}"); // 4 7 8 False
}

Console.WriteLine(arena.ReservedBytes); // 65536: one chunk, reused by the second frame

// With the persistent allocator, each collection is disposed by its owner.
var totals = new NativeList<long>(initialCapacity: 1);
totals.Add(42);
var handle = new SumJob { Values = totals }.Schedule(workers);
handle = totals.Dispose(handle); // frees the list once the job is done, without waiting here
handle.Complete();
Console.WriteLine(totals.IsCreated); // False

public struct SquareJob : IJobParallelFor
{
  public NativeArray<int> Squares;

  public void Execute(int index) => Squares[index] = index * index;
}

public struct SumJob : IJob
{
  public NativeList<long> Values;

  public void Execute()
  {
    long sum = 0;
    foreach (var value in Values.AsReadOnlySpan())
    {
      sum += value;
    }

    Values[0] = sum;
  }
}
```

## Collections

- **`NativeArray<T>`** has a fixed length, set when it is created. Its memory is cleared unless `clear: false`
  is passed. It offers an indexer that returns a reference, `AsSpan`, `AsReadOnlySpan`, `Clear`, `CopyFrom`,
  and `CopyTo`.
- **`NativeList<T>`** grows on demand: its capacity starts at 4 and doubles. It has `Add`, `AddRange`,
  `RemoveAt`, which shifts the elements after it, `RemoveAtSwapBack`, which moves the last element into the gap,
  `Resize`, `EnsureCapacity`, and `Clear`, which keeps the capacity. Spans and references taken from it are
  invalid once it grows.
- **`NativeHashMap<TKey, TValue>`** keys must be unmanaged and implement `IEquatable<TKey>`. It has `TryAdd`,
  `Add`, which throws `ArgumentException` for a key that exists, an indexer that throws `KeyNotFoundException`
  for a missing key and inserts or replaces on assignment, `TryGetValue`, `ContainsKey`, `Remove`, and `Clear`.
  It cannot be enumerated.
- **`NativeQueue<T>`** is a first-in, first-out ring buffer that doubles when full. It has `Enqueue`,
  `TryDequeue`, `Dequeue`, which throws `InvalidOperationException` when empty, `TryPeek`, and `Clear`.
- The element types must be unmanaged. The indexers of arrays and lists, and the removals of lists, check their
  bounds and throw `ArgumentOutOfRangeException`.
- `IsCreated` tells whether a value was created and not disposed. A `default` collection is not created, and
  every operation on it throws `ObjectDisposedException`.
- `new NativeList<T>()`, `new NativeHashMap<TKey, TValue>()`, and `new NativeQueue<T>()` with no arguments are
  that `default` value too: C# calls the parameterless constructor every struct has, not the one with optional
  parameters. Pass at least one argument, such as `initialCapacity` or the allocator.

### The hash map

- Buckets are a power of two in number, and an entry goes to the bucket chosen by the low bits of
  `key.GetHashCode()`; a taken bucket moves the search to the next one. The map grows before it is 70% full,
  counting removed entries, and `initialCapacity` reserves room for that many entries without growing.
- Hash codes are used as they are. Keys whose hash codes differ only in their high bits, such as integers that
  are multiples of a large power of two, fall into the same buckets and make lookups slow. Give such keys a
  `GetHashCode` that mixes its bits.

## Sharing and threads

- A copy shares the memory of the original. A list, map, or queue keeps its length in native memory too, so
  every copy sees what any copy adds. A `NativeArray<T>` has a fixed length, so the same holds for it.
- Dispose a collection once, through one copy. That copy then reports `IsCreated` as false, but the other
  copies still point to the freed memory, and using them is undefined. Nothing detects it.
- The collections take no locks. Several threads may read one at the same time, and the threads of a parallel
  job may write different elements of one `NativeArray<T>` or of a list's span. Anything that changes a list's
  length, a map, or a queue must happen on one thread at a time.
- They are not components or resources, because they hold a reference to their allocator. Keep them in the
  application, in a job, or in a system's fields. For a list per entity, use a [buffer](Buffers.md).

## Disposal after jobs

`Dispose(JobHandle dependency)` disposes the collection once `dependency` completes, without making the caller
wait:

- The copy it is called on is marked disposed at once. The memory is freed by a job scheduled after
  `dependency` on the same pool, and the method returns that job's handle.
- When `dependency` is already completed or `default`, the memory is freed at once and `default` is returned.
- A collection that was already disposed returns `dependency` unchanged.

## Allocators

`INativeAllocator` has two methods: `Allocate(bytes, alignment)`, which returns an address or zero when it
fails, and `Free(address)`. The collections and the runtime turn a zero address into `OutOfMemoryException`.
Alignment is a power of two; the collections ask for at least 16 bytes, and up to 64 for larger elements.

- **`NativeAllocators.Persistent`** is the default for collections and Worlds. It calls the system's aligned
  allocation, and memory lives until it is freed. It can be used from any thread.
- **`ArenaAllocator`** takes chunks of `chunkBytes` (64 KiB by default) from a backing allocator, persistent
  by default, and hands out memory by moving a cursor forward. An allocation larger than a chunk gets a chunk of
  its own size.
  - `Free` does nothing. `Reset()` moves every cursor back to the start and keeps the chunks, so the next round
    of allocations reuses them. `Dispose()` returns the chunks to the backing allocator.
  - `UsedBytes` reports what is allocated since the last reset, and `ReservedBytes` the chunks it holds.
  - Everything allocated from an arena is invalid after `Reset()` or `Dispose()`. Disposing a collection that
    came from an arena only marks it disposed.
  - A growing list or queue leaves its previous buffer in the arena until the next reset. Give collections that
    live in an arena an initial capacity.
  - Allocation takes a lock, so one arena can be shared between threads.
- **Your own allocator** implements `INativeAllocator`. It must return memory aligned as asked, be safe to call
  from the threads that use it, and free on a thread other than the one that allocated: `Dispose(JobHandle)`
  frees from a worker.

### Allocators for Worlds

`Runtime.CreateWorld(INativeAllocator)` makes a World take its chunks, resources, and [buffers](Buffers.md) from the
allocator given, instead of the persistent one. The World frees that memory when it is disposed. An arena works too, but
it must not be reset or disposed before the World is disposed: the World reads its chunks to find the buffers to free.
A buffer that grows in an arena leaves its previous block there until the next reset.

## Memory

- After warm-up, creating the four collections from an arena, filling them, scheduling a job over an array,
  and disposing them after it allocates no managed memory on the calling thread; tests measure it.
- [Benchmarks](Benchmarks.md) compare the collections with `List<T>`, `Dictionary<TKey, TValue>`, and
  `Queue<T>`, and an arena with the persistent allocator.
