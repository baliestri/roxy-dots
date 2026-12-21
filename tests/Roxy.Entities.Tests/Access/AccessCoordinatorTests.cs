// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;

namespace Roxy.Entities.Tests.Access;

public sealed class AccessCoordinatorTests {
  [Fact]
  public void Old_copy_cannot_release_a_new_acquisition() {
    var coordinator = new AccessCoordinator();
    var first = coordinator.Acquire(AccessKind.Read);
    var copy = first;
    coordinator.Release(first);
    var current = coordinator.Acquire(AccessKind.Read);
    coordinator.Release(copy);

    Assert.Throws<InvalidOperationException>(coordinator.EnsureIdle);
    coordinator.EnsureActive(current, AccessKind.Read);
    coordinator.Release(current);
    coordinator.EnsureIdle();
  }

  [Theory]
  [InlineData(0, 0, true)]
  [InlineData(0, 1, false)]
  [InlineData(0, 2, false)]
  [InlineData(1, 0, false)]
  [InlineData(1, 1, false)]
  [InlineData(1, 2, false)]
  [InlineData(2, 0, false)]
  [InlineData(2, 1, false)]
  [InlineData(2, 2, false)]
  public void Acquisition_matrix_preserves_existing_access_on_rejection(int activeMode, int requestedMode,
    bool compatible) {
    var coordinator = new AccessCoordinator();
    coordinator.EnsureIdle();
    var activeKind = (AccessKind)activeMode;
    var requestedKind = (AccessKind)requestedMode;
    var first = coordinator.Acquire(activeKind);

    if (compatible) {
      var second = coordinator.Acquire(requestedKind);
      Assert.NotEqual(first.Slot, second.Slot);
      coordinator.Release(first);
      coordinator.EnsureActive(second, requestedKind);
      Assert.Throws<InvalidOperationException>(coordinator.EnsureIdle);
      coordinator.Release(second);
    }
    else {
      Assert.Throws<InvalidOperationException>(() => coordinator.Acquire(requestedKind));
      coordinator.EnsureActive(first, activeKind);
      Assert.Throws<InvalidOperationException>(coordinator.EnsureIdle);
      coordinator.Release(first);
    }

    coordinator.EnsureIdle();
    var next = coordinator.Acquire(requestedKind);
    coordinator.EnsureActive(next, requestedKind);
    coordinator.Release(next);
    coordinator.EnsureIdle();
  }

