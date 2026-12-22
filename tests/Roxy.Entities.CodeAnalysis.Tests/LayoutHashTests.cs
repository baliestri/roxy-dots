// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Classification;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises the layout hash snapshots compare: it follows what the bytes mean, not what types are called.</summary>
public sealed class LayoutHashTests {
  [Theory]
  [InlineData("public int X; public float Y;", "{X:int;Y:float;}")]
  [InlineData("public int X { get; set; } public long Y { get; }", "{X:int;Y:long;}")]
  [InlineData("public E A; public enum E : short { One }", "{A:short;}")]
  [InlineData("public Inner A; public struct Inner { public byte B; }", "{A:{B:byte;};}")]
  [InlineData("public unsafe fixed byte A[16]; public unsafe int* P;", "{A:byte[16];P:*;}")]
  [InlineData("public static int Shared; public const int Constant = 1; public bool Flag;", "{Flag:bool;}")]
  public void Describes_instance_fields_in_order_with_their_stored_types(string fields, string expected)
    => Assert.Equal(expected, LayoutHash.Describe(Type("public struct S { " + fields + " }", "S")));

  [Fact]
  public void Record_struct_parameters_are_described_by_their_property_names()
    => Assert.Equal("{Value:int;Scale:float;}",
      LayoutHash.Describe(Type("public record struct S(int Value, float Scale);", "S")));

  [Fact]
  public void Layout_attributes_and_field_offsets_are_part_of_the_description() {
    const string SOURCE = """
      using System.Runtime.InteropServices;
      [StructLayout(LayoutKind.Explicit, Size = 8)]
      public struct U { [FieldOffset(0)] public int A; [FieldOffset(4)] public float B; }
      """;
    Assert.Equal("layout(2,Size=8){A:int@0;B:float@4;}", LayoutHash.Describe(Type(SOURCE, "U")));
  }

  [Theory]
  // Each change keeps the size of the struct, so only the hash can tell the layouts apart.
  [InlineData("public int Y; public int X;")]
  [InlineData("public int X; public int Z;")]
  [InlineData("public int X; public float Y;")]
  [InlineData("public int X; public uint Y;")]
  public void A_change_that_keeps_the_size_changes_the_hash(string changed)
    => Assert.NotEqual(Hash("public struct S { public int X; public int Y; }"),
      Hash("public struct S { " + changed + " }"));

  [Theory]
  [InlineData("public struct S { public Inner A; } public struct Inner { public int V; }",
    "public struct S { public Renamed A; } public struct Renamed { public int V; }")]
  [InlineData("public struct S { public E A; } public enum E { One }",
    "public struct S { public Other A; } public enum Other { Q, R }")]
  [InlineData("public struct S { public Inner A; } public struct Inner { public int V; }",
    "namespace Moved { public struct S { public Inner A; } public struct Inner { public int V; } }")]
  public void Renaming_or_moving_types_keeps_the_hash(string original, string changed) {
    var compilation = GeneratorHarness.Compile(changed);
    var type = compilation.GetTypeByMetadataName("S") ?? compilation.GetTypeByMetadataName("Moved.S")!;
    Assert.Equal(Hash(original), LayoutHash.Of(type));
  }

  [Fact]
  public void Closed_generics_are_hashed_with_their_type_arguments() {
    var compilation = GeneratorHarness.Compile(
      "public struct G<T> where T : unmanaged { public T A; } public struct H { public G<int> I; public G<float> F; }");
    var holder = compilation.GetTypeByMetadataName("H")!;
    var asInt = ((IFieldSymbol)holder.GetMembers("I").Single()).Type;
    var asFloat = ((IFieldSymbol)holder.GetMembers("F").Single()).Type;
    Assert.Equal("{A:int;}", LayoutHash.Describe(asInt));
    Assert.NotEqual(LayoutHash.Of(asInt), LayoutHash.Of(asFloat));
  }

  [Fact]
  public void The_hash_is_never_zero_and_is_stable() {
    var hash = Hash("public struct S { public int X; public int Y; }");
    Assert.NotEqual(0UL, hash);
    // Pinned: a change here breaks every snapshot written by an earlier build of the generator.
    Assert.Equal(0x572AC0C8852F0D72UL, hash);
  }

  private static ulong Hash(string source)
    => LayoutHash.Of(Type(source, "S"));

  private static INamedTypeSymbol Type(string source, string metadataName)
    => GeneratorHarness.Compile(source).GetTypeByMetadataName(metadataName)!;
}
