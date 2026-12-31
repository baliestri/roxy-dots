// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Commands;
using Roxy.Entities.Serialization;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.ReferenceComponents;

namespace Roxy.Entities.Tests.Commands;

/// <summary>Exercises values that refer to an entity whose creation is recorded in the same buffer.</summary>
public sealed class DeferredReferenceTests {
  private const int ENTITIES = 32;

  public static TheoryData<string> ValueCommands => ["Add", "AddJoined", "AddLater", "Set", "SetDeferred"];

  public static TheoryData<string, int> ElementCommands {
    get
    {
      var data = new TheoryData<string, int>();
      foreach (var command in new[]
                 { "Add", "AddJoined", "AddLater", "Set", "SetDeferred", "Append", "AppendDeferred" })
        // Inside the chunk, outside it, and none at all.
        foreach (var count in new[] { 0, INLINE_SEATS, INLINE_SEATS + 3 })
          data.Add(command, count);

      return data;
    }
  }

  [Fact]
  public void A_command_record_is_no_larger_than_before_it_knew_about_references()
    => Assert.Equal(40, Unsafe.SizeOf<CommandRecord>());

  [Fact]
  public void The_handle_names_no_entity() {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var handle = commands.Reference(commands.Create());

    Assert.NotEqual(default, handle);
    // The last id a World can have; see EntityTests.
    Assert.True(handle.WorldId > long.MaxValue);
    Assert.False(world.Exists(handle));
    Assert.False(world.IsAwaitingCleanup(handle));
    Assert.Throws<ArgumentException>(() => commands.Destroy(handle));
    Assert.Throws<ArgumentException>(() => world.Destroy(handle));
    Assert.Equal(1, commands.GetStatistics().Count);
  }

  [Fact]
  public void Handles_are_equal_only_for_the_same_creation() {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    using var other = world.CreateCommandBuffer();
    var first = commands.Create();
    var second = commands.Create();
    var handle = commands.Reference(first);

    Assert.Equal(handle, commands.Reference(first));
    Assert.NotEqual(handle, commands.Reference(second));
    Assert.NotEqual(handle, other.Reference(other.Create()));
    commands.Reset();
    Assert.NotEqual(handle, commands.Reference(commands.Create()));
  }

  [Theory]
  [MemberData(nameof(ValueCommands))]
  public void Playback_replaces_every_handle_of_a_value(string command) {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    var existing = world.Create();
    if (command is "Set") {
      world.Add(existing, default(Pair));
    }

    using var commands = world.CreateCommandBuffer();
    // The first creation is not referred to, so a position that is off by one gives another entity.
    commands.Create();
    var first = commands.Create();
    var second = commands.Create();
    var target = commands.Create();
    var value = new Pair(commands.Reference(first), 7, commands.Reference(second));
    switch (command) {
      case "Add" or "Set":
        if (command is "Add") {
          commands.Add(existing, in value);
        }
        else {
          commands.Set(existing, in value);
        }

        break;
      case "AddJoined":
        commands.Add(target, in value);
        break;
      case "AddLater":
        commands.Add<Player>(target);
        commands.Remove<Player>(target);
        commands.Add(target, in value);
        break;
      default:
        commands.Add<Pair>(target);
        commands.Set(target, in value);
        break;
    }

    Assert.True(commands.Playback().Succeeded);

    var holder = command is "Add" or "Set" ? existing : commands.Resolve(target);
    using (var read = world.Read()) {
      Assert.Equal(new Pair(commands.Resolve(first), 7, commands.Resolve(second)), read.Get<Pair>(holder));
    }

    world.ValidateInvariants();
  }

  [Theory]
  [MemberData(nameof(ElementCommands))]
  public void Playback_replaces_the_handles_of_elements(string command, int count) {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    var existing = world.Create();
    Seat[] before = [new(-1, existing), new(-2, default)];
    if (command is "Set" or "Append") {
      world.AddBuffer(existing, before);
    }

    using var commands = world.CreateCommandBuffer();
    commands.Create();
    var target = commands.Create();
    var occupants = new DeferredEntity[count];
    var elements = new Seat[count];
    for (var index = 0; index < count; index++) {
      occupants[index] = commands.Create();
      elements[index] = new Seat(index, commands.Reference(occupants[index]));
    }

    var joined = commands.Create();
    RecordElements(commands, command, existing, command is "AddJoined" ? joined : target, before, elements);
    Assert.True(commands.Playback().Succeeded);

    var holder = command switch {
      "Add" or "Set" or "Append" => existing,
      "AddJoined" => commands.Resolve(joined),
      var _ => commands.Resolve(target)
    };
    var expected = new List<Seat>(command.StartsWith("Append", StringComparison.Ordinal) ? before : []);
    for (var index = 0; index < count; index++) expected.Add(new Seat(index, commands.Resolve(occupants[index])));

    using (var read = world.Read()) {
      Assert.Equal(expected, read.GetBuffer<Seat>(holder).AsReadOnlySpan().ToArray());
    }

    world.ValidateInvariants();
  }

