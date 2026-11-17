# Parallel systems

A system can declare that its chunks may run at the same time. Its runner then spreads the chunks over threads
the application lent to the runtime, and returns when all of them finished. Nothing runs in the background and
nothing is left pending: a parallel run is over when `Run` returns, like any other.

Parallelism is opt-in twice. A runtime uses no extra thread unless it is given a pool, and a system runs on one
thread unless it is marked.

## Example

This complete `Program.cs` runs a parallel system, does the same traversal by hand, and runs the system again
after the workers are gone:

```csharp
using System;
using System.Threading;
using Roxy.Entities;

// The application owns the workers. Three of them and the calling thread make four threads.
using var workers = new WorkerPool(3);
var runtime = new RuntimeBuilder().AddModule<GameModule>().UseWorkers(workers).Build();
using var world = runtime.CreateWorld();

for (var index = 0; index < 50_000; index++)
{
  var entity = world.Create();
  world.Add(entity, new Position { X = index });
  world.Add(entity, new Velocity { X = 2 });
}

world.SetResource(new DeltaTime { Seconds = 0.5f });

// A parallel system is prepared and run like any other. Run returns when every chunk finished.
var move = MoveSystem.Prepare(world);
move.Run(default);

// By hand: the same traversal a parallel runner makes, with work written as a class.
var positions = world.Query().Read<Position>().Prepare();
var total = new Total();
using (var scope = positions.Read())
{
  scope.ForEachParallel(total);
}

Console.WriteLine(total.Sum); // 1250025000 (the sum of 0 to 49,999, plus one for each entity)

// Without its workers a parallel system still runs, on the calling thread, with the same result.
workers.Dispose();
move.Run(default);
total = new Total();
using (var scope = positions.Read())
{
  scope.ForEachParallel(total);
}

Console.WriteLine(total.Sum); // 1250075000

[Module]
public partial struct GameModule;

[Component]
public struct Position : IComponent
{
  public float X;
}

[Component]
public struct Velocity : IComponent
{
  public float X;
}

public struct DeltaTime
{
  public float Seconds;
}

// Each call writes only the row it was given, and the resource is only read: nothing is shared.
[System]
[Parallel]
public readonly partial struct MoveSystem : ISystem
{
  public void Execute(ref Position position, in Velocity velocity, [Resource] in DeltaTime delta)
    => position.X += velocity.X * delta.Seconds;
}

// Execute runs for different chunks at the same time, so what it keeps outside the chunk is shared. Here each
// call adds up its own chunk in a local and touches the shared total once, atomically.
public sealed class Total : IReadChunkWork
{
  private long _sum;

  public long Sum => Interlocked.Read(ref _sum);

  public void Execute(QueryReadChunk chunk)
  {
    long sum = 0;
    foreach (var position in chunk.Read<Position>())
    {
      sum += (long)position.X;
    }

    Interlocked.Add(ref _sum, sum);
  }
}
```

## The worker pool

- `new WorkerPool(workers)` creates that many dedicated background threads. The thread that runs a system works
  too, so three workers mean four threads. Zero is valid and creates none; a negative number is rejected.
- `RuntimeBuilder.UseWorkers(pool)` lends the pool to the runtime, and every World the runtime creates uses it.
  Calling it again replaces the pool. Without the call, everything runs on the calling thread.
- The application owns the pool. A runtime never disposes it, and one pool can serve several runtimes.
- `Dispose()` waits for the work in progress, ends the threads, and waits for them. It can be repeated. A
  disposed pool is not an error for whoever still holds it: parallel systems go on running, on the calling
  thread. Disposing a pool from inside the work it is running throws `InvalidOperationException`.
- Idle workers are blocked and cost nothing. Waking a blocked thread is slow, though, and work comes in bursts,
  so a worker that just finished spins for at most a tenth of a millisecond looking for more work before it
  blocks, and the calling thread spins as briefly before it waits for the others.
- Leave processors free for the rest of the application: a pool with one worker per logical processor has the
  workers competing with everything else, and in a virtual machine with the host as well. A run then waits for
  the slowest thread and can end up slower than on one thread.
- A pool does one piece of work at a time. If two Worlds ask at the same moment from different threads, the
  second one does its work alone instead of waiting, and so does work started from a worker thread.

## Marking a system

- `[Parallel]` goes on the system, next to `[System]`. Preparing it, running it, giving it inputs, adding it to
  a [schedule](Schedules.md), and ordering it with `[RunBefore<T>]` and `[RunAfter<T>]` are all unchanged.
