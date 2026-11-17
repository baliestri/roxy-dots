// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Resources;

/// <summary>Exercises the single value per type a World keeps outside its entities.</summary>
public sealed class ResourceTests {
  [Fact]
  public void Resource_is_created_replaced_read_written_and_removed() {
    using var world = CreateRuntime().CreateWorld();
    Assert.False(world.HasResource<Gravity>());
    world.SetResource(new Gravity { Y = -9.8f });
    Assert.True(world.HasResource<Gravity>());
    using (var read = world.Read()) {
      Assert.Equal(-9.8f, read.Resource<Gravity>().Y);
    }

    using (var write = world.Write()) {
      write.Resource<Gravity>().Y = -1.6f;
      Assert.Equal(-1.6f, write.Resource<Gravity>().Y);
    }

    using (var read = world.Read()) {
      Assert.Equal(-1.6f, read.Resource<Gravity>().Y);
    }

    world.SetResource(new Gravity { Y = 3 });
    using (var read = world.Read()) {
      Assert.Equal(3, read.Resource<Gravity>().Y);
    }

    Assert.True(world.RemoveResource<Gravity>());
    Assert.False(world.HasResource<Gravity>());
    Assert.False(world.RemoveResource<Gravity>());
  }

  [Fact]
  public void Each_type_is_its_own_resource() {
    using var world = CreateRuntime().CreateWorld();
    world.SetResource(new Gravity { Y = 1 });
    world.SetResource(new Counter { Value = 2 });
    Assert.True(world.RemoveResource<Gravity>());
    Assert.False(world.HasResource<Gravity>());
    using var read = world.Read();
    Assert.Equal(2, read.Resource<Counter>().Value);
  }

  [Fact]
  public void Setting_a_resource_from_its_own_stored_value_keeps_the_value() {
    using var world = CreateRuntime().CreateWorld();
    world.SetResource(new Counter { Value = 5 });
    Counter copy;
    using (var read = world.Read()) {
      copy = read.Resource<Counter>();
    }

    world.SetResource(in copy);
    using var check = world.Read();
    Assert.Equal(5, check.Resource<Counter>().Value);
  }

