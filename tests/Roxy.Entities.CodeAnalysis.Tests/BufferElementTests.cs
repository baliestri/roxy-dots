// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Roxy.Entities.CodeAnalysis.CodeFixes;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises the declaration and the registration of buffer elements.</summary>
public sealed class BufferElementTests {
  private const string USINGS = "using Roxy.Entities;\n";
  private const string MODULE = USINGS + "[Module] public partial struct M;\n";

  [Fact]
  public void The_module_registers_buffers_with_what_the_attribute_says() {
    var components = new RuntimeBuilder().AddModule<TestModule>().Build();

    using var world = components.CreateWorld();
    var entity = world.Create();
    world.AddBuffer(entity, [new Waypoint(1), new Waypoint(2), new Waypoint(3)]);
    world.AddBuffer(entity, [new Follower(entity)]);

    // Three waypoints do not fit in the two the attribute asks for, and one follower fits in the default.
    Assert.Equal(1, world.GetStatistics().BufferBlockCount);
    using var read = world.Read();
    Assert.Equal([new Waypoint(1), new Waypoint(2), new Waypoint(3)],
      read.GetBuffer<Waypoint>(entity).AsReadOnlySpan());
    Assert.Equal([new Follower(entity)], read.GetBuffer<Follower>(entity).AsReadOnlySpan());
  }

