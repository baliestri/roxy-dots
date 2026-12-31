# Systems and modules

A source generator turns declared systems into typed runners and registers an assembly's components through a
module. It is optional: [manual registration](Getting-Started.md) and handwritten [queries](Queries.md) remain
fully supported. See [Getting started](Getting-Started.md#referencing-the-runtime) for how to load the
generator.

## Example

This complete `Program.cs` declares a module and two systems and runs them:

```csharp
using System;
using System.Numerics;
using Roxy.Entities;

var runtime = new RuntimeBuilder().AddModule<GameModule>().Build();
using var world = runtime.CreateWorld();

// A runner is prepared once per World. Archetypes created later are picked up automatically.
var movement = MovementSystem.Prepare(world);
var regeneration = RegenerationSystem.Prepare(world);

var hero = world.Create();
world.Add(hero, new Position { Value = Vector3.Zero });
world.Add(hero, new Velocity { Value = new Vector3(1, 0, 0) });
world.Add(hero, new Health { Value = 10 });
world.Add<Player>(hero);

var rock = world.Create();
world.Add(rock, new Position { Value = new Vector3(5, 0, 0) });
world.Add(rock, new Health { Value = 10 });

// The system value and the inputs are copied once per run; the same runner serves any configuration.
movement.Run(new MovementSystem(2), new DeltaTime { Seconds = 0.5f });
regeneration.Run(default, new Health { Value = 5 });

using (var read = world.Read())
{
  Console.WriteLine(read.Get<Position>(hero).Value.X); // 1
  Console.WriteLine(read.Get<Position>(rock).Value.X); // 5 (no Velocity, so MovementSystem skips it)
  Console.WriteLine(read.Get<Health>(hero).Value);     // 15
  Console.WriteLine(read.Get<Health>(rock).Value);     // 10 (not a Player)
}

Console.WriteLine(runtime.Components.Count); // 4

// The generator completes this type with the registration of every component and tag in the assembly.
[Module]
public partial struct GameModule;

[Component]
public struct Position : IComponent
{
  public Vector3 Value;
}

[Component]
public struct Velocity : IComponent
{
  public Vector3 Value;
}

[Component]
public struct Health : IComponent
{
  public int Value;
}

[Tag]
public readonly struct Player : IComponent
{
}

public struct DeltaTime
{
  public float Seconds;
}

// ref grants read and write, in grants read only, [Input] marks a per-run value instead of a column.
[System]
public readonly partial struct MovementSystem(float speed) : ISystem
{
  public void Execute(ref Position position, in Velocity velocity, [Input] in DeltaTime delta)
    => position.Value += velocity.Value * speed * delta.Seconds;
}

// A tag is never a column; here it is a filter. A component type can also be used as an input.
[System]
[WithAll<Player>]
public readonly partial struct RegenerationSystem : ISystem
{
  public void Execute(ref Health health, [Input] in Health bonus)
    => health.Value += bonus.Value;
}
```

## Systems

- A system is a non-generic `readonly partial struct` marked with `[System]` that implements `ISystem`. Types
  that contain it must be partial and non-generic. Its fields are immutable configuration, not per-run state.
  A `readonly partial record struct` works the same way. Neither the system nor a type that contains it can be a
  `file` type, and its attributes cannot name one ([ROXY0128](diagnostics/ROXY0128.md)), because the generated code is
  in another file.
- It declares exactly one `Execute`: an instance, synchronous, non-generic method returning `void`.
- Parameters, in any order:
  - `ref T`: a component column, read and write;
  - `in T`: a component column, read only;
  - `OptionalRead<T>` or `OptionalWrite<T>`, by value: a component the entity may not have, read only or read
    and write;
  - `ReadBuffer<T>` or `WriteBuffer<T>`, by value: the [buffer](Buffers.md) of the entity, read only or read and
    write;
  - `ReadLookup<T>` or `WriteLookup<T>`, by value: access to a component of any entity, read only or read and
    write;
  - `ReadBufferLookup<T>` or `WriteBufferLookup<T>`, by value: the same for the buffer of any entity;
  - `Entity`, by value or `in`, at most once: the entity of the current row;
  - `[Input] in T`: any unmanaged per-run value, of a type at least as accessible as the system
    ([ROXY0108](diagnostics/ROXY0108.md));
  - `[Resource] in T` or `[Resource] ref T`: a [resource](Resources.md) of the World, read only or read and
    write;
  - `CommandBuffer`, by value, at most once: the [command buffer](Command-Buffers.md) the run records
    structural changes into.
- A component appears in at most one column, optional parameter, or buffer. A buffer element is not a component of its
  own, so it is only taken through the buffer types ([ROXY0129](diagnostics/ROXY0129.md)). The same type may also be used as an input
  or as a resource; there it is not a column and takes no part in the selection.
- The selection is the signature's columns and buffers plus `[WithAll<T>]`, `[WithAny<T>]`, `[WithNone<T>]`, and
  `[WithChanged<T>]`. Tags can only be used in filters and in a `ReadLookup<T>`. A system with neither columns nor buffers is
  valid and runs once per selected entity. A `[WithAll<T>]` that repeats a column or a buffer is harmless and reported as a
  suggestion ([ROXY0112](diagnostics/ROXY0112.md)).
- `[RunBefore<T>]` and `[RunAfter<T>]` declare where the system runs among the others of its group in a
  [schedule](Schedules.md#order). They take no part in the selection and mean nothing to a runner called by
  hand.
- `[Parallel]` declares that the chunks of the system may run at the same time on several threads. It changes
  what the system may declare and how its runner works; see [parallel systems](Parallel-Systems.md).
- Readonly is shallow, and `in` does not prevent writes through pointers. The generator infers column access;
  it does not prove the absence of other effects.

## Optional components, change filters, and disabled components

This complete `Program.cs` uses the three together:

```csharp
using System;
using Roxy.Entities;

var runtime = new RuntimeBuilder().AddModule<GameModule>().Build();
using var world = runtime.CreateWorld();
world.SetResource(new Report());

var knight = world.Create();
world.Add(knight, new Health { Value = 100 });
world.Add(knight, new Shield { Points = 4 });

var peasant = world.Create();
world.Add(peasant, new Health { Value = 100 });

var damage = DamageSystem.Prepare(world);
var report = ReportSystem.Prepare(world);

// The first run of a change filter sees everything.
damage.Run(default);
report.Run(default);
Print(); // 94 90 2

// Nothing wrote Health since the report last ran, so this run visits no chunk.
report.Run(default);
Print(); // 94 90 2

// Disabling keeps the component and its data on the entity; queries and systems treat it as absent.
using (var write = world.Write())
{
  write.SetEnabled<Shield>(knight, false);
}

damage.Run(default);
report.Run(default);
Print(); // 84 80 4

using (var read = world.Read())
{
  Console.WriteLine(read.Has<Shield>(knight));         // True
  Console.WriteLine(read.IsEnabled<Shield>(knight));   // False
  Console.WriteLine(read.Get<Shield>(knight).Points);  // 4
}

// The same rules by hand: the spans hold every row, and the selected rows are taken once per chunk.
var unshielded = world.Query().Read<Health>().None<Shield>().Prepare();
using (var scope = unshielded.Read())
{
  foreach (var chunk in scope)
  {
    var health = chunk.Read<Health>();
    var rows = chunk.SelectedRows();
    for (var row = 0; row < health.Length; row++)
    {
      if (rows.Contains(row))
      {
        Console.WriteLine(health[row].Value); // 84 and 80, in an unspecified order
      }
    }
  }
}

void Print()
{
  using var read = world.Read();
  Console.WriteLine(
    $"{read.Get<Health>(knight).Value} {read.Get<Health>(peasant).Value} {read.Resource<Report>().Rows}");
}

[Module]
public partial struct GameModule;

[Component]
public struct Health : IComponent
{
  public int Value;
}

// IEnableableComponent instead of IComponent: the component can be disabled per entity.
[Component]
public struct Shield : IEnableableComponent
{
  public int Points;
}

public struct Report
{
  public int Rows;
}

// An optional component does not take part in the selection: entities with and without a Shield are hit.
[System]
public readonly partial struct DamageSystem : ISystem
{
  public void Execute(ref Health health, OptionalRead<Shield> shield)
    => health.Value -= shield.HasValue ? 10 - shield.Value.Points : 10;
}

// Runs only over the chunks in which Health was written since this runner last ran.
[System]
[WithChanged<Health>]
public readonly partial struct ReportSystem : ISystem
{
  public void Execute(in Health health, [Resource] ref Report report)
    => report.Rows += health.Value >= 0 ? 1 : 0;
}
```

### Optional components

- `OptionalRead<T>` and `OptionalWrite<T>` are passed by value: they are references to the component already
  ([ROXY0116](diagnostics/ROXY0116.md)). `HasValue` tells whether the entity has it; `Value` reads or writes it
  in place and throws without one.
- An optional component takes no part in the selection, so the system also runs for entities without it. A
  system whose only component parameters are optional runs once for every entity of the World.
- `OptionalWrite<T>` makes the run take `Write` access, like a `ref` column.
- The same component cannot be both a column and optional, or optional twice
  ([ROXY0105](diagnostics/ROXY0105.md)); a tag cannot be optional ([ROXY0106](diagnostics/ROXY0106.md)); and
  an optional component cannot be excluded with `[WithNone<T>]` ([ROXY0107](diagnostics/ROXY0107.md)).

### Components of other entities

A component can hold an `Entity`. A lookup follows it, without another scope and without copying data out of the
World first:

```csharp
[Component]
public struct Harvesting : IComponent
{
  public Entity Target;
}

[Component]
public struct ResourceNode : IComponent
{
  public int Remaining;
}

[Component]
public struct CarryLoad : IComponent
{
  public int Amount;
}

[Tag]
public struct Depleted : IComponent;

[System]
public readonly partial struct HarvestSystem : ISystem
{
  public void Execute(ref CarryLoad load, in Harvesting work, WriteLookup<ResourceNode> nodes,
    ReadLookup<Depleted> depleted)
  {
    if (depleted.Has(work.Target))
    {
      return;
    }

    var node = nodes.Find(work.Target);
    if (!node.HasValue)
    {
      return;
    }

    node.Value.Remaining--;
    load.Amount++;
  }
}
```

- `Find` returns the component as an `OptionalRead<T>` or `OptionalWrite<T>`: a reference to it, or nothing. `Has`
  only tells whether it is there. Neither fails for an entity that was destroyed, is `default`, belongs to another
  World, lacks the component, or has it disabled: it has no value.
- `Find` of a `WriteLookup<T>` counts as a [change](#change-filters) of the component it finds, whether or not
  anything is assigned. Use `Has` when only the answer matters.
- `Has` of a World scope is different: it is true for a disabled component.
- A lookup takes no part in the selection, and `WriteLookup<T>` makes the run take `Write` access.
- `ReadLookup<T>` accepts a tag, for `Has`. `Find` of a tag throws, because a tag has no data.
- A lookup sees the World, not the commands recorded and not yet played back.
- When several rows write one target, each sees what the earlier ones wrote. The order of the rows is unspecified,
  so only an operation that does not depend on it, such as adding or subtracting integers, has a specified
  result.
- `WriteLookup<T>` cannot share its component with a column, an optional parameter, a `[WithChanged<T>]`, or a
  `ReadLookup<T>`, and `ReadLookup<T>` cannot share it with a `ref T` or an `OptionalWrite<T>`
  ([ROXY0126](diagnostics/ROXY0126.md)). A system that needs its own `T` as well takes an `Entity` and finds it
  through the same `WriteLookup<T>`.
- Two lookups of one component with the same access are an error ([ROXY0105](diagnostics/ROXY0105.md)), and so are a
  `WriteLookup<T>` of a tag ([ROXY0106](diagnostics/ROXY0106.md)) and a lookup that is not passed by value
  ([ROXY0116](diagnostics/ROXY0116.md)).
- A [parallel system](Parallel-Systems.md) can take a `ReadLookup<T>` but not a `WriteLookup<T>`
  ([ROXY0127](diagnostics/ROXY0127.md)).
- The [buffers](Buffers.md) of other entities have `ReadBufferLookup<T>` and `WriteBufferLookup<T>`, with the same
  rules. They have `TryFind(entity, out buffer)` instead of `Find`.
- A column is read in order from memory; a lookup locates the entity and lands anywhere. It costs tens of times more
  per row ([measured](Benchmarks.md)), so keep what a system needs for every row in columns.

### Answers of other queries

`Execute` cannot receive the number of entities of another query, or its only one. [Ask](Queries.md#counting-and-finding)
before the run, and hand the answer over as an input:

```csharp
var target = new Target { Entity = players.Single(), Enemies = enemies.Count() };
chase.Run(default, in target);
```

In a [schedule](Schedules.md), whose systems have no inputs, store the answer in a [resource](Resources.md) before the
schedule runs. A system that writes holds the World for itself, so a question asked inside its `Execute` fails.

### Change filters

- `[WithChanged<T>]` requires `T` and runs the system only over the chunks in which `T` was written since the
  previous run of the same runner. `T` may be a column, an optional component, or no parameter at all. With
  several of these, one changed component is enough.
- What counts as a change, and how it differs from Unity DOTS, is described under
  [change filters](Queries.md#change-filters). In short: asking for write access is the change, the unit is
  the chunk, and the first run sees everything.
- Each runner remembers its own last run. In a [schedule](Schedules.md), every added system has its own
  runner, so two instances of one system are independent, and a system of one group that writes `T` makes a
  filtered system of a later group run.
- A system that writes the component it filters on does not feed itself: it does not see the writes of its own
  run.
- `[WithChanged<T>]` of a tag that cannot be disabled, or of a component the system excludes with
  `[WithNone<T>]`, is an error ([ROXY0117](diagnostics/ROXY0117.md)).

### Components that can be disabled

- For a system, a [disabled component](Components-and-Storage.md#enabling-and-disabling) is an absent one: the
  runner skips the rows in which a column, a `[WithAll<T>]`, or a `[WithChanged<T>]` component is disabled;
  `[WithNone<T>]` selects the rows in which `T` is disabled; `[WithAny<T>]` does not count a disabled
  alternative; and an optional parameter has `HasValue` false in those rows.
- The runner asks for every row whether it is selected only when a column or a filter of the system uses a
  type that can be disabled. Every other system keeps the plain loop. An optional parameter of such a type
  asks only about its own state.
- A system changes the state by recording `commands.SetEnabled<T>(entity, enabled)` in its
  [command buffer](Command-Buffers.md#enabling-and-disabling); the change takes effect at playback.
- `[WithChanged<T>]` accepts a tag that can be disabled: enabling and disabling it is its change.

## Runners

- `TSystem.Prepare(world)` returns a `TSystem.Runner` bound to that World. The plan depends on the system type
  and the World, not on the system's values, so one runner serves any configuration.
- The runner does not own the World and is not disposable. Using it after the World is disposed fails.
- `Run(in system, in inputs...)`, or `Run(in system, commands, in inputs...)` when `Execute` declares a
  `CommandBuffer`:
  1. copies the system and every input once;
  2. acquires `Write` access if any column or resource is `ref` or any parameter is an `OptionalWrite<T>`,
     a `WriteBuffer<T>`, a `WriteLookup<T>`, or a `WriteBufferLookup<T>`, and `Read` access otherwise;
  3. looks every resource up once, and fails before the first row when one is missing;
  4. calls `Execute` directly for every row, with no delegate or boxing, and no per-entity lookup except those
     that `Execute` makes through a lookup;
  5. releases access when it finishes, including when `Execute` throws.
- Resources are not arguments of `Run`; only inputs are. A resource reaches `Execute` as a reference into the
  World, without a copy.
- The runner only hands the command buffer to `Execute`: whoever called `Run` plays it back afterwards. A null
  buffer is rejected before any access is taken. The buffer may belong to another World, which is how a system
  records changes for one.
- A system with no `[Input]` can also be added to a [schedule](Schedules.md), which calls the runner itself and
  plays the commands back at the end of each group. For such a system the generator implements
  `ISchedulable<TSystem>`: `Schedule`, which prepares the runner; `DeclareAccess`, which declares what the
  system reads and writes, for [concurrent groups](Schedules.md#concurrent-groups); and, when the system has
  order attributes, `DeclareOrder`, which hands them to the schedule being built. A type that implements
  `ISchedulable<T>` by hand can do the same, and must also implement `ISystem` to be named by a constraint.
- A runner whose `Execute` writes something but only reads a resource borrows that resource with
  `ReadResource<T>()`, so it counts as a read.
- Writes made before an exception are not rolled back.
- Because the run holds access to the World, `Execute` cannot change its structure: creating or destroying
  entities, adding or removing components, setting or removing a resource, and playing back a command buffer
  all fail. Record entity changes in a [command buffer](Command-Buffers.md), including `Create()` to spawn
  entities, and play it back after the run. A call written directly in `Execute` is reported at compile time
  ([ROXY0110](diagnostics/ROXY0110.md)); one made through another method is only stopped at run time.
- Inputs are copied per run, not per entity. An input larger than 1,024 bytes is reported
  ([ROXY0111](diagnostics/ROXY0111.md)).
- Preparation fails like a query does: for example, when a component of the signature is not registered.
- There is no inlining promise; throughput is [measured](Benchmarks.md), not assumed.

## Modules

- An assembly declares at most one module: a non-generic, top-level `partial struct`, or
  `partial record struct`, marked with `[Module]`. It cannot be a `file` type. The generator makes it
  implement `IModule` and register every non-generic `[Component]` and `[Tag]` declared in that assembly, in a
  deterministic order, using the qualified type name as the display name.
- Closed generic components are never registered automatically; list each one with `[Registers<T>]` on the
  module, for example `[Registers<Value<int>>]`. A system that uses an unlisted closed type fails in `Prepare`
  like any unregistered component.
- List each resource that [snapshots](Snapshots.md) save with `[RegistersResource<T>("name")]` on the module. It
  registers the resource with a layout hash and maps the entities it refers to.
- When a type is renamed, changes its fields, or is removed, `[FormerName]`, `IMigratesTo<T>`, `[DropsComponent]`, and
  `[DropsResource]` tell the module how to restore [older snapshots](Snapshots.md#older-snapshots).
- The application chooses modules explicitly with `RuntimeBuilder.AddModule<TModule>()`. Components of another
  assembly come from that assembly's module.
- Modules compose with each other and with manual registration. Registering the same type again with a
  different display name is a conflict.
- An assembly without a module is valid: nothing is generated and manual registration is used.
- Nothing scans assemblies and nothing registers itself at startup.

## Compiler and IDE support

The generator targets the compiler that ships with SDK 10.0.405; older compilers are not validated. It has been
validated with the SDK command line on Windows and Linux.

Inside an IDE, the generator, the analyzers, and the [automatic fixes](Diagnostics.md#automatic-fixes) were
checked by hand in JetBrains Rider on Windows, with the projects referenced from source: diagnostics and their
help links, each kind of fix, fixing every occurrence in a file, and completion of the generated members. Other
IDEs, and Rider with the package instead of project references, have not been validated. In particular, Visual
Studio runs analyzers on .NET Framework, where the generator's embedded template engine depends on assemblies
the host must provide.

The automatic fixes only exist inside an IDE. Beyond that manual check, they are tested through the compiler's
own API, which applies each fix and compares the resulting source.