- Every selected chunk runs exactly once. The order of the chunks and the thread of each one are unspecified.
  Inside a chunk, the rows are visited in order on one thread.
- `Run` returns when every chunk finished. The calling thread holds the access to the World for the whole run,
  so nothing else can touch the World in the meantime, exactly as in a sequential run.
- Filters, optional components, change filters, and components that can be disabled behave as in a sequential
  run. A system whose `Execute` only writes the columns of its own row leaves the same result either way.
- The system value and every input are copied once per run, as always. A `[Resource] in T` is copied once per
  run too, into what the threads share; since nothing can write a resource during the run, the value is the one
  the World holds.
- A warmed-up run allocates no managed memory on the calling thread.
- `Run` of a parallel runner cannot be called again from inside its own `Execute`.

## Recording commands

- A parallel system declares a `CommandBuffer` in `Execute` and records into it like any other system. `Run`
  takes the buffer in the same place, and a [schedule](Schedules.md) hands it the buffer of its group.
- Each thread records into a buffer of its own. When every chunk is done, what they recorded is added to the
  buffer the run was given in the order of the chunks, and inside each chunk in the order it was recorded: the
  sequence the same system records without `[Parallel]`. The buffer ends the same with any number of threads,
  so playing it back gives the same World.
- What was in the buffer before the run stays before, and what is recorded afterwards comes after.
- An entity created with `commands.Create()` is a target only for the `Execute` call that created it. Kept for
  a later call, or passed to `Resolve` after playback, it is refused: the name it had belonged to a buffer of
  one thread, and the run does not keep it. A sequential system has no such limit.
- If `Execute` throws, nothing the run recorded is added to the buffer; what it held before is untouched. A
  sequential system leaves in the buffer what it recorded up to the row that failed, which has no stable
  meaning across threads.
- Every command is counted once in the [statistics](Memory-and-Observability.md#statistics).

## What a parallel system must not do

- **Write a resource.** A `[Resource] ref T` is one value for the World, and every thread would write it. It
  does not compile ([ROXY0122](diagnostics/ROXY0122.md)).
- **Share an object without protecting it.** A field of the system that holds a reference points at the same
  object on every thread. This is reported as a warning ([ROXY0124](diagnostics/ROXY0124.md)), because the
  compiler cannot tell whether the object is safe to share; suppress it where the system is declared when it
  is.

The runtime protects the columns of a chunk, which belong to one thread at a time, and nothing else. Static
state, pointers, and whatever `Execute` reaches through other calls are the author's to keep safe, and nothing
reports them.

`[Parallel]` on a type that is not a system does nothing and is reported
([ROXY0125](diagnostics/ROXY0125.md)).

## When it runs on one thread

A parallel system runs entirely on the calling thread, through the same code and with the same result, when:

- the runtime has no pool, or the pool has no workers or was disposed;
- the pool is busy with other work, or the run was started from a worker thread;
- the run selects fewer than 16 chunks.

Waking a thread costs about as much as a few chunks of light work, so a run uses one thread for every 8 chunks
it selects, counting the calling thread, and never more than the pool has. A small World therefore gains
nothing from `[Parallel]` and loses nothing either. A system with heavy work per row over few chunks uses fewer
threads than it could; there is no setting for that yet. Whether a system gains is something to
[measure](Benchmarks.md), not to assume.

## Failures

- If `Execute` throws on any thread, the other threads finish the chunk they are on and take no new one. `Run`
  then throws that same exception on the calling thread.
- If several threads fail, the exception of the earliest chunk is the one thrown, and the others are dropped.
- Nothing is rolled back: what was written stays written. Access to the World is released, and the runner and
  the pool stay usable.
- In a schedule, the [failure rules of a schedule](Schedules.md#failures) apply as for any system.

## By hand

The generated runner uses a public form that also works with a query written by hand:

- `QueryReadScope.ForEachParallel(IReadChunkWork)` and `QueryWriteScope.ForEachParallel(IWriteChunkWork)` run
  the work once on every chunk the query selects, with everything above: the same threads, the same rule for
  few chunks, the same failures.
- The work is an object with one method, `Execute`, which receives a chunk. It is called for different chunks
  at the same time, so its fields are shared between threads. The chunk must not be used after the call
  returns.
- Nothing checks what the work shares. The diagnostics above apply to generated systems only.
- The work cannot start another parallel traversal of the same prepared query.
