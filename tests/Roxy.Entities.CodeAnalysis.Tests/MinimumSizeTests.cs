// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Classification;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises the lower bound the size rules rely on: it may undercount, never overcount.</summary>
public sealed class MinimumSizeTests {
  [Theory]
  [InlineData("public byte A;", 1)]
  [InlineData("public bool A; public char B;", 3)]
  [InlineData("public int A; public long B; public double C; public float D;", 24)]
  [InlineData("public decimal A;", 16)]
  [InlineData("public E A; public enum E : short { X }", 2)]
  [InlineData(
    "public Inner A; public struct Inner { public int X; public Deep D; } public struct Deep { public long Y; }",
    12)]
  [InlineData("public unsafe fixed byte A[100]; public unsafe fixed int B[4];", 116)]
  [InlineData("public int A { get; set; } public long B { get; }", 12)]
  [InlineData("public static int Shared; public const int Constant = 1;", 0)]
  // Unknown sizes count as zero, so the result stays a lower bound.
  [InlineData("public nint A; public nuint B; public unsafe int* C; public int D;", 4)]
  [InlineData("public string? A; public object? B; public int[]? C; public byte D;", 1)]
  public void Lower_bound_adds_known_field_sizes_without_padding(string fields, long expected)
    => Assert.Equal(expected, MinimumSize.Of(Type("public struct S { " + fields + " }", "S")));

  [Fact]
  public void Type_parameters_count_as_zero_and_closed_generics_are_measured() {
    var compilation = GeneratorHarness.Compile(
      "public struct G<T> where T : unmanaged { public T A; public int B; } public struct H { public G<long> F; }");
    Assert.Equal(4, MinimumSize.Of(compilation.GetTypeByMetadataName("G`1")!));
    var closed = ((IFieldSymbol)compilation.GetTypeByMetadataName("H")!.GetMembers("F").Single()).Type;
    Assert.Equal(12, MinimumSize.Of(closed));
  }

  [Fact]
  public void Explicit_layout_uses_the_largest_known_end_offset() {
    const string SOURCE = """
      using System.Runtime.InteropServices;
      [StructLayout(LayoutKind.Explicit)]
      public struct U {
        [FieldOffset(0)] public int A;
        [FieldOffset(0)] public long B;
        [FieldOffset(100)] public byte C;
      }
      """;
    Assert.Equal(101, MinimumSize.Of(Type(SOURCE, "U")));
  }

  [Fact]
  public void Referenced_struct_counts_only_its_largest_field_because_its_layout_is_not_visible() {
    // A referenced type may overlap its fields, so adding them could overcount.
    const string SOURCE =
      "public struct S { public System.Numerics.Matrix4x4 A; public System.Guid B; public byte C; }";
    var size = MinimumSize.Of(Type(SOURCE, "S"));
    Assert.InRange(size, 6, 64 + 16 + 1);
  }

  [Fact]
  public void Huge_types_do_not_overflow() {
    const string SOURCE =
      "public unsafe struct Big { public fixed long A[int.MaxValue / 8]; public fixed long B[int.MaxValue / 8]; }";
    Assert.True(MinimumSize.Of(Type(SOURCE, "Big")) > int.MaxValue);
  }

  [Fact]
  public void Recursive_type_terminates() {
    var size = MinimumSize.Of(Type("public struct R { public R Self; public int X; }", "R"));
    Assert.True(size >= 4);
  }

  private static INamedTypeSymbol Type(string source, string metadataName)
    => GeneratorHarness.Compile(source).GetTypeByMetadataName(metadataName)!;
}
