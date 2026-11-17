// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Storage;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Access;

public sealed class WorldLifetimeTests {
  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "Explicit disposal tests blocked disposal and idempotence; using guarantees cleanup if an assertion fails.")]
  public void Dispose_with_a_reader_does_not_invalidate_the_world() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    using var reader = world.Read();
    Assert.Throws<InvalidOperationException>(world.Dispose);
    Assert.Equal(0u, world.EntityCount);
    reader.Dispose();
    world.Dispose();
    world.Dispose();
    Assert.Throws<ObjectDisposedException>(() => { world.Read(); });
  }

  [Fact]
  public void New_world_has_only_empty_metadata_and_no_native_memory() {
    var allocator = new TrackingNativeAllocator();
    var runtime = CreateRuntime();
    using var first = runtime.CreateWorld(allocator);
    using var second = runtime.CreateWorld(allocator);
    using var otherRuntime = CreateRuntime().CreateWorld(allocator);
    Assert.NotEqual(0ul, first.Id);
    Assert.NotEqual(first.Id, second.Id);
    Assert.NotEqual(first.Id, otherRuntime.Id);
    Assert.NotEqual(second.Id, otherRuntime.Id);
    Assert.Equal(new WorldStatistics(0, 0, 0, 1, 0, 0, 0, 0, 0), first.GetStatistics());
    Assert.Equal(first.GetStatistics(), second.GetStatistics());
    Assert.Equal(0, allocator.AllocateCalls);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "Early disposal is required to test post-disposal guards; using remains a failure-path cleanup guard.")]
  public void Disposed_world_keeps_id_but_rejects_all_storage_and_access() {
    using var world = CreateRuntime().CreateWorld();
    var id = world.Id;
    world.Dispose();
    world.Dispose();
    Assert.Equal(id, world.Id);
    Assert.Throws<ObjectDisposedException>(() => { _ = world.EntityCount; });
    Assert.Throws<ObjectDisposedException>(() => { _ = world.GetStatistics(); });
    Assert.Throws<ObjectDisposedException>(() => { world.Read(); });
    Assert.Throws<ObjectDisposedException>(() => { world.Write(); });
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "Rejected disposal must leave active readers and their World usable; using guarantees cleanup.")]
  public void Multiple_readers_block_write_and_disposal_until_all_are_released() {
    using var world = CreateRuntime().CreateWorld();
    using var first = world.Read();
    using var second = world.Read();
    Assert.Throws<InvalidOperationException>(() => { world.Write(); });
    first.Dispose();
    first.Dispose();
    Assert.Throws<InvalidOperationException>(() => { world.Write(); });
    Assert.Throws<InvalidOperationException>(world.Dispose);
    Assert.Equal(0u, world.GetStatistics().EntityCount);
    second.Dispose();
    using var writer = world.Write();
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "Rejected disposal must preserve the writer and its World; using guarantees cleanup.")]
  public void Writer_blocks_both_access_kinds_and_disposal_without_invalidating_world() {
    using var world = CreateRuntime().CreateWorld();
    using var writer = world.Write();
    Assert.Throws<InvalidOperationException>(() => { world.Read(); });
    Assert.Throws<InvalidOperationException>(() => { world.Write(); });
    Assert.Throws<InvalidOperationException>(world.Dispose);
    Assert.Equal(0u, world.EntityCount);
    writer.Dispose();
    using var reader = world.Read();
  }

  [Fact]
  public void Old_reader_copy_cannot_release_a_new_reader() {
    using var world = CreateRuntime().CreateWorld();
    using var original = world.Read();
    var copy = original;
    original.Dispose();
    using var current = world.Read();
    copy.Dispose();
    Assert.Throws<InvalidOperationException>(() => { world.Write(); });
    current.Dispose();
    using var writer = world.Write();
  }

  [Fact]
  public void Old_writer_copy_cannot_release_a_new_writer() {
    using var world = CreateRuntime().CreateWorld();
    using var original = world.Write();
    var copy = original;
    original.Dispose();
    using var current = world.Write();
    copy.Dispose();
    Assert.Throws<InvalidOperationException>(() => { world.Read(); });
    Assert.Throws<InvalidOperationException>(() => { world.Write(); });
    current.Dispose();
    using var reader = world.Read();
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "Disposal precedes stale-scope releases deliberately; using protects cleanup if the test fails earlier.")]
  public void Default_and_expired_scopes_are_harmless_even_after_world_disposal() {
    default(ReadScope).Dispose();
    default(WriteScope).Dispose();
    using var world = CreateRuntime().CreateWorld();
    var reader = world.Read();
    var readerCopy = reader;
    reader.Dispose();
    var writer = world.Write();
    var writerCopy = writer;
    writer.Dispose();
    world.Dispose();
    readerCopy.Dispose();
    writerCopy.Dispose();
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "The test disposes one World while another remains borrowed; using guarantees cleanup of both.")]
  public void Access_and_disposal_are_independent_between_worlds() {
    var runtime = CreateRuntime();
    using var first = runtime.CreateWorld();
    using var second = runtime.CreateWorld();
    using var reader = first.Read();
    using var writer = second.Write();
    writer.Dispose();
    second.Dispose();
    Assert.Equal(0u, first.EntityCount);
    Assert.Throws<InvalidOperationException>(first.Dispose);
  }

  [Fact]
  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification = "Assert.Throws invokes the action synchronously before the outer using disposes the World.")]
  public void Using_scope_releases_access_after_exception() {
    using var world = CreateRuntime().CreateWorld();
    Assert.Throws<InvalidOperationException>((Action)(() =>
    {
      using var writer = world.Write();
      throw new InvalidOperationException("test");
    }));
    using var reader = world.Read();
  }

  [Fact]
  public void Warm_access_cycles_allocate_no_managed_memory() {
    using var world = CreateRuntime().CreateWorld();
    world.Read().Dispose();
    world.Write().Dispose();
    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var index = 0; index < 100; index++) {
      world.Read().Dispose();
      world.Write().Dispose();
    }

    Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
  }

  [Fact]
  public void Entity_page_fault_is_only_visited_on_growth_and_is_retryable() {
    var faults = new PreparationFaults();
    var table = new EntityTable(faults: faults);
    faults.Arm(PreparationStage.EntityPage);
    Assert.Throws<OutOfMemoryException>(() => table.Reserve());
    Assert.Equal(0u, table.AllocatedSlotCount);
    Assert.Equal(0, table.PageCount);
    var first = table.Reserve();
    table.Publish(first, new EntityLocation(1, 0));
    faults.Arm(PreparationStage.EntityPage);
    for (var index = 1; index < 4096; index++) {
      var slot = table.Reserve();
      table.Publish(slot, new EntityLocation(1, (uint)index));
    }

    Assert.Throws<OutOfMemoryException>(() => table.Reserve());
    Assert.Equal(4096u, table.AllocatedSlotCount);
    Assert.Equal(1, table.PageCount);
    Assert.True(table.TryLocate(first.Index, first.Generation, out var location));
    Assert.Equal(new EntityLocation(1, 0), location);
    var next = table.Reserve();
    Assert.Equal(4096u, next.Index);
    Assert.Equal(2, table.PageCount);
    table.Cancel(next);
    faults.Arm(PreparationStage.EntityPage);
    var recycled = table.Reserve();
    Assert.Equal(next.Index, recycled.Index);
    faults.Disarm();
  }
}