  [Theory]
  [InlineData("[BufferElement] public struct A : IBufferElement { public int X; }",
    @"builder\.RegisterBuffer<global::A>\(""A"", 0x[0-9A-F]{16}UL\);")]
  [InlineData("[BufferElement(InlineCapacity = 8)] public struct A : IBufferElement { public int X; }",
    @"builder\.RegisterBuffer<global::A>\(""A"", 0x[0-9A-F]{16}UL, inlineCapacity: 8\);")]
  [InlineData("[BufferElement(InlineCapacity = 0)] public struct A : IBufferElement { public int X; }",
    @"builder\.RegisterBuffer<global::A>\(""A"", 0x[0-9A-F]{16}UL, inlineCapacity: 0\);")]
  [InlineData("[BufferElement] public struct A : IBufferElement;",
    @"builder\.RegisterBuffer<global::A>\(""A"", 0x[0-9A-F]{16}UL\);")]
  [InlineData("[BufferElement] public record struct A(Entity Target) : IBufferElement;",
    @"RegisterBuffer<global::A>\([^\n]*\);\n    builder\.MapEntityReferences<global::A>\(EntityReferences0\.Map\);")]
  public async Task Registration_carries_the_hash_the_capacity_and_the_mapper(string element, string expected) {
    var compilation = GeneratorHarness.Compile(MODULE + element);
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));

    var (output, result) = GeneratorHarness.RunGenerator(compilation);

    Assert.Empty(GeneratorHarness.Errors(output));
    Assert.Matches(expected, Assert.Single(result.GeneratedTrees).ToString());
  }

  [Fact]
  public void A_generic_element_is_registered_when_the_module_lists_it() {
    const string SOURCE = USINGS + """
    [Module] [Registers<Slot<int>>] public partial struct M;
    [BufferElement(InlineCapacity = 3)] public struct Slot<T> : IBufferElement where T : unmanaged { public T Data; }
    """;

    var (output, result) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(SOURCE));

    Assert.Empty(GeneratorHarness.Errors(output));
    Assert.Matches(@"RegisterBuffer<global::Slot<int>>\(""Slot<int>"", 0x[0-9A-F]{16}UL, inlineCapacity: 3\);",
      Assert.Single(result.GeneratedTrees).ToString());
  }

  [Theory]
  [InlineData("ROXY0001", "[BufferElement] public struct A { public int X; }")]
  [InlineData("ROXY0001", "[BufferElement] public struct A : IComponent { public int X; }")]
  [InlineData("ROXY0002", "public struct A : IBufferElement { public int X; }")]
  [InlineData("ROXY0003", "[BufferElement][Component] public struct A : IBufferElement { public int X; }")]
  [InlineData("ROXY0003", "[BufferElement][Tag] public struct A : IBufferElement;")]
  [InlineData("ROXY0003", "[BufferElement][Component][Tag] public struct A : IComponent;")]
  [InlineData("ROXY0004", "[BufferElement] public struct A : IBufferElement { public string? Name; }")]
  [InlineData("ROXY0006",
    "public partial class Outer { [BufferElement] private struct A : IBufferElement { public int X; } }")]
  [InlineData("ROXY0007",
    "[BufferElement(InlineCapacity = 4077)] public struct A : IBufferElement { public int X; }")]
  [InlineData("ROXY0007",
    "[BufferElement(InlineCapacity = int.MaxValue)] public struct A : IBufferElement { public decimal X; }")]
  [InlineData("ROXY0007",
    "[BufferElement] public unsafe struct A : IBufferElement { public fixed byte X[16385]; }")]
  [InlineData("ROXY0011", "[BufferElement(InlineCapacity = -1)] public struct A : IBufferElement { public int X; }")]
  [InlineData("ROXY0011", "[BufferElement] public struct A : IBufferElement, IEnableableComponent { public int X; }")]
  [InlineData("ROXY0011", "[Component] public struct A : IBufferElement { public int X; }")]
  [InlineData("ROXY0011", "[Tag] public struct A : IBufferElement;")]
  public async Task An_invalid_element_reports_one_error_and_is_not_registered(string id, string source) {
    var compilation = GeneratorHarness.Compile(MODULE + source);

    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation,
      TestContext.Current.CancellationToken));

    Assert.Equal(id, diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    Assert.Contains("'A'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    Assert.DoesNotContain("RegisterBuffer",
      Assert.Single(GeneratorHarness.RunGenerator(compilation).Result.GeneratedTrees).ToString(),
      StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("[BufferElement(InlineCapacity = 4076)] public struct A : IBufferElement { public int X; }")]
  [InlineData("[BufferElement] public unsafe struct A : IBufferElement { public fixed byte X[16384]; }")]
  public async Task What_the_runtime_accepts_is_not_reported(string source)
    => Assert.Empty(await GeneratorHarness.AnalyzeAsync(GeneratorHarness.Compile(MODULE + source),
      TestContext.Current.CancellationToken));

  [Fact]
  public void The_limits_of_the_analyzer_are_those_of_the_runtime() {
    new RuntimeBuilder().RegisterBuffer<Waypoint>(nameof(Waypoint), inlineCapacity: 4076);
    Assert.Throws<InvalidOperationException>(()
      => new RuntimeBuilder().RegisterBuffer<Waypoint>(nameof(Waypoint), inlineCapacity: 4077));
  }

  [Theory]
  [InlineData("ROXY0001", "[BufferElement] public struct A { public int X; }",
    "[BufferElement] public struct A : IBufferElement { public int X; }")]
  [InlineData("ROXY0002", "public struct A : IBufferElement { public int X; }",
    "[BufferElement]\npublic struct A : IBufferElement { public int X; }")]
  [InlineData("ROXY0002", "public struct A : IBufferElement;", "[BufferElement]\npublic struct A : IBufferElement;")]
  public async Task Fixes_offer_the_marker_and_the_interface_of_a_buffer(string id, string source, string expected) {
    var isInterface = string.Equals(id, "ROXY0001", StringComparison.Ordinal);
    CodeFixProvider provider = isInterface ? new ImplementComponentCodeFix() : new MarkComponentCodeFix();
    var key = isInterface ? "Roxy.ImplementIBufferElement" : "Roxy.MarkBufferElement";
    var token = TestContext.Current.CancellationToken;

    Assert.Null(await CodeFixHarness.ApplyAsync(USINGS + source, id, provider,
      isInterface ? "Roxy.ImplementIComponent" : "Roxy.MarkComponent", token));
    var result = await CodeFixHarness.ApplyAsync(USINGS + source, id, provider, key, token);

    Assert.Equal(USINGS + expected, result);
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(GeneratorHarness.Compile(result!), token));
  }
}
