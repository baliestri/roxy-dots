// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Identity;

namespace Roxy.Entities.Tests.Identity;

public sealed class EntityTests {
  [Fact]
  public void Entity_has_16_bytes_and_no_managed_references() {
    Assert.Equal(16, Unsafe.SizeOf<Entity>());
    Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<Entity>());
  }

  [Fact]
  public void Constructor_preserves_every_field() {
    var entity = new Entity(ulong.MaxValue, uint.MaxValue, uint.MaxValue);

    Assert.Equal(ulong.MaxValue, entity.WorldId);
    Assert.Equal(uint.MaxValue, entity.Index);
    Assert.Equal(uint.MaxValue, entity.Generation);
  }

  [Theory]
  [InlineData(1UL, 2U, 3U, true)]
  [InlineData(2UL, 2U, 3U, false)]
  [InlineData(1UL, 3U, 3U, false)]
  [InlineData(1UL, 2U, 4U, false)]
  [InlineData(0x100000001UL, 2U, 3U, false)]
  public void Equality_and_operators_consider_every_field(ulong worldId, uint index, uint generation, bool equal) {
    var left = new Entity(1, 2, 3);
    var right = new Entity(worldId, index, generation);

    Assert.Equal(equal, left.Equals(right));
    Assert.Equal(equal, right.Equals(left));
    Assert.Equal(equal, left.Equals((object)right));
    Assert.Equal(equal, left == right);
    Assert.Equal(!equal, left != right);
    Assert.Equal(equal, EqualityComparer<Entity>.Default.Equals(left, right));
  }

  [Fact]
  public void Equal_entities_have_equal_hashes() {
    var entity = new Entity(1, 2, 3);
    var copy = new Entity(1, 2, 3);

    Assert.Equal(entity.GetHashCode(), copy.GetHashCode());
    Assert.Contains(copy, new HashSet<Entity> { entity });
  }

  [Fact]
  public void Default_is_zero_and_distinct_from_a_live_identity() {
    var entity = default(Entity);
    var zero = new Entity(0, 0, 0);

    Assert.Equal(0UL, entity.WorldId);
    Assert.Equal(0U, entity.Index);
    Assert.Equal(0U, entity.Generation);
    Assert.Equal(zero, entity);
    Assert.Equal(zero.GetHashCode(), entity.GetHashCode());
    Assert.NotEqual(entity, new Entity(1, 0, 1));
    Assert.False(entity.Equals(null));
    Assert.False(entity.Equals(new object()));
  }

  [Fact]
  public void Issuer_starts_at_one_and_never_reuses_an_id() {
    var issuer = new WorldIdIssuer();

    Assert.Equal(1UL, issuer.Next());
    Assert.Equal(2UL, issuer.Next());
    Assert.Equal(3UL, issuer.Next());
  }

  [Fact]
  public void Seeded_issuers_are_isolated_from_each_other_and_shared() {
    var first = new WorldIdIssuer(42);
    var second = new WorldIdIssuer(42);

    Assert.Equal(43UL, first.Next());
    Assert.Equal(44UL, first.Next());
    Assert.Equal(43UL, second.Next());
    Assert.Same(WorldIdIssuer.Shared, WorldIdIssuer.Shared);
    Assert.NotSame(WorldIdIssuer.Shared, first);
    Assert.NotSame(WorldIdIssuer.Shared, second);
  }

  [Fact]
  public void Issuer_never_wraps_even_after_repeated_failures() {
    // The ids above it are for the handles that stand for deferred entities.
    var issuer = new WorldIdIssuer(long.MaxValue - 1);

    Assert.Equal((ulong)long.MaxValue, issuer.Next());
    Assert.Throws<InvalidOperationException>(() => issuer.Next());
    Assert.Throws<InvalidOperationException>(() => issuer.Next());
  }

  [Fact]
  public void An_initially_exhausted_issuer_rejects_emission() {
    var issuer = new WorldIdIssuer(long.MaxValue);

    Assert.Throws<InvalidOperationException>(() => issuer.Next());
  }

  [Fact]
  public void Concurrent_emissions_are_unique_and_contiguous() {
    var issuer = new WorldIdIssuer();
    var ids = new ulong[4096];

    Parallel.For(0, ids.Length, index => ids[index] = issuer.Next());
    Array.Sort(ids);

    Assert.Equal(Enumerable.Range(1, ids.Length).Select(index => (ulong)index), ids);
    Assert.Equal((ulong)ids.Length + 1, issuer.Next());
  }
}
