# Benchmarks

```powershell
dotnet run --project benchmarks/Roxy.Entities.Benchmarks/Roxy.Entities.Benchmarks.csproj -c Release -- --quick
dotnet run --project benchmarks/Roxy.Entities.Benchmarks/Roxy.Entities.Benchmarks.csproj -c Release
```

## What is measured

- **Sequential traversal.** The same per-row work, done four ways over the same data: an array baseline, a
  prepared query with typed column access, the same query with column handles, and a generated system runner.
- **Resources in runners.** Two more runners do that work scaled by one, taking the scale from a per-run input
  and from a World resource. They are compared with each other, since both do one more multiplication per row
  than the four above: the difference is the cost of looking a resource up once per run and of reading it
  through a reference on every row.
- **Change filters.** A runner with a change filter when nothing changed, which acquires access and skips
  every chunk. It is reported with the operation count of the plain runner, so its line reads as the cost per
  row not visited.
- **Components that can be disabled.** The same work as the plain runner over a column that can be disabled,
  with every row enabled. The difference is the cost of asking for every row whether it is selected. It has a
  World of its own, because the bit column changes how many entities fit in a chunk.
- **Change tracking** has no scenario of its own: every write in the scenarios above already stamps a version,
  so its cost shows as the difference of those scenarios from a run made before it existed.
- **Schedules.** The same three systems run through a schedule and by calling their runners by hand. The
  difference is what a schedule adds per system.
- **Concurrent groups.** Four systems that each write a different component, as one group in sequence and as
  one [concurrent group](Schedules.md#concurrent-groups), where they form a single batch, at several sizes and
  with one worker per remaining logical processor.
- **Parallel runners.** The same work as the plain runner through a [parallel](Parallel-Systems.md) one, at
  several sizes: the plain runner as the reference, the parallel runner without workers, which shows what it
  costs on the calling thread alone, and the parallel runner with one worker per remaining logical processor.
  The work per row is light and bound by memory, so this is close to the least a parallel system gains.
- **Commands from parallel runners.** One command with a value recorded for every row, by a sequential system
  as the reference, by the parallel one without workers, and by the parallel one with workers. The second shows
  what recording through the buffer of a thread and handing the commands over costs on its own.
- **Jobs on their own.** A [job](Jobs.md) that adds one to a counter, run on the calling thread as the
  reference, scheduled and completed one at a time without workers and with workers, and scheduled as a chain
  where each job depends on the previous one and only the last is completed. The difference from the reference
  is what scheduling, waking a worker, and completing cost per job.
- **Parallel jobs.** The same per-element work over native arrays, at several sizes: a loop over spans as the
  reference, a parallel-for job without workers, which shows what calling `Execute` once per index costs, and a
  parallel-for job and a batch job with workers, both with batches of 4,096 indices. The work is light and bound
  by memory, like that of the parallel runners.
- **Native collections.** `NativeList<T>`, `NativeHashMap<TKey, TValue>`, and `NativeQueue<T>` against
  `List<T>`, `Dictionary<TKey, TValue>`, and `Queue<T>`: adding to a list, inserting into and looking up in a
  map, and enqueuing and dequeuing. Every collection has its capacity before the interval, so none pays for
  growth.
- **Allocators.** Allocating blocks of 64 bytes and releasing them, one by one with the persistent allocator and
  all at once by resetting an `ArenaAllocator`.
- **Snapshots.** Writing a World into a reused buffer and restoring it into a new, empty World, reported per
  entity, with the size of the snapshot. The same snapshot is also restored with one component converted, into a type
  of the same size and into one twice as large, which splits the chunks.
- **Random lookup.** The same entities, in the same random order, through `Get` of a write scope and through a
  `WriteLookup<T>` with a `ReadLookup<T>`, and then only reading, through `Get` of a read scope and through a
  `ReadLookup<T>`. Compare the two of each pair with each other, and all four with sequential traversal.
- **Hierarchies.** One run of the [transform system](Hierarchies.md) over entities without parents, with and without
  workers, over hierarchies of four, over one parent of all the others, and over one chain: when nothing changed, when one in a hundred moved, and when all
  did. The reference is a loop over arrays that computes everything, parents first. Then a run that attaches every child, and
  one that destroys the hierarchies whose root was destroyed, and [cloning](Hierarchies.md#cloning) hierarchies of four
  without the run that follows. Reported per entity of the World.
- **Buffers.** Eight integers per entity, appended one by one and then read, in a [buffer](Buffers.md) inside the chunk,
  in a buffer outside it, in a component with an array of fixed length, and in one `NativeList<T>` per entity. The
  buffer inside the chunk is also traversed by a generated system. Every list has its room before the interval, so none
  pays for growth.
- **Creating and saving buffers.** The same eight integers, inside the chunk and outside it, reported per entity:
  creating entities with them by playing a command buffer back and with a blueprint all at once, appending half of them
  with commands, and writing and restoring a snapshot.
- **Cloning.** [Copies](Cloning.md) of one entity next to entities with the same components created from a blueprint, many
  at once and one by one: with one, three, and six components, with a buffer outside the chunk, and with a handle to itself.
  Then groups of five entities, and copies recorded in a command buffer and played back. Reported per entity created.
- **Immediate structural changes:** create and destroy, add and remove, and create with one component.
- **Cleanup components:** destroying entities with two components, directly and with commands, when neither is a
  [cleanup component](Cleanup-Components.md) and when one is, which includes removing it afterwards. Reported per entity.
- **Changes through a query:** destroying, adding a tag, adding a value, and removing a value of
  [every entity of a query](Queries.md#changing-every-entity), and adding a value to every other entity of each chunk.
  Each is done through the query and by traversing it, recording a command for each entity, and playing the commands back.
  The playback is also timed without the recording. Reported per changed entity.
- **Questions about a query:** `Count` with and without a component that can be disabled, next to a traversal that counts,
  and `IsEmpty`. Reported per question, not per entity.
- **Command buffers:** recording with reserved capacity and with growth, playback with and without structural
  changes, and recording and playing back the creation of entities with one component, to compare with the
  immediate equivalent. The same with a component that holds a handle, which names an entity that exists or
  [one that the buffer creates](Command-Buffers.md#referring-to-a-deferred-entity).
- **Creation by number of components:** entities with one, three, and six components, created with `Create` and
  `Add` on the World, by playing a command buffer back, and with a blueprint one by one and all at once, reported
  per entity. The payload growth of each sample counts the chunks allocated on the way.

## How it is measured

- Each scenario validates a checksum or a final state and exits nonzero on divergence. The sequential variants
  must agree before any of them is timed.
- Only the body is timed; setup, reset, checksums, and statistics snapshots stay outside the interval.
- Managed bytes are counted on the calling thread only, so they do not include what worker threads allocate.
- Quick mode uses 1,025 entities or elements and two samples, 10,000 for the changes through a query and the hierarchies, 100,000 for
  the parallel runners and parallel jobs, and 1,000 single jobs. The full mode includes chunk-capacity boundaries
  and one million entities, with seven samples after three warm-ups.
- The project disables tiered compilation so the fixed warm-ups time optimized code. Dynamic PGO is therefore
  not reflected.

## Reading the results

Results are printed with their runtime, OS, and CPU context and are specific to that machine. They are not
performance targets, and CI never enforces timings. The array baseline itself varies between runs on a busy
machine; small differences between variants are within that noise.
