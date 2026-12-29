# Schedules

A schedule runs the systems of a World in an order the application writes down once. Systems are placed in
groups; each group runs its systems in order and then plays back the commands they recorded, before the next
group starts. The application decides when a schedule runs: the runtime still knows nothing about frames or
time.

A schedule is optional. Preparing runners and calling `Run` on each one by hand, as described in
[systems and modules](Systems-and-Modules.md), remains fully supported.

## Example

This complete `Program.cs` builds a schedule with two groups and runs it several times:

```csharp
using System;
using Roxy.Entities;

var runtime = new RuntimeBuilder().AddModule<GameModule>().Build();
using var world = runtime.CreateWorld();

var nest = world.Create();
world.Add(nest, new Spawner { Remaining = 2 });

// Values that change from run to run are resources the application updates.
world.SetResource(new DeltaTime { Seconds = 0.5f });
world.SetResource(new Census());

// No system here declares an order, so each group runs its systems as written. Each group plays its
// commands back when it ends.
using var schedule = world.Schedule()
  .Group("Simulation", group => group
    .Add<SpawnSystem>()
    .Add(new MoveSystem(speed: 2)))
  .Group("Bookkeeping", group => group
    .Add<CensusSystem>())
  .Build();

schedule.Run();
Report(); // 1 0 (the entity spawned in Simulation already exists for Bookkeeping)

world.SetResource(new Census());
schedule.Run();
Report(); // 2 1 (the first entity moved; the second was spawned after MoveSystem ran)

world.SetResource(new DeltaTime { Seconds = 1 });
world.SetResource(new Census());
schedule.Run();
Report(); // 2 5 (the spawner is exhausted; both entities moved by 2)

// One group can run on its own, which lets groups run at different rates.
schedule.Run("Simulation");
Report(); // 2 5 (Bookkeeping did not run, so the census is unchanged)

world.SetResource(new Census());
schedule.Run("Bookkeeping");
Report(); // 2 9

Console.WriteLine(world.EntityCount); // 3

void Report()
{
  using var read = world.Read();
  var census = read.Resource<Census>();
  Console.WriteLine($"{census.Count} {census.TotalX}");
}

[Module]
public partial struct GameModule;

[Component]
public struct Position : IComponent
{
  public float X;
}

[Component]
public struct Spawner : IComponent
{
  public int Remaining;
}

public struct DeltaTime
{
  public float Seconds;
}

public struct Census
{
  public int Count;
  public float TotalX;
}

// A system cannot create entities while it runs, so it records the creation in the buffer of its group.
[System]
public readonly partial struct SpawnSystem : ISystem
{
  public void Execute(ref Spawner spawner, CommandBuffer commands)
  {
    if (spawner.Remaining == 0)
    {
      return;
    }

    spawner.Remaining--;
    commands.Add(commands.Create(), new Position());
  }
}

[System]
public readonly partial struct MoveSystem(float speed) : ISystem
{
  public void Execute(ref Position position, [Resource] in DeltaTime delta)
    => position.X += speed * delta.Seconds;
}

[System]
public readonly partial struct CensusSystem : ISystem
{
  public void Execute(in Position position, [Resource] ref Census census)
  {
    census.Count++;
    census.TotalX += position.X;
  }
}
```

## Building

