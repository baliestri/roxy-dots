# Command buffers

A command buffer records structural changes as data and applies them later, in order. Recording is allowed
while a scope is active; playback is not. That is how a traversal schedules changes it cannot make itself.

## Example

This complete `Program.cs` prepares a query, updates chunks through spans, records structural changes during
the traversal, and plays them back afterwards:

```csharp
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Roxy.Entities;

var runtime = new RuntimeBuilder()
  .RegisterComponent<Position>(nameof(Position))
  .RegisterComponent<Velocity>(nameof(Velocity))
  .RegisterComponent<Health>(nameof(Health))
  .RegisterTag<Player>(nameof(Player))
  .Build();
using var world = runtime.CreateWorld();

// Prepare once. Archetypes created later are bound to the query automatically.
var movement = world.Query().Write<Position>().Read<Velocity>().None<Player>().Prepare();

var entities = new Entity[3];
for (var index = 0; index < entities.Length; index++)
{
  entities[index] = world.Create();
  world.Add(entities[index], new Position { Value = Vector3.Zero });
  world.Add(entities[index], new Velocity { Value = new Vector3(index + 1, 0, 0) });
}

world.Add<Player>(entities[2]);

using var commands = world.CreateCommandBuffer(entities.Length, entities.Length * Unsafe.SizeOf<Health>());
using (var scope = movement.Write())
{
  foreach (var chunk in scope)
  {
    var ids = chunk.Entities;
    var positions = chunk.Write<Position>();
    var velocities = chunk.Read<Velocity>();
    for (var row = 0; row < positions.Length; row++)
    {
      positions[row].Value += velocities[row].Value;
      commands.Add(ids[row], new Health { Value = 100 }); // recorded now, applied later
    }
  }
}

// Structural changes run only after every scope is released.
var result = commands.Playback();
Console.WriteLine($"{result.Succeeded} {result.AppliedCount}"); // True 2

commands.Reset();
commands.Set(entities[0], new Health { Value = 50 });
commands.Add<Health>(entities[0]); // fails: Health is already present
commands.Destroy(entities[1]);     // never runs: the suffix after a failure is skipped
result = commands.Playback();
Console.WriteLine($"{result.AppliedCount} {result.FailedCommandIndex} {result.Error}"); // 1 1 ComponentAlreadyPresent
commands.Reset();

using (var read = world.Read())
{
  Console.WriteLine(read.Get<Position>(entities[0]).Value.X); // 1
  Console.WriteLine(read.Get<Health>(entities[0]).Value);     // 50
  Console.WriteLine(read.Has<Health>(entities[2]));           // False
}

Console.WriteLine(world.Exists(entities[1])); // True
var statistics = world.GetStatistics();
Console.WriteLine($"{statistics.CommandsRecorded} {statistics.CommandsExecuted}"); // 5 3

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
```

## Recording

- A buffer is bound to the World that created it and has a single producer. It is not thread-safe.
- Recording is allowed at any time, including inside read, write, and query scopes. It validates the World,
  the handle shape, the registered type, and that tags carry no value. Entity liveness and component
  presence are decided at playback, so stale handles and conflicting commands are recorded.
- Values are copied as a shallow snapshot of the struct bytes when recorded; later changes to the source do
  not affect the command, and pointers inside a component keep no ownership. `Add<T>` without a value
  zero-initializes data at playback without running a constructor. `Set` never adds or migrates.
- Only existing entities can be targeted; a buffer cannot create entities.

## Capacity

- Capacities passed to `CreateCommandBuffer` and `EnsureCapacity` are absolute totals with a minimum of eight
  elements per array; they never shrink.
- `Reset` keeps capacity and clears the recorded commands and `LastResult`.

## Playback

- `Playback()` requires no active access on the World and runs the commands in recorded order.
- It stops at the first failure: the applied prefix stays applied, the suffix never runs, and the
  `PlaybackResult` reports `AppliedCount`, `FailedCommandIndex`, `Error`, and its `Category` (semantic,
  resources, or unexpected). There is no rollback.
- Out-of-memory during preparation is reported as `ResourceExhausted`; any other unexpected exception is
  recorded as `Unexpected` and rethrown.
- Completed or faulted buffers refuse playback and recording until `Reset`; there is no replay or resumption.
- Misuse such as conflicting access or a disposed World throws before playback starts and keeps the buffer
  recordable.

## Lifetime

- Dispose buffers deterministically. Disposal is idempotent, works after the World is disposed, and leaves
  `State` and `LastResult` readable.
