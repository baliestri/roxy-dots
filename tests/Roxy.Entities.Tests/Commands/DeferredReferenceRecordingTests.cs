// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Serialization;
using static Roxy.Entities.Tests.Fixtures.ReferenceComponents;

namespace Roxy.Entities.Tests.Commands;

/// <summary>Exercises what is refused when a value that refers to a deferred entity is recorded.</summary>
public sealed class DeferredReferenceRecordingTests {
  public static TheoryData<string> Overloads
    => [
      "Add", "AddDeferred", "Set", "SetDeferred", "AddBuffer", "AddBufferDeferred", "SetBuffer", "SetBufferDeferred",
      "Append", "AppendDeferred", "AppendMany", "AppendManyDeferred"
    ];

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "The test disposes the buffer explicitly to check that it refuses; using keeps cleanup on failure.")]
  public void Reference_accepts_what_a_command_accepts_as_a_target() {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    using var other = world.CreateCommandBuffer();
    var stale = commands.Create();
    commands.Reset();
    var valid = commands.Create();

    Assert.Throws<InvalidOperationException>(() => commands.Reference(default));
    Assert.Throws<ArgumentException>(() => other.Reference(valid));
    Assert.Throws<InvalidOperationException>(() => commands.Reference(stale));
    commands.Playback();
    Assert.Throws<InvalidOperationException>(() => commands.Reference(valid));
    commands.Dispose();
    Assert.Throws<ObjectDisposedException>(() => commands.Reference(valid));
  }

  [Theory]
  [MemberData(nameof(Overloads))]
  public void A_reference_of_another_buffer_is_refused(string overload) {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    using var other = world.CreateCommandBuffer();
    var foreign = other.Reference(other.Create());

    // Whether or not this buffer gave out references of its own.
    AssertRefused(commands, overload, foreign);
    commands.Reference(commands.Create());
    AssertRefused(commands, overload, foreign);
  }

  [Theory]
  [MemberData(nameof(Overloads))]
  public void A_reference_of_an_earlier_recording_is_refused(string overload) {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var stale = commands.Reference(commands.Create());
    commands.Reset();
    commands.Create();

    AssertRefused(commands, overload, stale);
  }

  [Theory]
  [MemberData(nameof(Overloads))]
  public void A_reference_that_no_mapper_reaches_is_refused(string overload) {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    var reference = commands.Reference(deferred);
    var recorded = commands.GetStatistics();

    var exception = Assert.Throws<InvalidOperationException>(() =>
      Record(commands, overload, entity, deferred, new Unmapped(1, reference),
        [new UnmappedSeat(entity), new UnmappedSeat(reference)]));

    Assert.Contains(nameof(Unmapped), exception.Message, StringComparison.Ordinal);
    Assert.Equal(recorded, commands.GetStatistics());
    // Without a reference in it, the same type is recorded as always.
    Record(commands, overload, entity, deferred, new Unmapped(1, entity), [new UnmappedSeat(entity)]);
    Assert.Equal(recorded.Count + 1, commands.GetStatistics().Count);
  }

  [Theory]
  [MemberData(nameof(Overloads))]
  public void Only_a_command_that_holds_a_reference_is_marked(string overload) {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    var reference = commands.Reference(deferred);

    Record(commands, overload, entity, deferred, new Pair(entity, 1, default), [new Seat(1, entity)]);
    Assert.False(commands.Storage.GetRecord(1).HoldsReferences);
    Assert.False(commands.Storage.HoldsReferences);

    Record(commands, overload, entity, deferred, new Pair(entity, 1, reference), [new Seat(1, reference)]);
    Assert.True(commands.Storage.GetRecord(2).HoldsReferences);
    Assert.True(commands.Storage.HoldsReferences);

    commands.Reset();
    Assert.False(commands.Storage.HoldsReferences);
  }

  [Fact]
  public void Ordinary_values_are_not_taken_for_references() {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var target = commands.Create();
    commands.Reference(target);

    // A small number and -0f are the bytes of the highest bit of an id together with a small number.
    for (var id = 0; id < 4096; id++) commands.Set(target, new Reading(id, -0f));

    Assert.Equal(4097, commands.GetStatistics().Count);
  }

  [Fact]
  public void The_mapper_only_runs_for_a_value_that_may_hold_a_reference() {
    var calls = 0;
    using var world = new RuntimeBuilder().RegisterComponent<Pair>(nameof(Pair))
      .MapEntityReferences((ref Pair pair, EntityReferenceMap map) =>
      {
        calls++;
        MapPair(ref pair, map);
      }).Build().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    var reference = commands.Reference(commands.Create());

    commands.Set(entity, new Pair(entity, 1, default));
    Assert.Equal(0, calls);
    commands.Set(entity, new Pair(entity, 1, reference));
    Assert.Equal(1, calls);
  }

  [Fact]
  public void The_mark_of_a_reference_in_other_data_is_harmless() {
    using var world = CreateReferenceBuilder().Build().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var target = commands.Create();
    var mark = (int)(commands.Reference(target).WorldId >> 32);

    commands.Set(target, new Pair(default, mark, default));
    commands.Set(target, new Reading(mark, 1));

    Assert.Equal(3, commands.GetStatistics().Count);
    Assert.False(commands.Storage.HoldsReferences);
  }

  private static void AssertRefused(CommandBuffer commands, string overload, Entity reference) {
    var target = commands.Create();
    var entity = commands.Owner.Create();
    var recorded = commands.GetStatistics();
    Assert.Throws<InvalidOperationException>(() => Record(commands, overload, entity, target,
      new Pair(entity, 1, reference), [new Seat(1, entity), new Seat(2, reference)]));
    Assert.Equal(recorded, commands.GetStatistics());
    Assert.Equal(CommandBufferState.Recording, commands.State);
  }

  private static void Record<TValue, TElement>(CommandBuffer commands, string overload, Entity entity,
    DeferredEntity deferred, TValue value, TElement[] elements) where TValue : unmanaged, IComponent
    where TElement : unmanaged, IBufferElement {
    switch (overload) {
      case "Add":
        commands.Add(entity, in value);
        break;
      case "AddDeferred":
        commands.Add(deferred, in value);
        break;
      case "Set":
        commands.Set(entity, in value);
        break;
      case "SetDeferred":
        commands.Set(deferred, in value);
        break;
      case "AddBuffer":
        commands.AddBuffer(entity, elements);
        break;
      case "AddBufferDeferred":
        commands.AddBuffer(deferred, elements);
        break;
      case "SetBuffer":
        commands.SetBuffer(entity, elements);
        break;
      case "SetBufferDeferred":
        commands.SetBuffer(deferred, elements);
        break;
      case "Append":
        commands.AppendToBuffer(entity, in elements[^1]);
        break;
      case "AppendDeferred":
        commands.AppendToBuffer(deferred, in elements[^1]);
        break;
      case "AppendMany":
        commands.AppendToBuffer(entity, elements);
        break;
      case "AppendManyDeferred":
        commands.AppendToBuffer(deferred, elements);
        break;
      default:
        throw new ArgumentOutOfRangeException(nameof(overload), overload, "Unknown overload.");
    }
  }
}
