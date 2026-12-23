// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Stride.Tests.Fixtures;
using Stride.Core.Mathematics;

namespace Roxy.Entities.Stride.Tests;

public sealed class InstancePackerTests {
  // Enough 48-byte rows for more than one chunk.
  private const int SEVERAL_CHUNKS = 5_000;

  [Fact]
  public void Empty_crowd_packs_nothing() {
    using var world = CreateWorld();
    using var packer = new InstancePacker<Crowd>(world, 4);

    packer.Pack();

    Assert.Equal(0, packer.Count);
    Assert.Equal(4, packer.Capacity);
    Assert.True(packer.Worlds.IsEmpty);
    Assert.True(packer.Inverses.IsEmpty);
  }

  [Fact]
  public void Several_chunks_and_archetypes_are_packed_together() {
    using var world = CreateWorld();
    for (var index = 0; index < SEVERAL_CHUNKS; index++) {
      var entity = Spawn<Crowd>(world, index);
      if (index % 2 == 0) {
        world.Add<Extra>(entity);
      }
    }

    using var packer = new InstancePacker<Crowd>(world, 1);

    Assert.Equal(Enumerable.Range(0, SEVERAL_CHUNKS), PackOrigins(packer).Order());
  }

  [Fact]
  public void Entities_without_the_tag_or_the_transform_are_left_out() {
    using var world = CreateWorld();
    Spawn<Crowd>(world, 1);
    Spawn<OtherCrowd>(world, 2);
    world.Add<Crowd>(world.Create());

    using var packer = new InstancePacker<Crowd>(world, 4);

    Assert.Equal([1], PackOrigins(packer));
  }

  [Fact]
  public void Disabled_rows_are_left_out_without_gaps() {
    using var world = CreateWorld();
    var entities = Enumerable.Range(0, 6).Select(index => Spawn<HideableCrowd>(world, index)).ToArray();
    using (var write = world.Write()) {
      write.SetEnabled<HideableCrowd>(entities[0], false);
      write.SetEnabled<HideableCrowd>(entities[3], false);
    }

    using var packer = new InstancePacker<HideableCrowd>(world, 8);

    Assert.Equal([1, 2, 4, 5], PackOrigins(packer));
  }

  [Fact]
  public void Growing_doubles_and_shrinking_keeps_the_capacity() {
    using var world = CreateWorld();
    var entities = Enumerable.Range(0, 5).Select(index => Spawn<Crowd>(world, index)).ToArray();
    using var packer = new InstancePacker<Crowd>(world, 2);

    packer.Pack();
    Assert.Equal(5, packer.Count);
    Assert.Equal(8, packer.Capacity);

    foreach (var entity in entities.AsSpan(1)) world.Destroy(entity);

    Assert.Equal([0], PackOrigins(packer));
    Assert.Equal(8, packer.Capacity);
  }

  [Theory]
  [InlineData(1024, 1025, 2048)]
  [InlineData(1, 5, 8)]
  [InlineData(20_000_000, 20_000_001, InstancePacker<Crowd>.MAX_CAPACITY)]
  public void Growth_doubles_up_to_the_largest_buffer(int current, long required, int expected)
    => Assert.Equal(expected, InstancePacker<Crowd>.Grow(current, required));

  [Fact]
  public void More_instances_than_the_largest_buffer_are_refused()
    => Assert.Throws<InvalidOperationException>(()
      => InstancePacker<Crowd>.Grow(1, InstancePacker<Crowd>.MAX_CAPACITY + 1L));

  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  [InlineData(int.MaxValue)]
  public void Capacity_outside_the_limits_is_refused(int capacity) {
    using var world = CreateWorld();

    Assert.Throws<ArgumentOutOfRangeException>(() => new InstancePacker<Crowd>(world, capacity));
  }

  [Fact]
  public void Failed_growth_keeps_the_previous_buffer_and_releases_the_world() {
    using var world = CreateWorld();
    var allocator = new CountingAllocator();
    using var packer = new InstancePacker<Crowd>(world, 1, allocator);
    Spawn<Crowd>(world, 1);
    packer.Pack();
    Spawn<Crowd>(world, 2);
    allocator.FailNext = true;

    Assert.Throws<OutOfMemoryException>(packer.Pack);

    Assert.Equal([1], Origins(packer));
    Assert.Equal([1, 2], PackOrigins(packer));
  }

