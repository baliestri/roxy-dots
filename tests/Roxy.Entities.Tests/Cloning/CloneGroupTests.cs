// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Numerics;
using Roxy.Entities.Serialization;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.CloneComponents;
using static Roxy.Entities.Tests.Fixtures.ReferenceComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Cloning;

/// <summary>Which entities are cloned with the source, and what the references of the copies name.</summary>
public sealed class CloneGroupTests {
  /// <summary>Wheels in the row and outside the chunk.</summary>
  public static TheoryData<int> WheelCounts => [0, 1, INLINE_WHEELS, INLINE_WHEELS + 3];

  [Theory]
  [MemberData(nameof(WheelCounts))]
  public void Linked_entities_are_cloned_and_reached_from_the_copy(int count) {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var turret = fixture.Create(static (target, entity) => target.Add(entity, new Health(50)));
    var wheels = new Wheel[count];
    for (var index = 0; index < count; index++) {
      var number = index;
      // Some share an archetype, and some do not.
      wheels[index] = new Wheel(fixture.Create((target, entity) => target.Add(entity, new Health(number)),
        (target, entity) =>
        {
          if (number % 3 == 1) {
            target.Add(entity, new Position(new Vector3(number)));
          }
        }));
    }

    var tank = fixture.Create((target, entity) => target.Add(entity, new Tank(turret, 7)),
      (target, entity) => target.AddBuffer(entity, wheels));

    var copy = world.Clone(tank);

    Assert.Equal((uint)(2 * (count + 2)), world.EntityCount);
    var copied = fixture.Get<Tank>(copy);
    Assert.Equal(7, copied.Number);
    Assert.NotEqual(turret, copied.Turret);
    Assert.Equal(50, fixture.Get<Health>(copied.Turret).Value);
    var copiedWheels = fixture.GetBuffer<Wheel>(copy);
    Assert.Equal(count, copiedWheels.Length);
    for (var index = 0; index < count; index++) {
      Assert.DoesNotContain(copiedWheels[index], wheels);
      Assert.Equal(fixture.Describe(wheels[index].Value), fixture.Describe(copiedWheels[index].Value));
    }

    Assert.Equal(new Tank(turret, 7), fixture.Get<Tank>(tank));
    Assert.Equal(wheels, fixture.GetBuffer<Wheel>(tank));
  }

  [Fact]
  public void References_inside_the_group_point_to_the_copies_and_others_stay() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    using var foreign = new CloneWorld();
    var foreigner = foreign.World.Create();
    var outsider = world.Create();
    var dead = world.Create();
    world.Destroy(dead);
    var turret = world.Create();
    var tank = world.Create();
    world.Add(tank, new Tank(turret, 1));
    world.Add(tank, new Pair(tank, 2, outsider));
    world.Add(turret, new Pair(tank, 3, turret));
    // In the row, and outside the chunk.
    world.AddBuffer(tank, [new Seat(0, turret), new Seat(1, dead)]);
    world.AddBuffer(turret, [
      new Seat(0, outsider), new Seat(1, tank), new Seat(2, default), new Seat(3, foreigner), new Seat(4, turret)
    ]);

    var copy = world.Clone(tank);

