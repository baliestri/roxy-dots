// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Tests.Jobs;

public sealed class JobHandleTests {
  [Fact]
  public void Default_handle_is_completed_and_complete_is_a_no_op() {
    JobHandle handle = default;

    Assert.True(handle.IsCompleted);
    handle.Complete();
    handle.Complete();
    Assert.True(handle.IsCompleted);
  }

  [Fact]
  public void Combine_dependencies_with_default_handles_returns_default() {
    var two = JobHandle.CombineDependencies(default, default);
    var three = JobHandle.CombineDependencies(default, default, default);
    var span = JobHandle.CombineDependencies(ReadOnlySpan<JobHandle>.Empty);

    Assert.Equal(default, two);
    Assert.Equal(default, three);
    Assert.Equal(default, span);
    Assert.True(two.IsCompleted);
  }

  [Fact]
  public void Handle_equality_matches_default_values() {
    JobHandle first = default;
    JobHandle second = default;

    Assert.True(first == second);
    Assert.False(first != second);
    Assert.Equal(first.GetHashCode(), second.GetHashCode());
  }
}
