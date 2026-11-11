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

// The order is exactly the one written here. Each group plays its commands back when it ends.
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
  every system belongs to a group. Nothing is sorted or inferred: the order is the one in the code.
- `Group(name, configure)` adds a group. Names are compared ordinally and must be unique and not empty. A group
  without systems is valid.
- `Add<TSystem>()` adds a system with its default value. `Add(system)` adds a configured value, copied at that
  moment. The same system type can be added more than once, with different values.
- `Build()` prepares every system for the World. It fails like preparing a runner does, for example when a
  component is not registered, and then no schedule is created.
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

## Running

- `Run()` runs every group in order. `Run(name)` runs one group; an unknown name throws `ArgumentException`.
- Within a group, systems run in the order they were added.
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

| Situation | What happens |
| --- | --- |
| `Execute` throws | The exception leaves `Run`. The systems and groups after it do not run. The commands the group had recorded are discarded, not played back. Earlier writes to columns and resources stay. |
| A resource is missing | The system fails before its first row; the row above applies. |
| The playback of a group fails | `Run` throws `SchedulePlaybackException`, with the group name and the `PlaybackResult`. The applied prefix stays applied, as in any playback, and the groups after it do not run. |

The discarded commands leave no record of their own; the exception that caused the discard is the signal.

## Cost

A schedule adds a small fixed cost per group and one interface call per system on top of what the runners
cost. It is [measured](Benchmarks.md) against the same systems called by hand.