    var copiedTurret = fixture.Get<Tank>(copy).Turret;
    Assert.Equal(new Pair(copy, 2, outsider), fixture.Get<Pair>(copy));
    Assert.Equal(new Pair(copy, 3, copiedTurret), fixture.Get<Pair>(copiedTurret));
    Assert.Equal([new Seat(0, copiedTurret), new Seat(1, dead)], fixture.GetBuffer<Seat>(copy));
    Assert.Equal([
      new Seat(0, outsider), new Seat(1, copy), new Seat(2, default), new Seat(3, foreigner), new Seat(4, copiedTurret)
    ], fixture.GetBuffer<Seat>(copiedTurret));
    Assert.Equal(new Pair(tank, 2, outsider), fixture.Get<Pair>(tank));
    Assert.Equal(new Pair(tank, 3, turret), fixture.Get<Pair>(turret));
    Assert.Equal(5u, world.EntityCount);
  }

  [Fact]
  public void An_entity_without_links_is_cloned_alone_and_can_refer_to_itself() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var other = world.Create();
    var source = world.Create();
    world.Add(source, new Pair(source, 1, other));
    world.AddBuffer(source, [new Seat(0, source), new Seat(1, other), new Seat(2, source)]);
    world.Add(source, new Packed(3, source));

    var copy = world.Clone(source);

    Assert.Equal(new Pair(copy, 1, other), fixture.Get<Pair>(copy));
    Assert.Equal([new Seat(0, copy), new Seat(1, other), new Seat(2, copy)], fixture.GetBuffer<Seat>(copy));
    Assert.Equal(copy, fixture.Get<Packed>(copy).Target);
    Assert.Equal(3u, world.EntityCount);
  }

  [Fact]
  public void A_handle_that_no_mapper_reaches_keeps_naming_the_source() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var turret = world.Create();
    var tank = world.Create();
    world.Add(tank, new Tank(turret, 1));
    world.Add(tank, new Unmapped(4, turret));
    world.AddBuffer(tank, [new UnmappedSeat(tank)]);
    var copy = world.Clone(tank);
    Assert.Equal(new Unmapped(4, turret), fixture.Get<Unmapped>(copy));
    Assert.Equal([new UnmappedSeat(tank)], fixture.GetBuffer<UnmappedSeat>(copy));
  }

  [Fact]
  public void A_shared_member_is_cloned_once() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var shared = world.Create();
    var tank = world.Create();
    world.Add(tank, new Tank(shared, 1));
    world.AddBuffer(tank, [new Wheel(shared), new Wheel(shared), new Wheel(shared), new Wheel(tank)]);
    var copy = world.Clone(tank);
    Assert.Equal(4u, world.EntityCount);
    var copied = new Wheel(fixture.Get<Tank>(copy).Turret);
    Assert.Equal([copied, copied, copied, new Wheel(copy)], fixture.GetBuffer<Wheel>(copy));
  }

  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3000)]
  public void Links_are_followed_at_any_depth_and_around_cycles(int length) {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var members = new Entity[length];
    for (var index = 0; index < length; index++) members[index] = world.Create();
    for (var index = 0; index < length; index++)
      world.Add(members[index], new Tank(members[(index + 1) % length], index));

    var copy = world.Clone(members[0]);

    Assert.Equal((uint)(2 * length), world.EntityCount);
    var seen = new HashSet<Entity>(members);
    var current = copy;
    for (var index = 0; index < length; index++) {
      Assert.True(seen.Add(current));
      Assert.Equal(index, fixture.Get<Tank>(current).Number);
      current = fixture.Get<Tank>(current).Turret;
    }

    Assert.Equal(copy, current);
  }

  [Fact]
  public void Nested_groups_are_cloned_with_the_outer_one() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var gunner = fixture.Create(static (target, entity) => target.Add(entity, new Health(3)));
    var turret = world.Create();
    world.AddBuffer(turret, [new Wheel(gunner)]);
    var tank = world.Create();
    world.Add(tank, new Tank(turret, 1));

    var inner = world.Clone(turret);
    Assert.Equal(5u, world.EntityCount);
    Assert.NotEqual(gunner, Assert.Single(fixture.GetBuffer<Wheel>(inner)).Value);

    var outer = world.Clone(tank);
    Assert.Equal(8u, world.EntityCount);
    var copiedGunner = Assert.Single(fixture.GetBuffer<Wheel>(fixture.Get<Tank>(outer).Turret)).Value;
    Assert.Equal(3, fixture.Get<Health>(copiedGunner).Value);
    Assert.DoesNotContain(copiedGunner, new[] { gunner, Assert.Single(fixture.GetBuffer<Wheel>(inner)).Value });
  }

  [Fact]
  public void A_link_that_names_no_living_entity_adds_nothing() {
    using var fixture = new CloneWorld();
    using var foreign = new CloneWorld();
    var world = fixture.World;
    var foreigner = foreign.World.Create();
    var dead = world.Create();
    world.Destroy(dead);
    var awaiting = fixture.Create(static (target, entity) => target.Add(entity, new Body(1)));
    world.Destroy(awaiting);
    var tank = world.Create();
    world.Add(tank, new Tank(foreigner, 1));
    Wheel[] wheels = [new(default), new(dead), new(awaiting)];
    world.AddBuffer(tank, wheels);

    var copy = world.Clone(tank);

    Assert.Equal(2u, world.EntityCount);
    Assert.Equal(1u, foreign.World.EntityCount);
    Assert.Equal(new Tank(foreigner, 1), fixture.Get<Tank>(copy));
    Assert.Equal(wheels, fixture.GetBuffer<Wheel>(copy));
  }

  [Fact]
  public void A_slot_used_again_is_not_taken_for_the_entity_that_had_it() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var dead = world.Create();
    world.Destroy(dead);
    var reborn = world.Create();
    Assert.Equal(dead.Index, reborn.Index);
    var tank = world.Create();
    world.Add(tank, new Tank(reborn, 1));
    world.Add(tank, new Pair(dead, 1, reborn));
    var copy = world.Clone(tank);
    Assert.Equal(new Pair(dead, 1, fixture.Get<Tank>(copy).Turret), fixture.Get<Pair>(copy));
  }

  [Theory]
  [InlineData(1)]
  [InlineData(5)]
  public void A_link_that_is_not_copied_still_leads_to_the_group(int count) {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var tank = world.Create();
    var riders = new Rider[count];
    for (var index = 0; index < count; index++) {
      var rider = world.Create();
      world.Add(rider, new Pair(tank, index, default));
      riders[index] = new Rider(rider);
    }

    world.AddBuffer(tank, riders);
    var copy = world.Clone(tank);

    Assert.Equal((uint)(2 * (count + 1)), world.EntityCount);
    Assert.False(fixture.Has<Rider>(copy));
    var numbers = new List<int>();
    using (var scope = world.Query().Read<Pair>().Prepare().Read()) {
      foreach (var chunk in scope) {
        foreach (var pair in chunk.Read<Pair>())
          if (pair.First == copy) {
            numbers.Add(pair.Number);
          }
      }
    }

    Assert.Equal(Enumerable.Range(0, count), numbers.Order());
    Assert.Equal(riders, fixture.GetBuffer<Rider>(tank));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_disabled_link_is_followed_and_stays_disabled(bool enabled) {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var held = world.Create();
    var hand = world.Create();
    world.Add(hand, new Socket(held));
    fixture.SetEnabled<Socket>(hand, enabled);
    var copy = world.Clone(hand);
    Assert.Equal(4u, world.EntityCount);
    Assert.NotEqual(held, fixture.Get<Socket>(copy).Held);
    using var read = world.Read();
    Assert.Equal(enabled, read.IsEnabled<Socket>(copy));
    Assert.Equal(enabled, read.IsEnabled<Socket>(hand));
  }

  [Fact]
  public void Cleanup_components_of_members_are_not_copied() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var turret = fixture.Create(static (target, entity) => target.Add(entity, new Body(1)),
      static (target, entity) => target.Add(entity, new Health(2)),
      static (target, entity) => target.AddBuffer(entity, Voices(6)));
    var bare = fixture.Create(static (target, entity) => target.Add(entity, new Body(2)));
    var tank = world.Create();
    world.AddBuffer(tank, [new Wheel(turret), new Wheel(bare)]);
    var copies = fixture.GetBuffer<Wheel>(world.Clone(tank));
    Assert.Equal("Health", string.Join(' ', fixture.Describe(copies[0].Value).Keys));
    Assert.Empty(fixture.Describe(copies[1].Value));
    Assert.Equal("Body Health Voice", string.Join(' ', fixture.Describe(turret).Keys));
  }

  [Fact]
  public void Destroying_a_copy_does_not_follow_its_links() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var turret = world.Create();
    var tank = world.Create();
    world.Add(tank, new Tank(turret, 1));
    var copy = world.Clone(tank);
    var copied = fixture.Get<Tank>(copy).Turret;
    world.Destroy(copy);
    Assert.True(world.Exists(copied));
    Assert.True(world.Exists(turret));
  }

  [Fact]
  public void A_restored_group_can_be_cloned() {
    using var fixture = new CloneWorld();
    var turret = fixture.Create(static (target, entity) => target.AddBuffer(entity, Items(20)));
    var tank = fixture.World.Create();
    fixture.World.Add(tank, new Tank(turret, 1));
    using var restored = new CloneWorld();
    var snapshot = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(fixture.World, snapshot);
    WorldSnapshot.Read(restored.World, snapshot.WrittenSpan);
    var root = new Entity(restored.World.Id, tank.Index, tank.Generation);
    var copy = restored.World.Clone(root);
    Assert.Equal(4u, restored.World.EntityCount);
    Assert.Equal(Items(20), restored.GetBuffer<Item>(restored.Get<Tank>(copy).Turret));
  }
}