  [Theory]
  [InlineData(0, 0, true)]
  [InlineData(0, 1, false)]
  [InlineData(0, 2, false)]
  [InlineData(1, 0, true)]
  [InlineData(1, 1, true)]
  [InlineData(1, 2, false)]
  [InlineData(2, 0, false)]
  [InlineData(2, 1, false)]
  [InlineData(2, 2, true)]
  public void Active_tokens_authorize_only_their_permissions(int activeMode, int requiredMode, bool authorized) {
    var coordinator = new AccessCoordinator();
    var activeKind = (AccessKind)activeMode;
    var token = coordinator.Acquire(activeKind);
    var requiredKind = (AccessKind)requiredMode;

    if (authorized) {
      coordinator.EnsureActive(token, requiredKind);
    }
    else {
      Assert.Throws<InvalidOperationException>(() => coordinator.EnsureActive(token, requiredKind));
    }

    coordinator.EnsureActive(token, activeKind);
    Assert.Throws<InvalidOperationException>(coordinator.EnsureIdle);
    coordinator.Release(token);
    coordinator.EnsureIdle();
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void Released_tokens_are_invalid_and_repeated_release_is_a_no_op(int mode) {
    var coordinator = new AccessCoordinator();
    var kind = (AccessKind)mode;
    var token = coordinator.Acquire(kind);
    coordinator.Release(token);
    coordinator.Release(token);

    Assert.Throws<InvalidOperationException>(() => coordinator.EnsureActive(token, AccessKind.Read));
    Assert.Throws<InvalidOperationException>(() => coordinator.EnsureActive(token, AccessKind.Write));
    Assert.Throws<InvalidOperationException>(() => coordinator.EnsureActive(token, AccessKind.Structural));
    coordinator.EnsureIdle();
    var next = coordinator.Acquire(kind);
    Assert.Equal(token.Slot, next.Slot);
    Assert.Equal(token.Generation + 1, next.Generation);
    coordinator.Release(token);
    Assert.Throws<InvalidOperationException>(() => coordinator.EnsureActive(token, kind));
    coordinator.EnsureActive(next, kind);
    Assert.Throws<InvalidOperationException>(coordinator.EnsureIdle);
    coordinator.Release(next);
    coordinator.EnsureIdle();
  }

  [Theory]
  [InlineData(0, 0)]
  [InlineData(0, 1)]
  [InlineData(0, 2)]
  [InlineData(1, 0)]
  [InlineData(1, 1)]
  [InlineData(1, 2)]
  [InlineData(2, 0)]
  [InlineData(2, 1)]
  [InlineData(2, 2)]
  public void Recycled_slots_replace_permissions_and_ignore_old_copies(int previousMode, int currentMode) {
    var coordinator = new AccessCoordinator();
    var previousKind = (AccessKind)previousMode;
    var currentKind = (AccessKind)currentMode;
    var previous = coordinator.Acquire(previousKind);
    coordinator.Release(previous);
    var current = coordinator.Acquire(currentKind);

    Assert.Equal(previous.Slot, current.Slot);
    Assert.Equal(previous.Generation + 1, current.Generation);
    coordinator.Release(previous);
    Assert.Throws<InvalidOperationException>(() => coordinator.EnsureActive(previous, previousKind));
    Assert.Throws<InvalidOperationException>(() => coordinator.EnsureActive(previous, currentKind));
    coordinator.EnsureActive(current, currentKind);
    Assert.Throws<InvalidOperationException>(coordinator.EnsureIdle);
    Assert.Throws<InvalidOperationException>(coordinator.MarkDisposed);
    Assert.False(coordinator.IsDisposed);
    if (currentKind != AccessKind.Write) {
      Assert.Throws<InvalidOperationException>(() => coordinator.EnsureActive(current, AccessKind.Write));
    }

    coordinator.Release(current);
    coordinator.EnsureIdle();
  }

  [Fact]
  public void Double_release_cannot_remove_another_reader() {
    var coordinator = new AccessCoordinator();
    var first = coordinator.Acquire(AccessKind.Read);
    var second = coordinator.Acquire(AccessKind.Read);
    coordinator.Release(first);
    coordinator.Release(first);

    coordinator.EnsureActive(second, AccessKind.Read);
    Assert.Throws<InvalidOperationException>(coordinator.EnsureIdle);
    Assert.Throws<InvalidOperationException>(() => coordinator.Acquire(AccessKind.Write));
    Assert.Throws<InvalidOperationException>(() => coordinator.Acquire(AccessKind.Structural));
    coordinator.Release(second);
    coordinator.EnsureIdle();
  }

  [Theory]
  [InlineData(0, 0ul)]
  [InlineData(0, 2ul)]
  [InlineData(1, 1ul)]
  [InlineData(8, 1ul)]
  [InlineData(int.MaxValue, 1ul)]
  [InlineData(-1, 1ul)]
  public void Invalid_tokens_never_change_active_state(int slot, ulong generation) {
    var coordinator = new AccessCoordinator();
    coordinator.Release(default);
    Assert.Throws<InvalidOperationException>(() => coordinator.EnsureActive(default, AccessKind.Read));
    coordinator.EnsureIdle();
    var active = coordinator.Acquire(AccessKind.Write);
    var invalid = new AccessToken(slot, generation);

    coordinator.Release(invalid);
    Assert.Throws<InvalidOperationException>(() => coordinator.EnsureActive(invalid, AccessKind.Read));
    coordinator.EnsureActive(active, AccessKind.Write);
    Assert.Throws<InvalidOperationException>(coordinator.EnsureIdle);
    Assert.Throws<InvalidOperationException>(() => coordinator.Acquire(AccessKind.Read));
    coordinator.Release(active);
    coordinator.Release(invalid);
    coordinator.EnsureIdle();
  }

  [Fact]
  public void Growing_past_eight_readers_preserves_all_tokens_and_reuses_available_slots() {
    var coordinator = new AccessCoordinator();
    var tokens = new AccessToken[33];
    for (var index = 0; index < tokens.Length; index++) {
      tokens[index] = coordinator.Acquire(AccessKind.Read);
      Assert.Equal(index, tokens[index].Slot);
      Assert.Equal(1ul, tokens[index].Generation);
    }

    foreach (var token in tokens) coordinator.EnsureActive(token, AccessKind.Read);

    coordinator.Release(tokens[3]);
    var replacement = coordinator.Acquire(AccessKind.Read);
    Assert.Equal(tokens[3].Slot, replacement.Slot);
    Assert.Equal(2ul, replacement.Generation);
    coordinator.Release(tokens[3]);
    coordinator.EnsureActive(replacement, AccessKind.Read);
    foreach (var token in tokens) coordinator.Release(token);

    Assert.Throws<InvalidOperationException>(coordinator.EnsureIdle);
    coordinator.Release(replacement);
    coordinator.EnsureIdle();
    var writer = coordinator.Acquire(AccessKind.Write);
    coordinator.Release(writer);
    coordinator.EnsureIdle();
  }

  [Fact]
  public void Zero_generation_is_rejected_and_seeds_are_instance_local() {
    Assert.Throws<ArgumentOutOfRangeException>(() => new AccessCoordinator(0));
    var seeded = new AccessCoordinator(42);
    var normal = new AccessCoordinator();
    var seededToken = seeded.Acquire(AccessKind.Read);
    var normalToken = normal.Acquire(AccessKind.Read);

    Assert.Equal(42ul, seededToken.Generation);
    Assert.Equal(1ul, normalToken.Generation);
    seeded.Release(seededToken);
    normal.Release(normalToken);
    var nextSeeded = seeded.Acquire(AccessKind.Read);
    var nextNormal = normal.Acquire(AccessKind.Read);
    Assert.Equal(43ul, nextSeeded.Generation);
    Assert.Equal(2ul, nextNormal.Generation);
    seeded.Release(nextSeeded);
    normal.Release(nextNormal);
    seeded.EnsureIdle();
    normal.EnsureIdle();
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void Final_generation_retires_slots_and_grows_after_reserve_is_exhausted(int mode) {
    var coordinator = new AccessCoordinator(ulong.MaxValue);
    var kind = (AccessKind)mode;
    for (var index = 0; index < 10; index++) {
      var token = coordinator.Acquire(kind);
      Assert.Equal(index, token.Slot);
      Assert.Equal(ulong.MaxValue, token.Generation);
      coordinator.Release(token);
      coordinator.Release(token);
      Assert.Throws<InvalidOperationException>(() => coordinator.EnsureActive(token, kind));
      coordinator.EnsureIdle();
    }
  }

  [Fact]
  public void Penultimate_generation_is_reused_once_then_retired_without_harming_other_readers() {
    var coordinator = new AccessCoordinator(ulong.MaxValue - 1);
    var first = coordinator.Acquire(AccessKind.Read);
    var other = coordinator.Acquire(AccessKind.Read);
    coordinator.Release(first);
    var final = coordinator.Acquire(AccessKind.Read);

    Assert.Equal(first.Slot, final.Slot);
    Assert.Equal(ulong.MaxValue, final.Generation);
    coordinator.Release(first);
    coordinator.EnsureActive(final, AccessKind.Read);
    coordinator.Release(final);
    var next = coordinator.Acquire(AccessKind.Read);
    Assert.NotEqual(first.Slot, next.Slot);
    Assert.NotEqual(other.Slot, next.Slot);
    Assert.Equal(ulong.MaxValue - 1, next.Generation);
    coordinator.Release(final);
    coordinator.EnsureActive(other, AccessKind.Read);
    coordinator.EnsureActive(next, AccessKind.Read);
    coordinator.Release(other);
    Assert.Throws<InvalidOperationException>(coordinator.EnsureIdle);
    coordinator.Release(next);
    coordinator.EnsureIdle();
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void Failed_disposal_preserves_active_access_and_allows_disposal_after_release(int mode) {
    var coordinator = new AccessCoordinator();
    var kind = (AccessKind)mode;
    var token = coordinator.Acquire(kind);

    Assert.Throws<InvalidOperationException>(coordinator.MarkDisposed);
    Assert.False(coordinator.IsDisposed);
    coordinator.EnsureActive(token, kind);
    Assert.Throws<InvalidOperationException>(coordinator.EnsureIdle);
    coordinator.Release(token);
    coordinator.EnsureIdle();
    var next = coordinator.Acquire(AccessKind.Structural);
    coordinator.Release(next);
    coordinator.MarkDisposed();
    Assert.True(coordinator.IsDisposed);
  }

  [Fact]
  public void Disposal_is_idempotent_release_remains_harmless_and_other_operations_reject_disposal() {
    var coordinator = new AccessCoordinator();
    Assert.False(coordinator.IsDisposed);
    var token = coordinator.Acquire(AccessKind.Read);
    coordinator.Release(token);
    coordinator.MarkDisposed();
    coordinator.MarkDisposed();
    coordinator.Release(token);
    coordinator.Release(default);
    coordinator.Release(new AccessToken(int.MaxValue, ulong.MaxValue));

    Assert.True(coordinator.IsDisposed);
    Assert.Throws<ObjectDisposedException>(() => coordinator.Acquire(AccessKind.Read));
    Assert.Throws<ObjectDisposedException>(() => coordinator.Acquire(AccessKind.Write));
    Assert.Throws<ObjectDisposedException>(() => coordinator.Acquire(AccessKind.Structural));
    Assert.Throws<ObjectDisposedException>(() => coordinator.EnsureActive(token, AccessKind.Read));
    Assert.Throws<ObjectDisposedException>(() => coordinator.EnsureActive(default, AccessKind.Write));
    Assert.Throws<ObjectDisposedException>(coordinator.EnsureIdle);
  }

  [Theory]
  [InlineData(-1)]
  [InlineData(3)]
  [InlineData(int.MaxValue)]
  public void Invalid_modes_are_rejected_without_consuming_slots_or_changing_permissions(int mode) {
    var coordinator = new AccessCoordinator();
    var invalidKind = (AccessKind)mode;
    Assert.Throws<ArgumentOutOfRangeException>(() => coordinator.Acquire(invalidKind));
    coordinator.EnsureIdle();
    var token = coordinator.Acquire(AccessKind.Read);
    Assert.Equal(0, token.Slot);
    Assert.Equal(1ul, token.Generation);

    Assert.Throws<ArgumentOutOfRangeException>(() => coordinator.Acquire(invalidKind));
    Assert.Throws<ArgumentOutOfRangeException>(() => coordinator.EnsureActive(token, invalidKind));
    coordinator.EnsureActive(token, AccessKind.Read);
    Assert.Throws<InvalidOperationException>(coordinator.EnsureIdle);
    coordinator.Release(token);
    coordinator.EnsureIdle();
    var writer = coordinator.Acquire(AccessKind.Write);
    coordinator.Release(writer);
    coordinator.MarkDisposed();
    Assert.Throws<ObjectDisposedException>(() => coordinator.Acquire(invalidKind));
  }
}
