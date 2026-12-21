// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Roxy.Entities.Access;

namespace Roxy.Entities.Tests.Access;

public sealed class ComponentAccessTests {
  [Fact]
  public void Get_returns_real_references_and_set_replaces_existing_values() {
    using var world = CreateRuntime().CreateWorld();
    var first = world.Create();
    var second = world.Create();
    world.Add(first, new Position(new Vector3(1, 2, 3)));
    world.Add(first, new Health(10));
    world.Add(second, new Health(20));
    var location = world.RequireLocation(first);
    using (var write = world.Write()) {
      ref var position = ref write.Get<Position>(first);
      position.Value = new Vector3(4, 5, 6);
      Assert.Equal(position.Value, write.Get<Position>(first).Value);
      Assert.True(Unsafe.AreSame(ref position, ref write.Get<Position>(first)));
      ref var health = ref write.Get<Health>(first);
      write.Set(first, new Health(99));
      Assert.Equal(99, health.Value);
      write.Set(second, in health);
      Assert.Equal(99, write.Get<Health>(second).Value);
      write.Set(first, in health);
      Assert.True(write.Has<Health>(first));
      Assert.False(write.Has<Velocity>(first));
    }

    using (var read = world.Read()) {
      ref readonly var position = ref read.Get<Position>(first);
      ref readonly var again = ref read.Get<Position>(first);
      Assert.True(Unsafe.AreSame(in position, in again));
      Assert.Equal(new Vector3(4, 5, 6), position.Value);
      Assert.Equal(99, read.Get<Health>(first).Value);
      Assert.Equal(99, read.Get<Health>(second).Value);
    }

    Assert.Equal(location, world.RequireLocation(first));
    world.ValidateInvariants();
  }

  [Fact]
  public void Missing_components_tags_and_unregistered_generic_types_are_strict() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add<Player>(entity);
    var before = world.GetStatistics();
    using (var read = world.Read()) {
      Assert.True(read.Has<Player>(entity));
      Assert.False(read.Has<Health>(entity));
      AssertReadFailure<Health, InvalidOperationException>(read, entity, false);
      AssertReadFailure<Player, InvalidOperationException>(read, entity, false);
      AssertReadFailure<Value<int>, InvalidOperationException>(read, entity, false);
      AssertReadFailure<Value<int>, InvalidOperationException>(read, entity, true);
    }

    using (var write = world.Write()) {
      Assert.True(write.Has<Player>(entity));
      Assert.False(write.Has<Health>(entity));
      AssertWriteFailure<Health, InvalidOperationException>(write, entity, Operation.Get);
      AssertWriteFailure<Health, InvalidOperationException>(write, entity, Operation.Set);
      AssertWriteFailure<Player, InvalidOperationException>(write, entity, Operation.Get);
      AssertWriteFailure<Player, InvalidOperationException>(write, entity, Operation.Set);
      foreach (var operation in new[] { Operation.Get, Operation.Has, Operation.Set })
        AssertWriteFailure<Value<int>, InvalidOperationException>(write, entity, operation);
      Assert.False(write.Has<Health>(entity));
    }

