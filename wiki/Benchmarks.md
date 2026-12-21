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
- **Random lookup** through a write scope, against sequential traversal.
- **Immediate structural changes:** create and destroy, add and remove, and create with one component.
- **Command buffers:** recording with reserved capacity and with growth, playback with and without structural
  changes, and recording and playing back the creation of entities with one component, to compare with the
  immediate equivalent.

## How it is measured

- Each scenario validates a checksum or a final state and exits nonzero on divergence. The sequential variants
  must agree before any of them is timed.
- Only the body is timed; setup, reset, checksums, and statistics snapshots stay outside the interval.
- Managed bytes are counted on the calling thread only, so they do not include what worker threads allocate.
- Quick mode uses 1,025 entities and two samples, and 100,000 entities for the parallel runners. The full mode includes chunk-capacity boundaries and one
  million entities, with seven samples after three warm-ups.
- The project disables tiered compilation so the fixed warm-ups time optimized code. Dynamic PGO is therefore
  not reflected.

## Reading the results

Results are printed with their runtime, OS, and CPU context and are specific to that machine. They are not
performance targets, and CI never enforces timings. The array baseline itself varies between runs on a busy
machine; small differences between variants are within that noise.
