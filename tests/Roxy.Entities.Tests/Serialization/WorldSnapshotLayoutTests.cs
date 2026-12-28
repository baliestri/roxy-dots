// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Runtime.InteropServices;
using Roxy.Entities.Serialization;

namespace Roxy.Entities.Tests.Serialization;

/// <summary>Snapshots refuse a component or resource whose fields changed while its size stayed the same.</summary>
public sealed class WorldSnapshotLayoutTests {
  private const ulong LAYOUT_A = 0xA1;
  private const ulong LAYOUT_B = 0xB2;

  /// <summary>
  ///   Written by the 1.0.0 runtime: one entity with <c>Position { X = 7, Y = 9 }</c> and the tag <c>Player</c>,
  ///   and the resource <c>SimConfig { Tick = 5 }</c>.
  /// </summary>
  internal static ReadOnlySpan<byte> Version1Snapshot
    => [
      0x52, 0x4F, 0x58, 0x59, 0x01, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x05, 0x00,
      0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF,
      0x01, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x08, 0x00, 0x00, 0x00, 0x50, 0x6F, 0x73, 0x69, 0x74, 0x69,
      0x6F, 0x6E, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00, 0x06, 0x00, 0x00, 0x00, 0x50, 0x6C, 0x61, 0x79, 0x65, 0x72,
      0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x02, 0x00, 0x00, 0x00,
      0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00,
      0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x07, 0x00, 0x00, 0x00, 0x09, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00,
      0x00, 0x00, 0x00, 0x00, 0x09, 0x00, 0x00, 0x00, 0x53, 0x69, 0x6D, 0x43, 0x6F, 0x6E, 0x66, 0x69, 0x67, 0x04,
      0x00, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00
    ];

  /// <summary>
  ///   Written by the 1.4.0 runtime: what <see cref="Version1Snapshot" /> has, with the layout hash <c>0xA1</c>, and
  ///   another entity with <c>Stunned { Seconds = 3 }</c>, disabled.
  /// </summary>
  private static ReadOnlySpan<byte> Version2Snapshot
    => [
      0x52, 0x4F, 0x58, 0x59, 0x02, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x08, 0x00,
      0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF,
      0x02, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x08, 0x00, 0x00, 0x00, 0x50, 0x6F, 0x73, 0x69, 0x74, 0x69,
      0x6F, 0x6E, 0x08, 0x00, 0x00, 0x00, 0xA1, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x06, 0x00,
      0x00, 0x00, 0x50, 0x6C, 0x61, 0x79, 0x65, 0x72, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
      0x00, 0x00, 0x01, 0x00, 0x07, 0x00, 0x00, 0x00, 0x53, 0x74, 0x75, 0x6E, 0x6E, 0x65, 0x64, 0x04, 0x00, 0x00,
      0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x01, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF,
      0xFF, 0x01, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01,
      0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00,
      0x00, 0x07, 0x00, 0x00, 0x00, 0x09, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01,
      0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00,
      0x00, 0x01, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x07, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x8E,
      0x09, 0x00, 0x00, 0x00, 0x53, 0x69, 0x6D, 0x43, 0x6F, 0x6E, 0x66, 0x69, 0x67, 0x04, 0x00, 0x00, 0x00, 0xA1,
      0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00
    ];

  [Fact]
  public void Snapshots_are_written_in_format_version_3() {
    var snapshot = Write(CreateRuntime(LAYOUT_A, LAYOUT_A));
    Assert.Equal((byte)3, snapshot[4]);
    Assert.Equal((byte)0, snapshot[5]);
  }

  [Fact]
  public void The_same_layout_hash_restores() {
    var snapshot = Write(CreateRuntime(LAYOUT_A, LAYOUT_A));
    using var target = CreateRuntime(LAYOUT_A, LAYOUT_A).CreateWorld();
    WorldSnapshot.Read(target, snapshot);
    Assert.Equal(1u, target.EntityCount);
    AssertRestored(target);
  }

  [Fact]
  public void A_component_with_another_layout_hash_is_refused_by_name() {
    var snapshot = Write(CreateRuntime(LAYOUT_A, LAYOUT_A));
    using var target = CreateRuntime(LAYOUT_B, LAYOUT_A).CreateWorld();
    var error = Assert.Throws<InvalidOperationException>(() => WorldSnapshot.Read(target, snapshot));
    Assert.Contains("'Position'", error.Message, StringComparison.Ordinal);
    Assert.Contains("layout", error.Message, StringComparison.Ordinal);
  }

  [Fact]
  public void A_resource_with_another_layout_hash_is_refused_by_name() {
    var snapshot = Write(CreateRuntime(LAYOUT_A, LAYOUT_A));
    using var target = CreateRuntime(LAYOUT_A, LAYOUT_B).CreateWorld();
    var error = Assert.Throws<InvalidOperationException>(() => WorldSnapshot.Read(target, snapshot));
    Assert.Contains("'SimConfig'", error.Message, StringComparison.Ordinal);
    Assert.Contains("layout", error.Message, StringComparison.Ordinal);
  }

