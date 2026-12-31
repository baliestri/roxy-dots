// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using Roxy.Entities.Transforms.Tests.Fixtures;

namespace Roxy.Entities.Transforms.Tests;

public sealed class LocalTransformTests {
  [Fact]
  public void Identity_is_the_identity_matrix() {
    Assert.Equal(Vector3.Zero, LocalTransform.Identity.Position);
    Assert.Equal(Quaternion.Identity, LocalTransform.Identity.Rotation);
    Assert.Equal(Vector3.One, LocalTransform.Identity.Scale);
    HierarchyWorld.AssertSameBits(Matrix4x4.Identity, LocalTransform.Identity.ToMatrix());
  }

  [Fact]
  public void The_default_value_has_zero_scale() {
    var matrix = default(LocalTransform).ToMatrix();

    HierarchyWorld.AssertSameBits(new Matrix4x4 { M44 = 1 }, matrix);
  }

  [Fact]
  public void The_matrix_scales_then_rotates_then_translates() {
    var random = new Random(1);
    for (var round = 0; round < 500; round++) {
      var local = Next(random);
      var expected = Matrix4x4.CreateScale(local.Scale) * Matrix4x4.CreateFromQuaternion(local.Rotation) *
                     Matrix4x4.CreateTranslation(local.Position);

      AssertClose(expected, local.ToMatrix());
    }
  }

  [Fact]
  public void The_product_is_the_one_of_the_library() {
    var random = new Random(2);
    for (var round = 0; round < 500; round++) {
      var local = Next(random).ToMatrix();
      var parent = Next(random).ToMatrix() * Next(random).ToMatrix();
      var product = TransformMath.Multiply(in local, in parent);

      AssertClose(local * parent, product);
      Assert.Equal(new Vector4(0, 0, 0, 1), new Vector4(product.M14, product.M24, product.M34, product.M44));
    }
  }

  [Fact]
  public void The_fourth_column_has_no_negative_zero() {
    var local = (LocalTransform.Identity with { Scale = new Vector3(-1) }).ToMatrix();
    var parent = (LocalTransform.Identity with { Scale = new Vector3(-2) }).ToMatrix();

    var product = TransformMath.Multiply(in local, in parent);

    Assert.All([product.M14, product.M24, product.M34],
      static value => Assert.Equal(0, BitConverter.SingleToInt32Bits(value)));
  }

  [Fact]
  public void A_matrix_without_shear_is_split_exactly() {
    var random = new Random(3);
    for (var round = 0; round < 500; round++) {
      var matrix = Next(random).ToMatrix();

      AssertClose(matrix, LocalTransform.FromMatrix(in matrix).ToMatrix());
    }
  }

  [Theory]
  [InlineData(0, 2, 3)]
  [InlineData(2, 0, 3)]
  [InlineData(2, 3, 0)]
  [InlineData(0, 0, 3)]
  [InlineData(0, 3, 0)]
  [InlineData(3, 0, 0)]
  [InlineData(0, 0, 0)]
  [InlineData(0, -2, 3)]
  [InlineData(-1, 1, 1)]
  [InlineData(-1, -2, -3)]
  [InlineData(1e-25f, 1, 1e12f)]
  [InlineData(1e-30f, 1e-30f, 1e-30f)]
  public void Flat_mirrored_and_extreme_scales_are_split_exactly(float x, float y, float z) {
    var random = new Random(4);
    for (var round = 0; round < 50; round++) {
      var matrix = (Next(random) with { Scale = new Vector3(x, y, z), Position = Vector3.One }).ToMatrix();

      var local = LocalTransform.FromMatrix(in matrix);

      Assert.Equal(1, local.Rotation.Length(), 1e-4f);
      AssertRowsClose(matrix, local.ToMatrix());
    }
  }

  [Fact]
  public void Shear_keeps_the_position_and_the_direction_of_the_X_axis() {
    var random = new Random(5);
    for (var round = 0; round < 500; round++) {
      var matrix = Next(random).ToMatrix() * Next(random).ToMatrix();

      var local = LocalTransform.FromMatrix(in matrix);

      Assert.Equal(matrix.Translation, local.Position);
      Assert.Equal(1, local.Rotation.Length(), 1e-4f);
      var expected = Vector3.Normalize(new Vector3(matrix.M11, matrix.M12, matrix.M13));
      var rebuilt = local.ToMatrix();
      var actual = Vector3.Normalize(new Vector3(rebuilt.M11, rebuilt.M12, rebuilt.M13));
      Assert.True(Vector3.Distance(expected, actual) < 1e-3f, $"Expected {expected}, but was {actual}.");
    }
  }

  private static LocalTransform Next(Random random)
    => new() {
      Position = new Vector3(Number(random, -10, 10), Number(random, -10, 10), Number(random, -10, 10)),
      Rotation = Quaternion.Normalize(new Quaternion(Number(random, -1, 1), Number(random, -1, 1),
        Number(random, -1, 1), Number(random, -1, 1))),
      Scale = new Vector3(Number(random, 0.2f, 3), Number(random, 0.2f, 3), Number(random, 0.2f, 3))
    };

  private static float Number(Random random, float minimum, float maximum)
    => minimum + random.NextSingle() * (maximum - minimum);

  private static void AssertClose(Matrix4x4 expected, Matrix4x4 actual) {
    for (var row = 0; row < 4; row++)
      for (var column = 0; column < 4; column++)
        Assert.Equal(expected[row, column], actual[row, column], 1e-3f);
  }

  // Each axis has its own size, so each one has its own tolerance.
  private static void AssertRowsClose(Matrix4x4 expected, Matrix4x4 actual) {
    for (var row = 0; row < 4; row++) {
      var size = Math.Max(Math.Abs(expected[row, 0]), Math.Max(Math.Abs(expected[row, 1]), Math.Abs(expected[row, 2])));
      for (var column = 0; column < 4; column++)
        Assert.Equal(expected[row, column], actual[row, column], size * 1e-4f);
    }
  }
}