  [Fact]
  public void Conflicting_access_is_refused() {
    using var world = CreateWorld();
    using var packer = new InstancePacker<Crowd>(world, 1);
    using var write = world.Write();

    Assert.Throws<InvalidOperationException>(packer.Pack);
  }

  [Fact]
  public void Every_native_block_is_released() {
    var allocator = new CountingAllocator();
    using var world = CreateWorld();
    for (var index = 0; index < 9; index++) Spawn<Crowd>(world, index);

    var packer = new InstancePacker<Crowd>(world, 1, allocator);
    packer.Pack();
    Assert.Equal(2, allocator.ActiveBlocks);
    packer.Dispose();
    packer.Dispose();

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Fact]
  public void Packing_at_a_stable_capacity_allocates_nothing() {
    using var world = CreateWorld();
    for (var index = 0; index < SEVERAL_CHUNKS; index++) {
      Spawn<Crowd>(world, index);
      Spawn<HideableCrowd>(world, index);
    }

    using var blocks = new InstancePacker<Crowd>(world, SEVERAL_CHUNKS);
    using var rows = new InstancePacker<HideableCrowd>(world, SEVERAL_CHUNKS);
    for (var iteration = 0; iteration < 32; iteration++) Exercise();

    // Retire unused allocation-context bytes first: https://github.com/dotnet/runtime/issues/134724
    GC.Collect(2, GCCollectionMode.Forced, true, false);
    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var iteration = 0; iteration < 32; iteration++) Exercise();
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
    return;

    void Exercise() {
      blocks.Pack();
      rows.Pack();
    }
  }

  [Fact]
  public void Worlds_and_inverses_describe_the_same_instances() {
    using var world = CreateWorld();
    var expected = Matrix.Scaling(1, 2, 3) * Matrix.RotationYawPitchRoll(0.1f, 0.2f, 0.3f) *
                   Matrix.Translation(4, 5, 6);
    var entity = world.Create();
    world.Add<Crowd>(entity);
    world.Add(entity, InstanceTransform.FromMatrix(expected));
    using var packer = new InstancePacker<Crowd>(world, 1);

    packer.Pack();

    Assert.Equal(expected, packer.Worlds[0]);
    AssertClose(Matrix.Identity, packer.Worlds[0] * packer.Inverses[0]);
  }

  [Fact]
  public void Bounds_cover_the_origins() {
    using var world = CreateWorld();
    Spawn<Crowd>(world, -3);
    Spawn<Crowd>(world, 7);
    using var packer = new InstancePacker<Crowd>(world, 2);

    packer.Pack();

    Assert.Equal(new Vector3(-3, 0, 0), packer.Bounds.Minimum);
    Assert.Equal(new Vector3(7, 0, 0), packer.Bounds.Maximum);
  }

  private static void AssertClose(Matrix expected, Matrix actual) {
    for (var index = 0; index < 16; index++) Assert.Equal(expected[index], actual[index], 1e-5f);
  }

  private static World CreateWorld()
    => new RuntimeBuilder().AddModule<StrideModule>().AddModule<TestModule>().Build().CreateWorld();

  private static Entity Spawn<TTag>(World world, int origin) where TTag : unmanaged, IComponent {
    var entity = world.Create();
    world.Add<TTag>(entity);
    world.Add(entity, new InstanceTransform { OriginX = origin });
    return entity;
  }

  private static int[] PackOrigins<TTag>(InstancePacker<TTag> packer) where TTag : unmanaged, IComponent {
    packer.Pack();
    return Origins(packer);
  }

  private static int[] Origins<TTag>(InstancePacker<TTag> packer) where TTag : unmanaged, IComponent {
    var origins = new int[packer.Count];
    for (var index = 0; index < origins.Length; index++) origins[index] = (int)packer.Worlds[index].M41;
    return origins;
  }
}
