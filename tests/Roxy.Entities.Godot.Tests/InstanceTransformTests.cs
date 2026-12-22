// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;

namespace Roxy.Entities.Godot.Tests;

public sealed class InstanceTransformTests {
  // Every coordinate differs, so any swap changes the result.
  private readonly static Transform3D _asymmetric = new(
    new Basis(new Vector3(1, 2, 3), new Vector3(4, 5, 6), new Vector3(7, 8, 9)), new Vector3(10, 11, 12));

  [Fact]
  public void Occupies_the_48_bytes_of_one_instance()
    => Assert.Equal(48, Unsafe.SizeOf<InstanceTransform>());

  [Fact]
  public void Fields_follow_the_order_of_the_engine_buffer() {
    var instance = InstanceTransform.FromTransform(_asymmetric);

    var floats = MemoryMarshal.Cast<InstanceTransform, float>(new ReadOnlySpan<InstanceTransform>(in instance));

    Assert.Equal([1f, 4f, 7f, 10f, 2f, 5f, 8f, 11f, 3f, 6f, 9f, 12f], floats.ToArray());
  }

  [Fact]
  public void Converting_back_returns_the_same_transform()
    => Assert.Equal(_asymmetric, InstanceTransform.FromTransform(_asymmetric).ToTransform());

  [Fact]
  public void Default_value_has_no_scale()
    => Assert.Equal(new Transform3D(new Basis(Vector3.Zero, Vector3.Zero, Vector3.Zero), Vector3.Zero),
      default(InstanceTransform).ToTransform());
}
