// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Memory;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Memory;

public sealed class NativeBlockTests {
  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "Explicit disposal verifies aliases and idempotence; using prevents native leaks on assertion failure.")]
  public unsafe void Native_block_is_aligned_and_freed_once() {
    var allocator = new TrackingNativeAllocator();
    using var block = NativeBlock.Allocate(allocator, 16384, 64);
    var alias = block;

    Assert.NotEqual(0, block.Address);
    Assert.Equal(0, block.Address & 63);
    Assert.Equal((nuint)16384, block.ByteCount);
    Assert.False(block.IsDisposed);
    Assert.Same(block, alias);
    Assert.Equal(1, allocator.ActiveBlocks);
    Assert.Equal(1, allocator.AllocateCalls);
    Assert.Equal(0, allocator.FreeCalls);
    var payload = new Span<byte>((void*)block.Address, 16384);
    payload.Fill(0x5a);
    Assert.Equal((byte)0x5a, payload[0]);
    Assert.Equal((byte)0x5a, payload[^1]);

    alias.Dispose();
    block.Dispose();

    Assert.True(block.IsDisposed);
    Assert.Equal((nuint)16384, block.ByteCount);
    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(1, allocator.FreeCalls);
    Assert.Throws<ObjectDisposedException>(() => { _ = block.Address; });
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "The assertion observes the explicit Free call; using prevents native leaks if the test fails earlier.")]
  public void Dispose_clears_the_owner_before_calling_free() {
    var allocator = new ObservingAllocator();
    using var block = NativeBlock.Allocate(allocator, 16384, 64);
    allocator.Owner = block;

    block.Dispose();

    Assert.True(allocator.OwnerWasDisposedBeforeFree);
    Assert.Equal(0, allocator.Tracking.ActiveBlocks);
    Assert.Equal(1, allocator.Tracking.FreeCalls);
  }

  [Theory]
  [InlineData(1, 1)]
  [InlineData(3, 2)]
  [InlineData(17, 4)]
  [InlineData(65, 64)]
  [InlineData(16384, 256)]
  public void Native_memory_supports_power_of_two_alignment_and_nonmultiple_sizes(int bytes, int alignment) {
    var allocator = new TrackingNativeAllocator();
    using (var block = NativeBlock.Allocate(allocator, (nuint)bytes, (nuint)alignment)) {
      Assert.Equal((nuint)bytes, block.ByteCount);
      Assert.Equal(0, block.Address & alignment - 1);
      Assert.Equal(1, allocator.ActiveBlocks);
    }

    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(1, allocator.FreeCalls);
  }

  [Fact]
  public void Null_allocator_is_rejected() {
    Assert.Throws<ArgumentNullException>(() => AllocateAndDispose(null!, 16384, 64));
  }

  [Fact]
  public void Zero_bytes_are_rejected_before_calling_the_allocator() {
    var allocator = new TrackingNativeAllocator();

    Assert.Throws<ArgumentOutOfRangeException>(() => AllocateAndDispose(allocator, 0, 64));
    Assert.Equal(0, allocator.AllocateCalls);
    Assert.Equal(0, allocator.FreeCalls);
    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(3)]
  [InlineData(6)]
  [InlineData(63)]
  [InlineData(65)]
  public void Invalid_alignment_is_rejected_before_calling_the_allocator(int alignment) {
    var allocator = new TrackingNativeAllocator();

    Assert.Throws<ArgumentOutOfRangeException>(() => AllocateAndDispose(allocator, 16384, (nuint)alignment));
    Assert.Equal(0, allocator.AllocateCalls);
    Assert.Equal(0, allocator.FreeCalls);
    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Fact]
  public void Null_allocation_throws_without_freeing_zero_and_the_allocator_recovers() {
    var allocator = new TrackingNativeAllocator();
    allocator.FailNextAllocation();

    Assert.Throws<OutOfMemoryException>(() => AllocateAndDispose(allocator, 16384, 64));
    Assert.Equal(1, allocator.AllocateCalls);
    Assert.Equal(0, allocator.FreeCalls);
    Assert.Equal(0, allocator.ActiveBlocks);

    using (var block = NativeBlock.Allocate(allocator, 16384, 64)) {
      Assert.False(block.IsDisposed);
      Assert.Equal(2, allocator.AllocateCalls);
      Assert.Equal(1, allocator.ActiveBlocks);
    }

    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(1, allocator.FreeCalls);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "Explicit disposal verifies both allocators and idempotence; using protects both native allocations on failure.")]
  public void Failed_allocation_does_not_dispose_an_existing_block_or_affect_another_allocator() {
    var allocator = new TrackingNativeAllocator();
    var other = new TrackingNativeAllocator();
    using var block = NativeBlock.Allocate(allocator, 16384, 64);
    var address = block.Address;
    allocator.FailNextAllocation();

    using var independent = NativeBlock.Allocate(other, 16384, 64);
    Assert.Throws<OutOfMemoryException>(() => AllocateAndDispose(allocator, 16384, 64));
    Assert.Equal(address, block.Address);
    Assert.False(independent.IsDisposed);
    Assert.Equal(1, allocator.ActiveBlocks);
    Assert.Equal(1, other.ActiveBlocks);
    block.Dispose();
    block.Dispose();
    independent.Dispose();
    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(0, other.ActiveBlocks);
    Assert.Equal(2, allocator.AllocateCalls);
    Assert.Equal(1, other.AllocateCalls);
    Assert.Equal(1, allocator.FreeCalls);
    Assert.Equal(1, other.FreeCalls);
  }

  [Fact]
  public void Tracking_allocator_counts_attempts_and_rejects_unknown_or_double_free() {
    var allocator = new TrackingNativeAllocator();
    allocator.FailNextAllocation();
    var failedAddress = allocator.Allocate(16384, 64);
    try {
      Assert.Equal(0, failedAddress);
      Assert.Equal(1, allocator.AllocateCalls);
      Assert.Equal(0, allocator.ActiveBlocks);
    }
    finally {
      if (failedAddress != 0) {
        allocator.Free(failedAddress);
      }
    }

    var address = allocator.Allocate(16384, 64);
    var freed = false;
    try {
      Assert.NotEqual(0, address);
      Assert.Equal(2, allocator.AllocateCalls);
      Assert.Equal(1, allocator.ActiveBlocks);
      Assert.Throws<InvalidOperationException>(() => allocator.Free(0));
      Assert.Throws<InvalidOperationException>(() => allocator.Free(1));
      Assert.Equal(0, allocator.FreeCalls);
      Assert.Equal(1, allocator.ActiveBlocks);

      allocator.Free(address);
      freed = true;
      Assert.Equal(0, allocator.ActiveBlocks);
      Assert.Equal(1, allocator.FreeCalls);
      Assert.Throws<InvalidOperationException>(() => allocator.Free(address));
      Assert.Equal(1, allocator.FreeCalls);
    }
    finally {
      if (!freed &&
          address != 0) {
        allocator.Free(address);
      }
    }
  }

  [Theory]
  [InlineData((int)PreparationStage.EntityPage)]
  [InlineData((int)PreparationStage.Archetype)]
  [InlineData((int)PreparationStage.Transition)]
  [InlineData((int)PreparationStage.ChunkMetadata)]
  [InlineData((int)PreparationStage.NativePayload)]
  [InlineData((int)PreparationStage.AfterNativePayload)]
  [InlineData((int)PreparationStage.TargetAppend)]
  [InlineData((int)PreparationStage.SourceRemoval)]
  public void Every_preparation_stage_is_disarmed_by_default_and_fails_once_when_armed(int stageValue) {
    var stage = (PreparationStage)stageValue;
    var differentStage =
      stage == PreparationStage.EntityPage ? PreparationStage.Archetype : PreparationStage.EntityPage;
    var faults = new PreparationFaults();
    faults.Before(stage);
    faults.Before(stage);

    faults.Arm(stage);
    faults.Before(differentStage);
    Assert.Throws<OutOfMemoryException>(() => faults.Before(stage));
    faults.Before(stage);
    faults.Before(differentStage);
  }

  [Theory]
  [InlineData((int)PreparationStage.EntityPage)]
  [InlineData((int)PreparationStage.Archetype)]
  [InlineData((int)PreparationStage.Transition)]
  [InlineData((int)PreparationStage.ChunkMetadata)]
  [InlineData((int)PreparationStage.NativePayload)]
  [InlineData((int)PreparationStage.AfterNativePayload)]
  [InlineData((int)PreparationStage.TargetAppend)]
  [InlineData((int)PreparationStage.SourceRemoval)]
  public void Only_matching_stages_count_toward_the_second_occurrence(int stageValue) {
    var stage = (PreparationStage)stageValue;
    var differentStage =
      stage == PreparationStage.EntityPage ? PreparationStage.Archetype : PreparationStage.EntityPage;
    var faults = new PreparationFaults();
    faults.Arm(stage, 2);

    faults.Before(differentStage);
    faults.Before(stage);
    faults.Before(differentStage);
    Assert.Throws<OutOfMemoryException>(() => faults.Before(stage));
    faults.Before(stage);
    faults.Before(stage);
  }

  [Fact]
  public void Disarm_cancels_pending_failure_and_can_be_repeated() {
    var faults = new PreparationFaults();
    faults.Disarm();
    faults.Arm(PreparationStage.NativePayload, 2);
    faults.Before(PreparationStage.NativePayload);
    faults.Disarm();
    faults.Disarm();
    faults.Before(PreparationStage.NativePayload);
    faults.Before(PreparationStage.NativePayload);

    faults.Arm(PreparationStage.AfterNativePayload);
    Assert.Throws<OutOfMemoryException>(() => faults.Before(PreparationStage.AfterNativePayload));
    faults.Disarm();
    faults.Before(PreparationStage.AfterNativePayload);
  }

  [Fact]
  public void Rearm_replaces_the_previous_stage_and_occurrence_without_changing_other_instances() {
    var faults = new PreparationFaults();
    var other = new PreparationFaults();
    faults.Arm(PreparationStage.NativePayload, 2);
    faults.Before(PreparationStage.NativePayload);
    other.Before(PreparationStage.NativePayload);
    faults.Arm(PreparationStage.TargetAppend, 2);
    faults.Before(PreparationStage.NativePayload);
    faults.Before(PreparationStage.TargetAppend);
    other.Before(PreparationStage.TargetAppend);
    Assert.Throws<OutOfMemoryException>(() => faults.Before(PreparationStage.TargetAppend));

    other.Arm(PreparationStage.SourceRemoval);
    faults.Before(PreparationStage.SourceRemoval);
    Assert.Throws<OutOfMemoryException>(() => other.Before(PreparationStage.SourceRemoval));
    faults.Arm(PreparationStage.TargetAppend);
    Assert.Throws<OutOfMemoryException>(() => faults.Before(PreparationStage.TargetAppend));
    faults.Before(PreparationStage.TargetAppend);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  [InlineData(int.MinValue)]
  public void Invalid_occurrence_is_rejected_without_changing_the_existing_arm(int occurrence) {
    var faults = new PreparationFaults();
    faults.Arm(PreparationStage.Archetype, 2);
    faults.Before(PreparationStage.Archetype);

    Assert.Throws<ArgumentOutOfRangeException>(() => faults.Arm(PreparationStage.Transition, occurrence));
    faults.Before(PreparationStage.Transition);
    Assert.Throws<OutOfMemoryException>(() => faults.Before(PreparationStage.Archetype));
    faults.Before(PreparationStage.Archetype);
  }

  private static void AllocateAndDispose(INativeAllocator allocator, nuint bytes, nuint alignment) {
    using var block = NativeBlock.Allocate(allocator, bytes, alignment);
  }

  private sealed class ObservingAllocator : INativeAllocator {
    internal TrackingNativeAllocator Tracking { get; } = new();

    internal NativeBlock? Owner { get; set; }

    internal bool OwnerWasDisposedBeforeFree { get; private set; }

    public nint Allocate(nuint bytes, nuint alignment)
      => Tracking.Allocate(bytes, alignment);

    public void Free(nint address) {
      OwnerWasDisposedBeforeFree = Owner is { IsDisposed: true };
      Tracking.Free(address);
    }
  }
}
