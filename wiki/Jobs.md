# Jobs

A job is a struct with an `Execute` method that a [worker pool](Parallel-Systems.md#the-worker-pool) runs
apart from any World. Jobs suit work that is not a traversal of components: filling a buffer, building a
lookup table, preparing data for the next frame. Each `Schedule` returns a `JobHandle`, and handles chain jobs
into dependencies.

## Example

This complete `Program.cs` fills an array in parallel, scales it in batches once the fill is done, sums it in a
single job, and waits for the sum:

```csharp
using System;
using Roxy.Entities;
using Roxy.Entities.Collections;

using var workers = new WorkerPool(3);
using var values = new NativeArray<int>(1_000);
using var total = new NativeArray<long>(1);

var fill = new FillJob { Values = values }.Schedule(workers, values.Length, batchCount: 64);
var scale = new ScaleJob { Values = values, Factor = 2 }.Schedule(workers, values.Length, batchCount: 256, fill);
var sum = new SumJob { Values = values, Total = total }.Schedule(workers, scale);

sum.Complete();              // waits for the sum and, through it, for fill and scale
Console.WriteLine(total[0]); // 999000

// Without a pool, or with a pool of zero workers, Schedule runs the job at once and returns a completed handle.
var inline = new SumJob { Values = values, Total = total }.Schedule(null);
Console.WriteLine(inline.IsCompleted); // True

// A job that throws fails its handle, and every job scheduled after it fails without running.
var failing = new FailJob().Schedule(workers);
var skipped = new SumJob { Values = values, Total = total }.Schedule(workers, failing);
try
{
  skipped.Complete();
}
catch (InvalidOperationException exception)
{
  Console.WriteLine(exception.Message); // broken
}

public struct FillJob : IJobParallelFor
{
  public NativeArray<int> Values;

  public void Execute(int index) => Values[index] = index;
}

public struct ScaleJob : IJobParallelForBatch
{
  public NativeArray<int> Values;
  public int Factor;

  public void Execute(int startIndex, int count)
  {
    foreach (ref var value in Values.AsSpan().Slice(startIndex, count))
    {
      value *= Factor;
    }
  }
}

public struct SumJob : IJob
{
  public NativeArray<int> Values;
  public NativeArray<long> Total;

  public void Execute()
  {
    long sum = 0;
    foreach (var value in Values.AsReadOnlySpan())
    {
      sum += value;
    }

    Total[0] = sum;
  }
}

public struct FailJob : IJob
{
  public void Execute() => throw new InvalidOperationException("broken");
}
```

## Kinds of job

| Interface              | `Execute`                            | Scheduled with                                    | Runs                                                               |
| ---------------------- | ------------------------------------ | ------------------------------------------------- | ------------------------------------------------------------------ |
| `IJob`                 | `Execute()`                          | `Schedule(workers, dependsOn)`                    | Once, on one thread                                                |
| `IJobFor`              | `Execute(int index)`                 | `Schedule(workers, count, dependsOn)`             | Once per index, in order, on one thread                            |
| `IJobParallelFor`      | `Execute(int index)`                 | `Schedule(workers, count, batchCount, dependsOn)` | Once per index, on several threads                                 |
| `IJobParallelForBatch` | `Execute(int startIndex, int count)` | `Schedule(workers, count, batchCount, dependsOn)` | Once per range of at most `batchCount` indices, on several threads |

- A job is a `struct`. `Schedule` and `Run` are extension methods constrained to structs, so a job is never
  boxed and the scheduler stores it in a typed slot.
- `batchCount` is how many indices one thread claims at a time. Small batches spread uneven work better; large
  ones claim less often. The last batch can be shorter. It must be positive.
- `IJobParallelForBatch` gets a whole range at once, which lets `Execute` loop over a span instead of being
  called once per index.
- `Run(...)` executes a job on the calling thread, without a pool or a handle. On an `IJobParallelForBatch` it
  makes a single call with the range `(0, count)`.

## Data in a job

- The scheduler copies the job when it is scheduled, and `Run` works on a copy as well. Fields that `Execute`
  assigns are not seen by the caller afterwards. Results go through memory that the job and the caller share:
  a [native collection](Native-Collections.md), whose copies share one buffer, or a reference type.
- A job can hold any field, managed ones included. Nothing checks what two jobs share: jobs that may run at
  the same time must not write the same memory, and a parallel job must only write what belongs to its own
  indices.
- A job has no access to a World. Read what it needs through a scope before scheduling it, or use a
  [parallel system](Parallel-Systems.md) for work over components.
- A native collection that a running job uses must outlive it. `Dispose(JobHandle)` frees a collection once a
  handle completes, without blocking the caller; see
  [native collections](Native-Collections.md#disposal-after-jobs).

## Handles and dependencies

- `dependsOn` makes a job wait until that handle completes. A `default` handle means no dependency.
- `JobHandle.CombineDependencies` merges two, three, or a span of handles into one that completes when all of
  them have. Merging handles that are all completed or `default` returns `default`.
- `IsCompleted` reports, without waiting, whether the job and everything it depends on finished. A `default`
  handle is always completed.
- `Complete()` waits for the job. While it waits, the calling thread runs ready jobs of the same pool instead of
  sleeping. It can be called more than once, and on a `default` handle.
- A count of zero schedules nothing and returns `dependsOn` itself.
- A handle from another pool is completed, on the calling thread, before the new job is scheduled.
- Handles are small values and can be compared. A handle refers to one scheduling: once its job has finished
  and been observed, the scheduler reuses the slot, and the old handle stays completed.

## Without workers

When `workers` is `null`, has zero workers, or was disposed, `Schedule` completes `dependsOn`, runs the job on
the calling thread before returning, and returns a `default` handle. The same code then runs on platforms without threads,
such as WebAssembly in the browser, where a pool always has zero workers.

## Failures

- An exception thrown by `Execute` is caught and kept with the handle. A parallel job stops handing out batches;
  batches already running finish.
- Every job that depends on a failed one fails too, without running, and keeps the same exception.
- `Complete()` rethrows the exception, with its original stack trace, the first time it is called on a failed
  handle. Later calls do nothing.
- Calling `Complete()` is how a failure is seen. A failed handle that is never completed keeps its slot in the
  scheduler.

## The pool

- Jobs and [parallel systems](Parallel-Systems.md) can share one pool. Workers take jobs whenever they have no
  system work. A worker that is running a job finishes its share of it before it joins the work of a system, so
  long jobs on a shared pool delay the parallel systems that wait for that worker.
- `WorkerPool.Dispose()` waits for every scheduled job, including the ones still waiting on a dependency, before
  it ends the threads.
- A disposed pool is not an error for whoever still holds it, as for parallel systems: `Schedule` then behaves
  as [without workers](#without-workers) and runs the job on the calling thread. That holds as well when the
  pool is disposed while `Schedule` is being called.

## Memory

- After warm-up, scheduling and completing jobs of all four kinds, with dependencies and combined handles,
  allocates no managed memory on the calling thread; tests measure it. The first job of each type allocates
  that type's slot storage.
- The scheduler keeps a pool of job slots that grows to the most jobs in flight at once and is never shrunk.
- [Benchmarks](Benchmarks.md) measure the cost of a job and of parallel jobs against a plain loop.