    Assert.Equal(before, world.GetStatistics());
    world.ValidateInvariants();
  }

  [Fact]
  public void Default_scopes_reject_every_access_and_dispose_is_harmless() {
    ReadScope read = default;
    WriteScope write = default;
    AssertReadUnavailable<InvalidOperationException>(read, default);
    AssertWriteUnavailable<InvalidOperationException>(write, default);
    read.Dispose();
    write.Dispose();
  }

  [Fact]
  public void Disposed_read_and_stale_copy_cannot_borrow_or_release_a_new_acquisition() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add<Position>(entity);
    using var original = world.Read();
    var copy = original;
    original.Dispose();
    AssertReadUnavailable<InvalidOperationException>(original, entity);
    using var current = world.Read();
    AssertReadUnavailable<InvalidOperationException>(copy, entity);
    copy.Dispose();
    Assert.True(current.Has<Position>(entity));
    Assert.Equal(Vector3.Zero, current.Get<Position>(entity).Value);
    Assert.Throws<InvalidOperationException>(() => world.Add<Player>(entity));
    current.Dispose();
    world.Add<Player>(entity);
    world.ValidateInvariants();
  }

  [Fact]
  public void Disposed_write_and_stale_copy_cannot_borrow_set_or_release_a_new_acquisition() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add<Position>(entity);
    using var original = world.Write();
    var copy = original;
    copy.Dispose();
    AssertWriteUnavailable<InvalidOperationException>(original, entity);
    using var current = world.Write();
    AssertWriteUnavailable<InvalidOperationException>(copy, entity);
    original.Dispose();
    copy.Dispose();
    current.Set(entity, new Position(new Vector3(77)));
    Assert.True(current.Has<Position>(entity));
    Assert.Equal(new Vector3(77), current.Get<Position>(entity).Value);
    Assert.Throws<InvalidOperationException>(() => world.Remove<Position>(entity));
    current.Dispose();
    using var read = world.Read();
    Assert.Equal(new Vector3(77), read.Get<Position>(entity).Value);
  }

  [Fact]
  public void Identity_is_checked_before_registration_for_read_and_write() {
    using var world = CreateRuntime().CreateWorld();
    using var other = CreateRuntime().CreateWorld();
    var stale = world.Create();
    world.Destroy(stale);
    var entity = world.Create();
    var foreign = other.Create();
    using (var read = world.Read()) {
      AssertReadUnavailable<InvalidOperationException>(read, default);
      AssertReadUnavailable<InvalidOperationException>(read, stale);
      AssertReadUnavailable<ArgumentException>(read, foreign);
      AssertReadFailure<Value<int>, ArgumentException>(read, foreign, false);
      AssertReadFailure<Value<int>, ArgumentException>(read, foreign, true);
      Assert.False(read.Has<Position>(entity));
    }

    using (var write = world.Write()) {
      AssertWriteUnavailable<InvalidOperationException>(write, default);
      AssertWriteUnavailable<InvalidOperationException>(write, stale);
      AssertWriteUnavailable<ArgumentException>(write, foreign);
      foreach (var operation in new[] { Operation.Get, Operation.Has, Operation.Set })
        AssertWriteFailure<Value<int>, ArgumentException>(write, foreign, operation);
      Assert.False(write.Has<Position>(entity));
    }

    world.ValidateInvariants();
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "The World is explicitly disposed before testing access guards; using cleans it up if earlier setup fails.")]
  public void Disposed_world_is_rejected_before_token_entity_and_registration() {
    using var world = CreateRuntime().CreateWorld();
    using var read = world.Read();
    read.Dispose();
    using var write = world.Write();
    write.Dispose();
    world.Dispose();
    AssertReadUnavailable<ObjectDisposedException>(read, default);
    AssertWriteUnavailable<ObjectDisposedException>(write, default);
    AssertReadFailure<Value<int>, ObjectDisposedException>(read, default, false);
    AssertReadFailure<Value<int>, ObjectDisposedException>(read, default, true);
    foreach (var operation in new[] { Operation.Get, Operation.Has, Operation.Set })
      AssertWriteFailure<Value<int>, ObjectDisposedException>(write, default, operation);
  }

  [Fact]
  public void Internal_boundary_requires_active_token_and_write_permission() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(17));
    // Create and Add consumed the first two generations of slot zero; Read will acquire the third.
    var token = new AccessToken(0, 3);
    Assert.Throws<InvalidOperationException>(() => world.GetRead<Health>(token, entity));
    Assert.Throws<InvalidOperationException>(() => world.GetWrite<Health>(token, entity));
    Assert.Throws<InvalidOperationException>(() => world.Has<Health>(token, entity));
    using var read = world.Read();
    Assert.Equal(17, world.GetRead<Health>(token, entity).Value);
    Assert.True(world.Has<Health>(token, entity));
    Assert.Throws<InvalidOperationException>(() => world.GetWrite<Health>(token, entity));
    read.Dispose();
    Assert.Throws<InvalidOperationException>(() => world.GetRead<Health>(token, entity));
  }

  private static void AssertReadUnavailable<TException>(ReadScope scope, Entity entity) where TException : Exception {
    AssertReadFailure<Position, TException>(scope, entity, false);
    AssertReadFailure<Position, TException>(scope, entity, true);
  }

  private static void AssertWriteUnavailable<TException>(WriteScope scope, Entity entity) where TException : Exception {
    foreach (var operation in new[] { Operation.Get, Operation.Has, Operation.Set })
      AssertWriteFailure<Position, TException>(scope, entity, operation);
  }

  private static void AssertReadFailure<T, TException>(ReadScope scope, Entity entity, bool has)
    where T : unmanaged, IComponent where TException : Exception {
    var rejected = false;
    try {
      if (has) {
        scope.Has<T>(entity);
      }
      else {
        scope.Get<T>(entity);
      }
    }
    catch (Exception exception) {
      Assert.IsType<TException>(exception);
      rejected = true;
    }

    Assert.True(rejected);
  }

  private static void AssertWriteFailure<T, TException>(WriteScope scope, Entity entity, Operation operation)
    where T : unmanaged, IComponent where TException : Exception {
    var rejected = false;
    try {
      switch (operation) {
        case Operation.Get:
        {
          scope.Get<T>(entity);
          break;
        }
        case Operation.Has:
        {
          scope.Has<T>(entity);
          break;
        }
        case Operation.Set: scope.Set(entity, default(T)); break;
        default: throw new ArgumentOutOfRangeException(nameof(operation));
      }
    }
    catch (Exception exception) {
      Assert.IsType<TException>(exception);
      rejected = true;
    }

    Assert.True(rejected);
  }

  private enum Operation {
    Get,
    Has,
    Set
  }
}
