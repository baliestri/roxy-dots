// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Stride.Core.Mathematics;

namespace Roxy.Entities.Stride.Tests;

public sealed class InstanceTransformTests {
  // Every coordinate differs, so any swap changes the result.
  private readonly static Matrix _asymmetric = new() {
    M11 = 1,
    M12 = 2,
    M13 = 3,
    M21 = 4,
    M22 = 5,
    M23 = 6,
    M31 = 7,
    M32 = 8,
    M33 = 10,
    M41 = 11,
    M42 = 12,
    M43 = 13,
    M44 = 1
  };

  [Fact]
  public void Occupies_48_bytes()
    => Assert.Equal(48, Unsafe.SizeOf<InstanceTransform>());

  [Fact]
  public void Fields_follow_the_first_twelve_floats_of_a_matrix() {
    var matrix = _asymmetric;
    var instance = InstanceTransform.FromMatrix(matrix);

    var expected = MemoryMarshal.Cast<Matrix, float>(new ReadOnlySpan<Matrix>(in matrix))[..12];
    var actual = MemoryMarshal.Cast<InstanceTransform, float>(new ReadOnlySpan<InstanceTransform>(in instance));

    Assert.Equal(expected.ToArray(), actual.ToArray());
  }

  [Fact]
  public void Converting_back_returns_the_same_matrix()
    => Assert.Equal(_asymmetric, InstanceTransform.FromMatrix(_asymmetric).ToMatrix());

  [Fact]
  public void Inverse_matches_the_one_of_the_engine() {
    var matrix = _asymmetric;
    Matrix.Invert(ref matrix, out var expected);

    var actual = InstanceTransform.FromMatrix(_asymmetric).InverseOrDefault().ToMatrix();

    for (var index = 0; index < 16; index++) Assert.Equal(expected[index], actual[index], 1e-4f);
  }

  [Fact]
  public void Zero_scale_has_the_default_inverse()
    => Assert.Equal(default, new InstanceTransform { OriginX = 5 }.InverseOrDefault());

  [Fact]
  public void Default_value_has_no_scale()
    => Assert.Equal(new Matrix { M44 = 1 }, default(InstanceTransform).ToMatrix());
}