  private static void RecordElements(CommandBuffer commands, string command, Entity existing, DeferredEntity target,
    Seat[] before, Seat[] elements) {
    switch (command) {
      case "Add":
        commands.AddBuffer(existing, elements);
        break;
      case "AddJoined" or "AddLater":
        commands.AddBuffer(target, elements);
        break;
      case "Set":
        commands.SetBuffer(existing, elements);
        break;
      case "Append":
        commands.AppendToBuffer(existing, elements);
        break;
      default:
        commands.AddBuffer(target, before);
        if (command is "SetDeferred") {
          commands.SetBuffer(target, elements);
        }
        else {
          foreach (var element in elements) commands.AppendToBuffer(target, in element);
        }

        break;
    }
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void An_entity_can_refer_to_itself(bool joined) {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var self = commands.Create();
    if (!joined) {
      commands.Create();
    }

    commands.Add(self, new Pair(commands.Reference(self), 1, default));
    commands.AddBuffer(self, [new Seat(2, commands.Reference(self))]);

    Assert.Equal(new PlaybackResult(joined ? 3 : 4, -1, PlaybackError.None), commands.Playback());

    var entity = commands.Resolve(self);
    using var read = world.Read();
    Assert.Equal(new Pair(entity, 1, default), read.Get<Pair>(entity));
    Assert.Equal(new Seat(2, entity), read.GetBuffer<Seat>(entity)[0]);
  }

  [Fact]
  public void A_reference_is_found_where_it_is_not_aligned() {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    using var other = world.CreateCommandBuffer();
    var tank = commands.Create();
    var turret = commands.Create();
    var foreign = other.Reference(other.Create());
    Assert.Throws<InvalidOperationException>(() => commands.Add(turret, new Packed(3, foreign)));
    commands.Add(turret, new Packed(3, commands.Reference(tank)));

    Assert.True(commands.Playback().Succeeded);

    using var read = world.Read();
    var packed = read.Get<Packed>(commands.Resolve(turret));
    Assert.Equal(3, packed.Kind);
    Assert.Equal(commands.Resolve(tank), packed.Target);
  }

  [Fact]
  public void Other_handles_in_the_same_value_stay_as_they_are() {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    using var foreign = CreateReferenceBuilder().Build().CreateWorld();
    var outsider = foreign.Create();
    var destroyed = world.Create();
    world.Destroy(destroyed);
    using var commands = world.CreateCommandBuffer();
    var tank = commands.Create();
    var turret = commands.Create();
    commands.Add(turret, new Pair(commands.Reference(tank), 1, outsider));
    commands.AddBuffer(turret,
      [new Seat(1, destroyed), new Seat(2, commands.Reference(tank)), new Seat(3, default)]);

    Assert.True(commands.Playback().Succeeded);

    using var read = world.Read();
    var entity = commands.Resolve(turret);
    Assert.Equal(new Pair(commands.Resolve(tank), 1, outsider), read.Get<Pair>(entity));
    Assert.Equal([new Seat(1, destroyed), new Seat(2, commands.Resolve(tank)), new Seat(3, default)],
      read.GetBuffer<Seat>(entity).AsReadOnlySpan().ToArray());
  }

  [Fact]
  public void A_handle_to_an_entity_destroyed_later_in_the_recording_becomes_its_stale_handle() {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var gone = commands.Create();
    var holder = commands.Create();
    commands.Destroy(gone);
    commands.Add(holder, new Pair(commands.Reference(gone), 0, default));

    Assert.True(commands.Playback().Succeeded);

    using var read = world.Read();
    var handle = read.Get<Pair>(commands.Resolve(holder)).First;
    Assert.Equal(commands.Resolve(gone), handle);
    Assert.False(world.Exists(handle));
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void A_command_that_fails_keeps_what_was_replaced_before_it(int failing) {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    Entity[] holders = [world.Create(), world.Create(), world.Create()];
    world.Add<Pair>(holders[failing]);
    using var commands = world.CreateCommandBuffer();
    var tank = commands.Create();
    foreach (var holder in holders) commands.Add(holder, new Pair(commands.Reference(tank), 3, default));

    Assert.Equal(new PlaybackResult(failing + 1, failing + 1, PlaybackError.ComponentAlreadyPresent),
      commands.Playback());

    using (var read = world.Read()) {
      for (var index = 0; index < failing; index++)
        Assert.Equal(new Pair(commands.Resolve(tank), 3, default), read.Get<Pair>(holders[index]));

      Assert.Equal(default, read.Get<Pair>(holders[failing]));
    }

    world.ValidateInvariants();
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_mapper_that_throws_at_playback_is_reported_as_unexpected_and_leaves_a_valid_World(bool joined) {
    var calls = 0;
    var runtime = new RuntimeBuilder().RegisterComponent<Pair>(nameof(Pair)).RegisterTag<Player>(nameof(Player))
      .MapEntityReferences((ref Pair pair, EntityReferenceMap map) =>
      {
        if (++calls > 1) {
          throw new NotSupportedException();
        }

        MapPair(ref pair, map);
      }).Build();
    using var world = runtime.CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var tank = commands.Create();
    if (!joined) {
      commands.Create();
    }

    commands.Add<Player>(tank);
    commands.Add(tank, new Pair(commands.Reference(tank), 1, default));

    Assert.Throws<NotSupportedException>(() => commands.Playback());

    var failed = joined ? 2 : 3;
    Assert.Equal(new PlaybackResult(failed, failed, PlaybackError.Unexpected), commands.LastResult);
    Assert.Equal(CommandBufferState.Faulted, commands.State);
    Assert.True(world.Exists(commands.Resolve(tank)));
    using (var read = world.Read()) {
      Assert.False(world.Exists(read.Get<Pair>(commands.Resolve(tank)).First));
    }

    world.ValidateInvariants();
    commands.Reset();
    commands.Destroy(world.Create());
    Assert.True(commands.Playback().Succeeded);
  }

  [Fact]
  public void A_change_filter_sees_a_replaced_value_once() {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    var holder = world.Create();
    world.Add<Pair>(holder);
    var changed = world.Query().Read<Pair>().Changed<Pair>().Prepare();
    Assert.Equal(1, CountChunks(changed));
    Assert.Equal(0, CountChunks(changed));
    using var commands = world.CreateCommandBuffer();
    commands.Set(holder, new Pair(commands.Reference(commands.Create()), 0, default));
    Assert.True(commands.Playback().Succeeded);

    Assert.Equal(1, CountChunks(changed));
    Assert.Equal(0, CountChunks(changed));
  }

  [Fact]
  public void Recording_and_playing_back_references_allocates_nothing_after_warmup() {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var created = new DeferredEntity[ENTITIES];
    // Keeps the chunk, which would otherwise be given back every time its last row leaves and created again.
    var resident = world.Create();
    world.Add<Pair>(resident);
    world.Add<Seat>(resident);
    for (var warmup = 0; warmup < 3; warmup++) Cycle(world, commands, created);

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 16; iteration++) Cycle(world, commands, created);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
    Assert.Equal(1u, world.EntityCount);
  }

  // Every entity refers to the one before it, in a value and in elements that do not fit in the chunk.
  private static void Cycle(World world, CommandBuffer commands, DeferredEntity[] created) {
    commands.Reset();
    Span<Seat> seats = stackalloc Seat[INLINE_SEATS + 1];
    for (var index = 0; index < ENTITIES; index++) {
      created[index] = commands.Create();
      var previous = commands.Reference(created[Math.Max(0, index - 1)]);
      commands.Add(created[index], new Pair(previous, index, default));
      seats.Fill(new Seat(index, previous));
      commands.AddBuffer(created[index], seats);
      commands.Set(created[index], new Pair(default, index, previous));
      commands.AppendToBuffer(created[index], in seats[0]);
    }

    if (!commands.Playback().Succeeded) {
      throw new InvalidOperationException("Playback failed.");
    }

    foreach (var deferred in created) world.Destroy(commands.Resolve(deferred));
  }

  private static int CountChunks(PreparedQuery query) {
    var chunks = 0;
    using var scope = query.Read();
    foreach (var _ in scope) chunks++;
    return chunks;
  }
}