  [Fact]
  public void A_resource_left_out_of_the_restore_is_not_compared() {
    var snapshot = Write(CreateRuntime(LAYOUT_A, LAYOUT_A));
    using var target = CreateRuntime(LAYOUT_A, LAYOUT_B).CreateWorld();
    WorldSnapshot.Read(target, snapshot, new SnapshotOptions { IncludeResources = false });
    Assert.False(target.HasResource<SimConfig>());
  }

  [Theory]
  // Zero is "no hash": registered by hand, or written before hashes existed. It never blocks a restore.
  [InlineData(0UL, LAYOUT_B)]
  [InlineData(LAYOUT_A, 0UL)]
  [InlineData(0UL, 0UL)]
  public void A_missing_hash_on_either_side_skips_the_check(ulong written, ulong read) {
    var snapshot = Write(CreateRuntime(written, written));
    using var target = CreateRuntime(read, read).CreateWorld();
    WorldSnapshot.Read(target, snapshot);
    Assert.Equal(1u, target.EntityCount);
    AssertRestored(target);
  }

  [Fact]
  public void A_version_1_snapshot_still_restores_into_a_runtime_with_hashes() {
    using var target = CreateRuntime(LAYOUT_A, LAYOUT_A).CreateWorld();
    WorldSnapshot.Read(target, Version1Snapshot);
    Assert.Equal(1u, target.EntityCount);
    AssertRestored(target);
  }

  [Fact]
  public void A_version_2_snapshot_still_restores_and_compares_the_hashes() {
    var runtime = CreateBuilder(LAYOUT_A, LAYOUT_A).RegisterComponent<Stunned>("Stunned").Build();
    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, Version2Snapshot);
    Assert.Equal(2u, target.EntityCount);
    AssertRestored(target);
    var stunned = new Entity(target.Id, 1, 1);
    using (var read = target.Read()) {
      Assert.Equal(3, read.Get<Stunned>(stunned).Seconds);
      Assert.False(read.IsEnabled<Stunned>(stunned));
    }

    using var other = CreateBuilder(LAYOUT_B, LAYOUT_A).RegisterComponent<Stunned>("Stunned").Build().CreateWorld();
    Assert.Throws<InvalidOperationException>(() => WorldSnapshot.Read(other, Version2Snapshot));
  }

  [Fact]
  public void A_registration_without_a_hash_agrees_with_one_that_has_it() {
    // The hash given by any of the equivalent registrations is kept, whatever their order.
    var builder = new RuntimeBuilder()
      .RegisterComponent<Position>("Position")
      .RegisterComponent<Position>("Position", LAYOUT_A)
      .RegisterComponent<Position>("Position")
      .RegisterTag<Player>("Player")
      .RegisterResource<SimConfig>("SimConfig", LAYOUT_A)
      .RegisterResource<SimConfig>("SimConfig");
    var snapshot = Write(builder.Build());
    using var target = CreateRuntime(LAYOUT_B, LAYOUT_A).CreateWorld();
    Assert.Throws<InvalidOperationException>(() => WorldSnapshot.Read(target, snapshot));
    using var otherTarget = CreateRuntime(LAYOUT_A, LAYOUT_B).CreateWorld();
    Assert.Throws<InvalidOperationException>(() => WorldSnapshot.Read(otherTarget, snapshot));
  }

  [Fact]
  public void Two_different_hashes_for_one_type_conflict() {
    var components = new RuntimeBuilder().RegisterComponent<Position>("Position", LAYOUT_A);
    Assert.Throws<InvalidOperationException>(() => components.RegisterComponent<Position>("Position", LAYOUT_B));
    var resources = new RuntimeBuilder().RegisterResource<SimConfig>("SimConfig", LAYOUT_A);
    Assert.Throws<InvalidOperationException>(() => resources.RegisterResource<SimConfig>("SimConfig", LAYOUT_B));
  }

  private static Runtime CreateRuntime(ulong positionLayout, ulong configLayout)
    => CreateBuilder(positionLayout, configLayout).Build();

  private static RuntimeBuilder CreateBuilder(ulong positionLayout, ulong configLayout)
    => new RuntimeBuilder()
      .RegisterComponent<Position>("Position", positionLayout)
      .RegisterTag<Player>("Player")
      .RegisterResource<SimConfig>("SimConfig", configLayout);

  private static byte[] Write(Runtime runtime) {
    using var world = runtime.CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position { X = 7, Y = 9 });
    world.Add<Player>(entity);
    world.SetResource(new SimConfig { Tick = 5 });
    var buffer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(world, buffer);
    return buffer.WrittenSpan.ToArray();
  }

  private static void AssertRestored(World target) {
    Assert.True(target.HasResource<SimConfig>());
    var query = target.Query().Read<Position>().Prepare();
    var rows = 0;
    using (var scope = query.Read()) {
      foreach (var chunk in scope) {
        foreach (var position in chunk.Read<Position>()) {
          Assert.Equal(7, position.X);
          Assert.Equal(9, position.Y);
          rows++;
        }
      }
    }

    Assert.Equal(1, rows);
    using var read = target.Read();
    Assert.Equal(5, read.Resource<SimConfig>().Tick);
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct Position : IComponent {
    public int X;
    public int Y;
  }

  private struct Player : IComponent;

  private readonly record struct Stunned(int Seconds) : IEnableableComponent;

  private struct SimConfig {
    public int Tick;
  }
}