- `world.Schedule()` starts a schedule for that World. A World can have several schedules.
- A schedule is an ordered list of groups, and a group is an ordered list of systems. Groups do not nest, and
  every system belongs to a group. Groups run in the order written. Inside a group, systems run in the order
  they were added, except where a system [declares an order](#order).
- `Group(name, configure)` adds a group. Names are compared ordinally and must be unique and not empty. A group
  without systems is valid.
- `Add<TSystem>()` adds a system with its default value. `Add(system)` adds a configured value, copied at that
  moment. The same system type can be added more than once, with different values.
- `Build()` orders the systems of every group and then prepares them for the World. It fails when the declared
  order [cannot be satisfied](#order-that-cannot-be-satisfied), and like preparing a runner does, for example
  when a component is not registered. In both cases no schedule is created.
- A schedule does not own its World. Dispose it when it is no longer needed: it holds one command buffer per
  group. Disposal is idempotent and works after the World was disposed.

## What can be scheduled

- Any system the generator produced a runner for, as long as it has no `[Input]` parameter. A schedule calls
  the systems itself, so there is no caller to supply an input; use a [resource](Resources.md) for values that
  change from run to run.
- Adding a system that has an `[Input]` does not compile. The error comes from the compiler, not from a `ROXY`
  rule: `CS0315`, saying the system cannot be used as the type parameter of `Add` because there is no conversion
  to `ISchedulable<T>`. Such a system still works outside a schedule, with its runner called by hand.
- A query written by hand is not a system and cannot be added.
- A [parallel system](Parallel-Systems.md) is added like any other. Its chunks run on several threads, but the
  systems of a group still run one after another: the next one starts when it finished. What it records goes
  into the buffer of its group, in the place and order a sequential system would leave it.

## Order

A system can declare which systems it runs before and after, so the place where a schedule is built does not
have to know. This complete `Program.cs` adds two systems in the wrong order and lets the schedule fix it, and
then shows a schedule that cannot be built:

```csharp
using System;
using Roxy.Entities;

var runtime = new RuntimeBuilder().AddModule<GameModule>().Build();
using var world = runtime.CreateWorld();

world.Add(world.Create(), new Position { X = 2 });
world.SetResource(new Sample());

// DampSystem is added first, but it declares that it runs after MoveSystem.
using var schedule = world.Schedule()
  .Group("Simulation", group => group
    .Add<DampSystem>()
    .Add<MoveSystem>())
  .Build();

schedule.Run();
using (var read = world.Read())
{
  Console.WriteLine(read.Resource<Sample>().X); // 6 (moved to 12, then halved; in the order added, it would be 11)
}

// Two systems that each want to run before the other cannot be ordered, so no schedule is created.
try
{
  world.Schedule()
    .Group("Simulation", group => group
      .Add<ChaseSystem>()
      .Add<FleeSystem>())
    .Build();
}
catch (ScheduleOrderException exception)
{
  Console.WriteLine(exception.Group); // Simulation
  Console.WriteLine(string.Join(" -> ", exception.Systems)); // ChaseSystem -> FleeSystem -> ChaseSystem
}

[Module]
public partial struct GameModule;

[Component]
public struct Position : IComponent
{
  public float X;
}

public struct Sample
{
  public float X;
}

[System]
public readonly partial struct MoveSystem : ISystem
{
  public void Execute(ref Position position)
    => position.X += 10;
}

[System]
[RunAfter<MoveSystem>]
public readonly partial struct DampSystem : ISystem
{
  public void Execute(ref Position position, [Resource] ref Sample sample)
  {
    position.X *= 0.5f;
    sample.X = position.X;
  }
}

[System]
[RunBefore<FleeSystem>]
public readonly partial struct ChaseSystem : ISystem
{
  public void Execute(ref Position position)
    => position.X += 1;
}

[System]
[RunBefore<ChaseSystem>]
public readonly partial struct FleeSystem : ISystem
{
  public void Execute(ref Position position)
    => position.X -= 1;
}
```

- `[RunBefore<T>]` and `[RunAfter<T>]` go on the system, next to `[System]`, and can be repeated. `T` is another
  system. Declaring a relation on either side is enough; declaring it on both is harmless.
- A constraint belongs to the system type. It applies to every value of that type that is added, and to every
  value of the type it names.
- A constraint only orders systems of the same group. One that names a system the schedule does not contain, or
  that is only in another group, is ignored, unless the order of the groups
  [contradicts it](#order-that-cannot-be-satisfied).
- Systems that no constraint relates keep the order they were added in. Among the systems that are free to run
  next, the one added first always runs first, so a schedule without constraints runs exactly as written.
- The order is decided once, in `Build()`. It is not a priority and there is no way to say "first" or "last".
- Order is not playback. Running after a system does not make its recorded commands visible: every command of
  a group is still played back when the group ends. A system that must see what another one recorded belongs
  in a later group.
- The compiler reports the mistakes it can see in one declaration: a system that names itself
  ([ROXY0118](diagnostics/ROXY0118.md)), the same system named before and after
  ([ROXY0119](diagnostics/ROXY0119.md)), a repeated constraint ([ROXY0120](diagnostics/ROXY0120.md)), and a
  constraint that no schedule can use ([ROXY0121](diagnostics/ROXY0121.md)). A cycle between systems depends
  on what a schedule contains, so it is only found when the schedule is built.

### Order that cannot be satisfied

`Build()` throws `ScheduleOrderException` before preparing any system. `Group` is the group of the failing
system or cycle, and `Systems` lists the systems involved.

| Situation                                                                                                                                       | `Systems`                                                                                                                | `OtherGroup`                  |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------ | ----------------------------- |
| A system names itself. This can only come from a system that implements the scheduling contract by hand; on a generated one it does not compile | That system                                                                                                              | null                          |
| A system runs before a system of an earlier group, or after a system of a later group                                                           | The system that declares the constraint, then the one it names                                                           | The group of the named system |
| The constraints of a group form a cycle                                                                                                         | The path, starting at the member that was added first: each system runs before the next, and the last is the first again | null                          |

## Concurrent groups

A group can let systems that do not conflict run at the same time, on the workers the runtime was lent (see
[parallel systems](Parallel-Systems.md#the-worker-pool)). This complete `Program.cs` has two systems that run
together and a third that waits for them:

```csharp
using System;
using Roxy.Entities;

using var workers = new WorkerPool(3);
var runtime = new RuntimeBuilder().AddModule<GameModule>().UseWorkers(workers).Build();
using var world = runtime.CreateWorld();

for (var index = 0; index < 10_000; index++)
{
  var entity = world.Create();
  world.Add(entity, new Position { X = index });
  world.Add(entity, new Hunger { Value = index % 10 });
}

world.SetResource(new Tick { Seconds = 1 });

// Walk and Starve write different components and only read Tick, so they run at the same time. Settle writes
// positions too, so it waits for the batch before it.
using var schedule = world.Schedule()
  .Group("Simulation", group => group
    .RunConcurrently()
    .Add<WalkSystem>()
    .Add<StarveSystem>()
    .Add<SettleSystem>())
  .Build();

schedule.Run();

var query = world.Query().Read<Position>().Read<Hunger>().Prepare();
using (var scope = query.Read())
{
  long positions = 0;
  long hunger = 0;
  foreach (var chunk in scope)
  {
    foreach (var position in chunk.Read<Position>())
    {
      positions += (long)position.X;
    }

    foreach (var value in chunk.Read<Hunger>())
    {
      hunger += value.Value;
    }
  }

  Console.WriteLine(positions); // 100010000 (every position walked one and was then doubled)
  Console.WriteLine(hunger);    // 55000 (every hunger grew by one)
}

Console.WriteLine(world.EntityCount); // 11000 (one entity recorded for every hunger that reached ten)

[Module]
public partial struct GameModule;

[Component]
public struct Position : IComponent
{
  public float X;
}

[Component]
public struct Hunger : IComponent
{
  public int Value;
}

public struct Tick
{
  public float Seconds;
}

[System]
public readonly partial struct WalkSystem : ISystem
{
  public void Execute(ref Position position, [Resource] in Tick tick)
    => position.X += tick.Seconds;
}

[System]
public readonly partial struct StarveSystem : ISystem
{
  public void Execute(ref Hunger hunger, [Resource] in Tick tick, CommandBuffer commands)
  {
    hunger.Value += (int)tick.Seconds;
    if (hunger.Value == 10)
    {
      // Recorded into a buffer of its own while Walk runs, and handed to the group in the order of the group.
      commands.Add(commands.Create(), new Hunger { Value = 0 });
    }
  }
}

[System]
public readonly partial struct SettleSystem : ISystem
{
  public void Execute(ref Position position)
    => position.X *= 2;
}
```

### What runs together

- `RunConcurrently()` on the group builder asks for it. A group that does not ask runs exactly as before.
- Every system declares what it reads and writes. The generator writes that declaration from the parameters of
  `Execute`:

  | In the signature                                                  | Declared                             |
  | ----------------------------------------------------------------- | ------------------------------------ |
  | `ref T`, `OptionalWrite<T>`, `WriteBuffer<T>`                     | a write of `T`                       |
  | `in T`, `OptionalRead<T>`, `ReadBuffer<T>`, `[WithChanged<T>]`    | a read of `T`                        |
  | `WriteLookup<T>`, `WriteBufferLookup<T>`                          | a write of `T`                       |
  | `ReadLookup<T>`, `ReadBufferLookup<T>`                            | a read of `T`                        |
  | `[Resource] ref T` / `[Resource] in T`                            | a write / a read of the resource `T` |
  | `Entity`, `CommandBuffer`, `[WithAll]`, `[WithAny]`, `[WithNone]` | nothing                              |

- Two systems conflict when they touch the same component or resource and at least one writes it.
- When the schedule is built, the group, already in its [final order](#order), is cut into consecutive batches.
  A system joins the current batch when it conflicts with none of its systems and declares no order with any
  of them, in either direction; otherwise it starts the next batch. A batch starts when the previous one
  finished.
- The same system added twice shares a batch with itself only when it writes nothing.

### What stays the same

- The result is the one of the same group run in sequence: inside a batch, no system writes what another reads
  or writes.
- The commands of every system reach the buffer of the group in the order of the group, and the buffer is still
  played back when the group ends.
- A `DeferredEntity` created by a system of a batch of several is only a target while that system runs.
- A [parallel system](Parallel-Systems.md) in a batch with others goes through its chunks on its own thread.
- Without workers, or when the pool is busy, a batch runs its systems one after another, with the same rules.

### Systems written by hand

- A type that implements `ISchedulable<T>` by hand declares what it touches in `DeclareAccess(ScheduleAccess)`,
  with `Read<T>()`, `Write<T>()`, `ReadResource<T>()` and `WriteResource<T>()`. One that does not declare
  anything is treated as touching everything, so it always runs on its own.
- While a batch runs, the World checks every acquisition against the others that are held. A system that
  touches more than it declared fails there with `InvalidOperationException`, naming the component or resource,
  instead of racing with another system.
- Through a write scope, `Resource<T>()` counts as writing the resource. Use `ReadResource<T>()` on the scope to
  read one, so that systems that only read it can run together.

### When a system of a batch fails

- The other systems of the batch still run to the end, so the outcome does not depend on which thread was
  faster. No later batch starts.
- The exception that leaves `Run` is the one of the failed system that comes first in the group. The commands of
  the group are discarded, as in any [failure](#failures).

## Running

- `Run()` runs every group in order. `Run(name)` runs one group; an unknown name throws `ArgumentException`.
- Within a group, systems run in the order decided when the schedule was built: the order they were added,
  adjusted by the [constraints](#order) they declare. Running never sorts anything.
- Running requires that no access is active on the World, so a schedule cannot be run from inside a system or
  while a scope is open.
- Archetypes created between runs are picked up automatically, as with any runner.

## Commands

- Each group has one command buffer. A system receives it by declaring a `CommandBuffer` parameter in
  `Execute`; every system of the group that asks gets the same buffer.
- When the last system of a group finishes, the schedule plays the buffer back, if anything was recorded, and
  only then starts the next group. What a group records does not exist for the systems of that same group and
  does exist for the next one.
- A system only records. Playing a buffer back from `Execute` is reported
  ([ROXY0110](diagnostics/ROXY0110.md)).
- See [command buffers](Command-Buffers.md) for what can be recorded, including the creation of entities.

## Failures

Nothing is rolled back, access to the World is released in every case, and the schedule stays usable: the next
run starts with clean buffers.

| Situation                     | What happens                                                                                                                                                                              |
| ----------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Execute` throws              | The exception leaves `Run`. The systems and groups after it do not run. The commands the group had recorded are discarded, not played back. Earlier writes to columns and resources stay. |
| A resource is missing         | The system fails before its first row; the row above applies.                                                                                                                             |
| The playback of a group fails | `Run` throws `SchedulePlaybackException`, with the group name and the `PlaybackResult`. The applied prefix stays applied, as in any playback, and the groups after it do not run.         |

The discarded commands leave no record of their own; the exception that caused the discard is the signal.

## Cost

A schedule adds a small fixed cost per group and one interface call per system on top of what the runners
cost. It is [measured](Benchmarks.md) against the same systems called by hand. A concurrent group adds, per
batch of several systems, the handover of their commands and the wake-up of the workers; whether a group gains
from running concurrently depends on how much work its systems do, and is something to measure.
