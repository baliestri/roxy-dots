# Resources

A resource is a single value of a type that a World holds outside its entities: the gravity of a simulation,
the statistics of a frame, the settings of a spawner. It plays the role a singleton plays elsewhere, with one
difference: it is not an entity and is not stored in a chunk, so it cannot exist twice.

## Example

This complete `Program.cs` sets two resources, runs a system that reads one and writes the other, and reads and
changes them through scopes:

```csharp
using System;
using Roxy.Entities;

var runtime = new RuntimeBuilder().AddModule<GameModule>().Build();
using var world = runtime.CreateWorld();

// One value per type, owned by the World. Resource types need no registration and no marker.
world.SetResource(new Gravity { Y = -10 });
world.SetResource(new FallStatistics());

var ball = world.Create();
world.Add(ball, new Velocity { Y = 0 });
var feather = world.Create();
world.Add(feather, new Velocity { Y = 1 });

var fall = FallSystem.Prepare(world);
fall.Run(default, new DeltaTime { Seconds = 0.5f }); // resources are not arguments of Run
world.SetResource(new Gravity { Y = -2 });           // replaced between runs, while no scope is active
fall.Run(default, new DeltaTime { Seconds = 0.5f });

using (var read = world.Read())
{
  Console.WriteLine(read.Get<Velocity>(ball).Y);              // -6
  Console.WriteLine(read.Get<Velocity>(feather).Y);           // -5
  Console.WriteLine(read.Resource<FallStatistics>().Updates); // 4
}

using (var write = world.Write())
{
  write.Resource<FallStatistics>().Updates = 0; // a write scope hands out a mutable reference
}

Console.WriteLine(world.HasResource<Gravity>());    // True
Console.WriteLine(world.RemoveResource<Gravity>()); // True
Console.WriteLine(world.HasResource<Gravity>());    // False

try
{
  fall.Run(default, new DeltaTime { Seconds = 0.5f });
}
catch (InvalidOperationException)
{
  Console.WriteLine("missing resource"); // missing resource
}

Console.WriteLine(world.GetStatistics().ResourceCount); // 1

[Module]
public partial struct GameModule;

[Component]
public struct Velocity : IComponent
{
  public float Y;
}

public struct Gravity
{
  public float Y;
}

public struct FallStatistics
{
  public long Updates;
}

public struct DeltaTime
{
  public float Seconds;
}

[System]
public readonly partial struct FallSystem : ISystem
{
  public void Execute(ref Velocity velocity, [Resource] in Gravity gravity,
    [Resource] ref FallStatistics statistics, [Input] in DeltaTime delta)
  {
    velocity.Y += gravity.Y * delta.Seconds;
    statistics.Updates++;
  }
}
```

## Setting and removing

- Any unmanaged struct can be a resource. There is nothing to register and no interface or attribute on the
  type. A component type can also be used as a resource; the two are stored apart and do not affect each other.
- A World holds at most one resource per type. `SetResource` creates it the first time and replaces its value
  afterwards. Worlds of the same Runtime keep independent resources.
- `SetResource` and `RemoveResource` require that no access is active on the World, like structural changes.
  That is what keeps a reference borrowed from a scope valid until the scope ends.
- `HasResource<T>()` borrows nothing and is allowed at any time.
- `RemoveResource<T>()` returns whether the resource existed.

## Reading and writing

- `Resource<T>()` is available on the scopes of `World.Read()` and `World.Write()` and on the scopes of a
  [prepared query](Queries.md). A read scope returns a read-only reference; a write scope returns a mutable one.
  The scope of a prepared query for writing also has `ReadResource<T>()`, which returns a read-only reference
  and counts as a read when systems run [together](Schedules.md#concurrent-groups).
- The reference belongs to the scope. Do not keep it after the scope ends.
- Asking for a resource that does not exist throws `InvalidOperationException`.
- There is no access to a resource outside a scope.

## In systems

- A parameter of `Execute` marked with `[Resource]` refers to the resource: `in` reads it and `ref` also writes
  it. See [systems and modules](Systems-and-Modules.md) for the other kinds of parameters.
- A `ref` resource makes the run take write access, even when every column is read only.
- Resources are looked up once per run, before the first row. A run fails with `InvalidOperationException`
  when a resource is missing, even if no entity is selected, and no row has run by then.
- Resources are not arguments of `Run` and take no part in the selection of entities.
- A resource type appears in at most one `[Resource]` parameter of a system
  ([ROXY0114](diagnostics/ROXY0114.md)); the same type may still be a column or an input there.
- A system changes the value of a resource through `ref`. Creating or removing the resource itself from
  `Execute` fails, because the run holds access to the World ([ROXY0110](diagnostics/ROXY0110.md)).
- In a [schedule](Schedules.md), resources are how values that change from run to run reach the systems: the
  application sets them before running the schedule. A system with an `[Input]` cannot be scheduled.

### Resource or input

Both give a system a value that is not a column, and they differ in who owns it:

|                              | `[Resource]`                        | `[Input]`                |
| ---------------------------- | ----------------------------------- | ------------------------ |
| Owner                        | The World                           | The caller of `Run`      |
| How it reaches `Execute`     | A reference into the World's memory | A copy made once per run |
| Can be written by the system | Yes, with `ref`                     | No                       |
| Appears in `Run`             | No                                  | Yes, as an argument      |

A resource is never copied, so its size is no concern. The price is that every row reads it through a
reference, and each run looks it up by type once. Both costs are small and are
[measured](Benchmarks.md); for a small value read in a very tight loop, an input is the cheaper choice.

## Memory

- Each resource is one native allocation owned by the World, freed by `RemoveResource` and when the World is
  disposed. Replacing a value reuses the allocation.
- The World never calls `Dispose` on a value, and pointers inside a resource gain no ownership.
- `WorldStatistics.ResourceCount` and `ResourceBytes` report the resources apart from chunk payloads; see
  [memory and observability](Memory-and-Observability.md).