  [Fact]
  public void Missing_resource_throws_in_every_scope_kind() {
    using var world = CreateRuntime().CreateWorld();
    var reading = world.Query().Read<Health>().Prepare();
    var writing = world.Query().Write<Health>().Prepare();
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = world.Read();
      return scope.Resource<Gravity>().Y;
    });
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = world.Write();
      return scope.Resource<Gravity>().Y;
    });
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = reading.Read();
      return scope.Resource<Gravity>().Y;
    });
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = writing.Write();
      return scope.Resource<Gravity>().Y;
    });
    // A failed lookup releases nothing it did not acquire: the World is free again.
    world.SetResource(new Gravity());
  }

  [Fact]
  public void Query_scopes_expose_resources_with_the_access_of_the_scope() {
    using var world = CreateRuntime().CreateWorld();
    world.SetResource(new Counter { Value = 1 });
    var reading = world.Query().Read<Health>().Prepare();
    var writing = world.Query().Write<Health>().Prepare();
    using (var scope = writing.Write()) {
      scope.Resource<Counter>().Value++;
    }

    using (var scope = reading.Read()) {
      Assert.Equal(2, scope.Resource<Counter>().Value);
    }
  }

  [Fact]
  public void Setting_or_removing_requires_no_active_access() {
    using var world = CreateRuntime().CreateWorld();
    world.SetResource(new Counter { Value = 1 });
    using (world.Read()) {
      Assert.Throws<InvalidOperationException>(() => world.SetResource(new Counter { Value = 9 }));
      Assert.Throws<InvalidOperationException>(() => world.RemoveResource<Counter>());
      Assert.Throws<InvalidOperationException>(() => world.SetResource(new Gravity()));
      // Asking whether a resource exists borrows nothing and is always allowed.
      Assert.True(world.HasResource<Counter>());
      Assert.False(world.HasResource<Gravity>());
    }

    using (world.Write()) {
      Assert.Throws<InvalidOperationException>(() => world.RemoveResource<Counter>());
    }

    using var read = world.Read();
    Assert.Equal(1, read.Resource<Counter>().Value);
  }

  [Fact]
  public void A_reference_stays_valid_for_its_whole_scope() {
    using var world = CreateRuntime().CreateWorld();
    world.SetResource(new Counter { Value = 1 });
    using var write = world.Write();
    ref var counter = ref write.Resource<Counter>();
    counter.Value = 7;
    Assert.True(Unsafe.AreSame(ref counter, ref write.Resource<Counter>()));
    Assert.Equal(7, write.Resource<Counter>().Value);
  }

  [Fact]
  public void Resource_of_a_disposed_scope_is_rejected() {
    using var world = CreateRuntime().CreateWorld();
    world.SetResource(new Counter());
    var read = world.Read();
    read.Dispose();
    var rejected = false;
    try {
      _ = read.Resource<Counter>().Value;
    }
    catch (InvalidOperationException) {
      rejected = true;
    }

    Assert.True(rejected);
  }

  [Fact]
  public void Worlds_of_one_runtime_keep_independent_resources() {
    var runtime = CreateRuntime();
    using var first = runtime.CreateWorld();
    using var second = runtime.CreateWorld();
    first.SetResource(new Counter { Value = 1 });
    second.SetResource(new Counter { Value = 2 });
    Assert.True(first.RemoveResource<Counter>());
    Assert.False(first.HasResource<Counter>());
    using var read = second.Read();
    Assert.Equal(2, read.Resource<Counter>().Value);
  }

  [Fact]
  public void A_component_type_can_also_be_a_resource_without_touching_entities() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(1, 0, 0)));
    world.SetResource(new Position(new Vector3(9, 0, 0)));
    using (var write = world.Write()) {
      write.Resource<Position>() = new Position(new Vector3(8, 0, 0));
      Assert.Equal(1, write.Get<Position>(entity).Value.X);
      Assert.Equal(8, write.Resource<Position>().Value.X);
    }

    Assert.Equal(1u, world.EntityCount);
    Assert.True(world.RemoveResource<Position>());
    using var read = world.Read();
    Assert.Equal(1, read.Get<Position>(entity).Value.X);
  }

  [Fact]
  public void Statistics_count_resources_and_their_bytes_apart_from_chunk_payloads() {
    using var world = CreateRuntime().CreateWorld();
    var empty = world.GetStatistics();
    Assert.Equal(0, empty.ResourceCount);
    Assert.Equal(0, empty.ResourceBytes);
    world.SetResource(new Gravity());
    world.SetResource(new Counter());
    world.SetResource(new Counter { Value = 1 });
    var filled = world.GetStatistics();
    Assert.Equal(2, filled.ResourceCount);
    Assert.Equal(Unsafe.SizeOf<Gravity>() + Unsafe.SizeOf<Counter>(), filled.ResourceBytes);
    Assert.Equal(empty.ActivePayloadBytes, filled.ActivePayloadBytes);
    world.RemoveResource<Gravity>();
    var trimmed = world.GetStatistics();
    Assert.Equal(1, trimmed.ResourceCount);
    Assert.Equal(Unsafe.SizeOf<Counter>(), trimmed.ResourceBytes);
    world.ValidateInvariants();
  }

  [Fact]
  public void Native_memory_is_one_block_per_resource_and_is_released() {
    var allocator = new TrackingNativeAllocator();
    var world = CreateRuntime().CreateWorld(allocator);
    var baseline = allocator.ActiveBlocks;
    world.SetResource(new Gravity());
    world.SetResource(new Counter());
    Assert.Equal(baseline + 2, allocator.ActiveBlocks);
    // Replacing reuses the block.
    world.SetResource(new Counter { Value = 3 });
    Assert.Equal(baseline + 2, allocator.ActiveBlocks);
    world.RemoveResource<Gravity>();
    Assert.Equal(baseline + 1, allocator.ActiveBlocks);
    world.Dispose();
    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Fact]
  public void Failed_allocation_leaves_no_resource_behind() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateRuntime().CreateWorld(allocator);
    allocator.FailNextAllocation();
    Assert.Throws<OutOfMemoryException>(() => world.SetResource(new Gravity()));
    Assert.False(world.HasResource<Gravity>());
    Assert.Equal(0, world.GetStatistics().ResourceCount);
    world.SetResource(new Gravity { Y = 1 });
    using var read = world.Read();
    Assert.Equal(1, read.Resource<Gravity>().Y);
  }

  [Fact]
  public void Disposed_World_rejects_every_resource_call() {
    var world = CreateRuntime().CreateWorld();
    world.SetResource(new Counter());
    world.Dispose();
    Assert.Throws<ObjectDisposedException>(() => world.SetResource(new Counter()));
    Assert.Throws<ObjectDisposedException>(() => world.RemoveResource<Counter>());
    Assert.Throws<ObjectDisposedException>(() => world.HasResource<Counter>());
  }

  [Fact]
  public void Reading_and_writing_a_resource_in_a_scope_allocates_nothing() {
    using var world = CreateRuntime().CreateWorld();
    world.SetResource(new Counter());
    long checksum = 0;
    for (var iteration = 0; iteration < 128; iteration++) checksum += Touch(world);
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 1000; iteration++) checksum += Touch(world);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    Assert.True(checksum > 0);
  }

  private static long Touch(World world) {
    using (var write = world.Write()) {
      write.Resource<Counter>().Value++;
    }

    using var read = world.Read();
    return read.Resource<Counter>().Value;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct Gravity {
    public float Y;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct Counter {
    public long Value;
  }
}
