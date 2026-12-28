// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises buffers and lookups of buffers taken as parameters of Execute: errors and generated text.</summary>
public sealed class BufferParameterTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    [BufferElement] public struct Item : IBufferElement { public int Id; }
    [Tag] public struct Player : IComponent;

    """;

  public static TheoryData<string, string, string> InvalidCases
    => new() {
      // An element is not one value of the entity.
      { "ROXY0129", "", "ref Position p, Item a" },
      { "ROXY0129", "", "ref Position p, in Item a" },
      { "ROXY0129", "", "ref Position p, ref Item a" },
      { "ROXY0129", "", "ref Position p, OptionalRead<Item> a" },
      { "ROXY0129", "", "ref Position p, OptionalWrite<Item> a" },
      { "ROXY0129", "", "ref Position p, ReadLookup<Item> a" },
      { "ROXY0129", "", "ref Position p, WriteLookup<Item> a" },
      { "ROXY0129", "[WithNone<Item>]", "ref Position p, in Item a" },
      { "ROXY0116", "", "ref Position p, in ReadBuffer<Item> a" },
      { "ROXY0116", "", "ref Position p, ref WriteBuffer<Item> a" },
      { "ROXY0116", "", "ref Position p, in ReadBufferLookup<Item> a" },
      { "ROXY0116", "", "ref Position p, ref WriteBufferLookup<Item> a" },
      { "ROXY0105", "", "ReadBuffer<Item> first, ReadBuffer<Item> a" },
      { "ROXY0105", "", "ReadBuffer<Item> first, WriteBuffer<Item> a" },
      { "ROXY0105", "", "ref Position p, ReadBufferLookup<Item> first, ReadBufferLookup<Item> a" },
      { "ROXY0105", "", "ref Position p, WriteBufferLookup<Item> first, WriteBufferLookup<Item> a" },
      { "ROXY0107", "[WithNone<Item>]", "ReadBuffer<Item> a" },
      { "ROXY0107", "[WithNone<Item>]", "WriteBuffer<Item> a" },
      { "ROXY0126", "", "ReadBuffer<Item> items, WriteBufferLookup<Item> a" },
      { "ROXY0126", "", "WriteBufferLookup<Item> a, WriteBuffer<Item> items" },
      { "ROXY0126", "", "WriteBuffer<Item> items, ReadBufferLookup<Item> a" },
      { "ROXY0126", "", "ReadBufferLookup<Item> other, WriteBufferLookup<Item> a" },
      { "ROXY0126", "[WithChanged<Item>]", "ref Position p, WriteBufferLookup<Item> a" },
      { "ROXY0127", "[Parallel]", "ref Position p, WriteBufferLookup<Item> a" }
    };

  [Theory]
  [MemberData(nameof(InvalidCases))]
  public async Task Invalid_parameter_reports_its_error_and_generates_no_runner(string id, string attributes,
    string parameters) {
    var token = TestContext.Current.CancellationToken;
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(attributes, parameters));
    Assert.Empty(GeneratorHarness.Errors(compilation));
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation, token));
    Assert.Equal(id, diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    var text = await diagnostic.Location.SourceTree!.GetTextAsync(token);
    Assert.Equal("a", text.ToString(diagnostic.Location.SourceSpan));
    Assert.Contains("'a'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    Assert.Empty(GeneratorHarness.RunGenerator(compilation).Result.GeneratedTrees);
  }

  [Theory]
  [InlineData("", "ReadBuffer<Item> a")]
  [InlineData("", "WriteBuffer<Item> a")]
  [InlineData("", "ReadBuffer<Item> a, ReadBufferLookup<Item> b")]
  [InlineData("[WithChanged<Item>]", "WriteBuffer<Item> a")]
  [InlineData("[WithChanged<Item>]", "ref Position p, ReadBufferLookup<Item> a")]
  [InlineData("[WithAll<Item>]", "Entity e, WriteBufferLookup<Item> a")]
  [InlineData("[WithNone<Item>]", "ref Position p, WriteBufferLookup<Item> a")]
  [InlineData("[Parallel]", "WriteBuffer<Item> a, ref Position p, ReadLookup<Player> b, CommandBuffer c")]
  [InlineData("[Parallel]", "ref Position p, ReadBufferLookup<Item> a")]
  [InlineData("", "WriteBuffer<Item> a, OptionalRead<Position> p, [Input] in Item item, [Resource] ref Item best")]
  public async Task Valid_parameters_report_nothing_and_generate_a_runner_that_compiles(string attributes,
    string parameters) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(attributes, parameters));
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Single(result.GeneratedTrees);
    Assert.Empty(GeneratorHarness.Errors(output));
  }

  [Theory]
  [InlineData("ReadBuffer<Item> a")]
  [InlineData("WriteBuffer<Item> a")]
  public async Task A_filter_that_repeats_a_buffer_is_redundant(string parameters) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System("[WithAll<Item>]", parameters));
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation,
      TestContext.Current.CancellationToken));
    Assert.Equal("ROXY0112", diagnostic.Id);
    Assert.Single(GeneratorHarness.RunGenerator(compilation).Result.GeneratedTrees);
  }

  [Theory]
  [InlineData("ReadBuffer<Broken> a")]
  [InlineData("WriteBuffer<Broken> a")]
  [InlineData("ReadBufferLookup<Broken> a")]
  [InlineData("WriteBufferLookup<Broken> a")]
  [InlineData("OptionalRead<Broken> a")]
  [InlineData("in Broken a")]
  public async Task Buffer_of_an_invalid_element_reports_only_the_error_of_the_element(string parameters) {
    var compilation = GeneratorHarness.Compile(PREAMBLE +
                                               "[BufferElement(InlineCapacity = -1)] public struct Broken : IBufferElement { public int X; }" +
                                               System("", parameters));
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation,
      TestContext.Current.CancellationToken));
    Assert.Equal("ROXY0011", diagnostic.Id);
    Assert.Empty(GeneratorHarness.RunGenerator(compilation).Result.GeneratedTrees);
  }

  [Theory]
  [InlineData("", "Read")]
  [InlineData("", "Write")]
  [InlineData("[Parallel]", "Read")]
  [InlineData("[Parallel]", "Write")]
  public void Runner_borrows_the_buffers_once_per_chunk_and_declares_their_access(string attributes, string access) {
    var text = Generate(attributes, "in Position p, " + access + "Buffer<Item> a");
    Assert.Contains("." + access + "<global::Item>()", text, StringComparison.Ordinal);
    Assert.Contains("global::Roxy.Entities.QueryBuffers<global::Item> __column1;", text, StringComparison.Ordinal);
    Assert.Contains("uery.Buffers<global::Item>();", text, StringComparison.Ordinal);
    Assert.Contains("__query." + access + "();", text, StringComparison.Ordinal);
    Assert.Contains("access." + access + "<global::Item>();", text, StringComparison.Ordinal);
    AssertTakenBeforeTheRows(text, "var __buffers1 = __chunk." + access + "Buffers(__column1);");
    Assert.Contains("__kernel.Execute(in __span0[__row], __buffers1[__row]);", text, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("", "Read")]
  [InlineData("", "Write")]
  [InlineData("[Parallel]", "Read")]
  public void Runner_takes_each_lookup_once_per_chunk_and_declares_its_access(string attributes, string access) {
    var text = Generate(attributes, "in Position p, " + access + "BufferLookup<Item> a");
    Assert.Contains("." + access + "Lookup<global::Item>()", text, StringComparison.Ordinal);
    Assert.Contains("global::Roxy.Entities.QueryBufferLookup<global::Item> __lookupHandle0;", text,
      StringComparison.Ordinal);
    Assert.Contains("uery.BufferLookup<global::Item>();", text, StringComparison.Ordinal);
    Assert.Contains("__query." + access + "();", text, StringComparison.Ordinal);
    Assert.Contains("access." + access + "<global::Item>();", text, StringComparison.Ordinal);
    AssertTakenBeforeTheRows(text, "var __lookup0 = __chunk." + access + "BufferLookup(__lookupHandle0);");
    Assert.Contains("__kernel.Execute(in __span0[__row], __lookup0);", text, StringComparison.Ordinal);
  }

  private static string Generate(string attributes, string parameters) {
    var (output, result) = GeneratorHarness.RunGenerator(
      GeneratorHarness.Compile(PREAMBLE + System(attributes, parameters)));
    Assert.Empty(GeneratorHarness.Errors(output));
    return Assert.Single(result.GeneratedTrees).ToString();
  }

  private static void AssertTakenBeforeTheRows(string text, string statement) {
    var taken = text.IndexOf(statement, StringComparison.Ordinal);
    Assert.True(taken >= 0, text);
    Assert.True(taken < text.IndexOf("for (var __row", StringComparison.Ordinal), text);
  }

  private static string System(string attributes, string parameters)
    => $"[System] {attributes} public readonly partial struct S : ISystem {{ public void Execute({parameters}) {{ }} }}";
}
