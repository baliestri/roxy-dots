// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Generated modules map the handles inside their types, or say which one they cannot reach.</summary>
public sealed class EntityReferenceTests {
  // Holder is the component under test: each case declares how it stores the handle it is created with.
  private const string PROGRAM = """
    using System;
    using System.Buffers;
    using System.Runtime.CompilerServices;
    using System.Runtime.InteropServices;
    using Roxy.Entities;
    using Roxy.Entities.Serialization;

    #pragma warning disable CS0612 // Holders of obsolete fields read them through an obsolete property.
    [Module] public partial struct GameModule;

    public static class Program
    {
      public static string Run()
      {
        var runtime = new RuntimeBuilder().AddModule<GameModule>().Build();
        using var source = runtime.CreateWorld();
        var leader = source.Create();
        source.Add(source.Create(), new Holder(leader));
        var buffer = new ArrayBufferWriter<byte>();
        WorldSnapshot.Write(source, buffer);
        using var target = runtime.CreateWorld();
        WorldSnapshot.Read(target, buffer.WrittenSpan);
        using var read = target.Query().Read<Holder>().Prepare().Read();
        foreach (var chunk in read)
        {
          var handle = chunk.Read<Holder>()[0].Handle;
          return target.Exists(handle) && handle.Index == leader.Index ? "mapped" : "not mapped";
        }

        return "missing";
      }
    }

    """;

  // The holder refers to an entity whose creation was recorded in the same buffer.
  private const string DEFERRED_PROGRAM = """
    using System;
    using System.Runtime.CompilerServices;
    using System.Runtime.InteropServices;
    using Roxy.Entities;

    #pragma warning disable CS0612 // Holders of obsolete fields read them through an obsolete property.
    [Module] public partial struct GameModule;

    public static class Program
    {
      public static string Run()
      {
        using var world = new RuntimeBuilder().AddModule<GameModule>().Build().CreateWorld();
        using var commands = world.CreateCommandBuffer();
        commands.Create();
        var leader = commands.Create();
        var follower = commands.Create();
        try
        {
          commands.Add(follower, new Holder(commands.Reference(leader)));
        }
        catch (InvalidOperationException exception)
        {
          return exception.Message;
        }

        commands.Playback();
        using var read = world.Read();
        return read.Get<Holder>(commands.Resolve(follower)).Handle == commands.Resolve(leader) ? "mapped" : "not mapped";
      }
    }

    """;

  public static TheoryData<string> ReachableHolders
    => new() {
      "[Component] public struct Holder(Entity e) : IComponent { public Entity Handle = e; }",
      "[Component] public struct Holder(Entity e) : IComponent { private Entity _e = e; public Entity Handle => _e; }",
      "[Component] public struct Holder(Entity e) : IComponent { public readonly Entity Handle = e; }",
      "[Component] public struct Holder(Entity e) : IComponent { private readonly Entity _e = e; public Entity Handle => _e; }",
      "[Component] public struct Holder(Entity e) : IComponent { public Entity Handle { get; } = e; }",
      "[Component] public struct Holder(Entity e) : IComponent { public Entity Handle => e; }",
      "[Component] public struct Holder(Entity e) : IComponent { public Inner I = new(e); public Entity Handle => I.E; } "
      + "public readonly record struct Inner(Entity E);",
      "[Component] public struct Holder(Entity e) : IComponent { public Entity @ref = e; public Entity Handle => @ref; }",
      "[Component] public struct Holder(Entity e) : IComponent { [Obsolete] public Entity Old = e; "
      + "\n#pragma warning disable CS0612\n public Entity Handle => Old; }",
      "[Component] public struct Holder(Entity e) : IComponent { private Inner _i = new(e); public Entity Handle => _i.Get(); } "
      + "internal struct Inner(Entity e) { private Entity _e = e; public Entity Get() => _e; }",
      "[Component] public struct Holder(Entity e) : IComponent { private Entity? _e = e; public Entity Handle => _e!.Value; }",
      "[Component] public struct Holder(Entity e) : IComponent { public (int, Entity) Pair = (1, e); public Entity Handle => Pair.Item2; }",
      "[Component] public struct Holder : IComponent { private Slots _s; public Holder(Entity e) { _s[2] = e; } public Entity Handle => _s[2]; } "
      + "[InlineArray(3)] public struct Slots { private Entity _e; }",
      "[Component] public struct Holder : IComponent { public Slots S; public Holder(Entity e) { S[1] = new Pair { B = e }; } public Entity Handle => S[1].B; } "
      + "public struct Pair { public int A; public Entity B; } [InlineArray(2)] public struct Slots { private Pair _e; }",
      "[Component] public struct Holder(Entity e) : IComponent { public Box<Entity> B = new(e); public Entity Handle => B.Data; } "
      + "public readonly record struct Box<T>(T Data) where T : unmanaged;",
      "[Component] public struct Holder(Entity e) : IComponent { public Box<Pair> B = new(new Pair { E = e }); public Entity Handle => B.Data.E; } "
      + "public struct Pair { public int A; public Entity E; } public struct Box<T>(T data) where T : unmanaged { public T Data { get; set; } = data; }",
      "[Component] public struct Holder(Entity e) : IComponent { public Box<int> B = new(e); public Entity Handle => B.Get(); } "
      + "public struct Box<T>(Entity e) where T : unmanaged { private Entity _e = e; public T Data = default; public Entity Get() => _e; }",
      "[Component] public struct Holder(Entity e) : IComponent { [Obsolete(\"x\", true)] public Entity Old = e; [Obsolete] public Entity Handle => Old; }",
      "[Component] public struct Holder(Entity e) : IComponent { [Obsolete(\"x\", true)] public readonly Entity Old = e; [Obsolete] public Entity Handle => Old; }",
      "[Component] public struct Holder(Entity e) : IComponent { public Inner I = new(e); public Entity Handle => I.Get(); } "
      + "public struct Inner(Entity e) { [Obsolete(\"x\", true)] public Entity Old = e; [Obsolete] public Entity Get() => Old; }",
      "[Component] public struct Holder(Entity e) : IComponent { public Box<int> B = new(e); public Entity Handle => B.Get(); } "
      + "public struct Box<T>(Entity e) where T : unmanaged { [Obsolete(\"x\", true)] public Entity Old = e; public T Data = default; [Obsolete] public Entity Get() => Old; }",
      "[Component] public struct Holder(Entity e) : IComponent { public Box<Entity> B = new(e); public Entity Handle => B.Get(); } "
      + "public struct Box<T>(T e) where T : unmanaged { [Obsolete(\"x\", true)] public T Old = e; [Obsolete] public T Get() => Old; }",
      "[Component] public struct Holder(Entity e) : IComponent { public Box<Entity> B = new(e); public Entity Handle => B.Get(); } "
      + "public struct Box<T>(T e) where T : unmanaged { [Obsolete(\"x\", true)] public T Old { get; set; } = e; [Obsolete] public T Get() => Old; }",
      "[Component] public struct Holder(Entity e) : IComponent { [Obsolete(\"x\", true)] public Inner I = new(e); [Obsolete] public Entity Handle => I.E; } "
      + "[Obsolete(\"x\", true)] public struct Inner(Entity e) { public Entity E = e; }",
      "[Component] public struct Holder(Entity e) : IComponent { [Obsolete(\"x\", true)] private Inner I = new(e); [Obsolete] public Entity Handle => I.E; } "
      + "[Obsolete(\"x\", true)] public struct Inner(Entity e) { public Entity E = e; }",
      "[Component] public struct Holder(Entity e) : IComponent { [Obsolete(\"x\", true)] public Entity? Old = e; [Obsolete] public Entity Handle => Old!.Value; }",
      "[Component] [StructLayout(LayoutKind.Explicit)] public struct Holder(Entity e) : IComponent { [FieldOffset(0)] public int Kind = 1; [FieldOffset(8)] public Entity Handle = e; }"
    };

  public static TheoryData<string, string> UnreachableHolders
    => new() {
      {
        "[Component] public struct Holder : IComponent { private Box<Entity> _b; } "
        + "public struct Box<T> where T : unmanaged { private T _data; }",
        "Holder._b._data"
      }, {
        "[Component] public struct Holder : IComponent { public Box<Entity> B; } "
        + "public struct Box<T> where T : unmanaged { public T Data { get; } }",
        "Holder.B.Data"
      }, {
        "[Component] public struct Holder : IComponent { private Inner _i; private struct Inner { public Entity E; } }",
        "Holder._i"
      }, {
        "[Component] [StructLayout(LayoutKind.Explicit)] public struct Holder : IComponent "
        + "{ [FieldOffset(0)] public Entity E; [FieldOffset(8)] public int Raw; }",
        "Holder.E"
      }, {
        "[Component] [StructLayout(LayoutKind.Explicit)] public struct Holder : IComponent "
        + "{ [FieldOffset(0)] public nint Raw; [FieldOffset(4)] public Entity E; }",
        "Holder.E"
      }
    };

  [Theory]
  [MemberData(nameof(ReachableHolders))]
  public async Task Restored_component_names_the_target_and_reports_nothing(string holder) {
    var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp12);
    var compilation = GeneratorHarness.Compile(parseOptions, PROGRAM + holder);

    var (output, _) = GeneratorHarness.RunGenerator(compilation, parseOptions);

    Assert.Empty(output.GetDiagnostics(TestContext.Current.CancellationToken)
      .Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
    Assert.Equal("mapped", Run(output));
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
  }

  [Theory]
  [MemberData(nameof(ReachableHolders))]
  public void Recorded_component_names_the_entity_that_playback_created(string holder) {
    var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp12);
    var (output, _) =
      GeneratorHarness.RunGenerator(GeneratorHarness.Compile(parseOptions, DEFERRED_PROGRAM + holder), parseOptions);

    Assert.Empty(GeneratorHarness.Errors(output));
    Assert.Equal("mapped", Run(output));
  }

  [Fact]
  public void Reference_out_of_reach_is_refused_when_it_is_recorded() {
    var (output, _) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(DEFERRED_PROGRAM +
                                                                             "[Component] public struct Holder(Entity e) : IComponent { private Inner _i = new() { E = e }; "
                                                                             + "public Entity Handle => _i.E; private struct Inner { public Entity E; } }"));

    Assert.Empty(GeneratorHarness.Errors(output));
    Assert.StartsWith("'Holder' holds a reference", Run(output), StringComparison.Ordinal);
  }

  [Theory]
  [MemberData(nameof(UnreachableHolders))]
  public async Task Handle_out_of_reach_is_reported_and_the_module_still_compiles(string holder, string path) {
    var compilation = GeneratorHarness.Compile(
      "using System.Runtime.InteropServices; using Roxy.Entities; [Module] public partial struct M; " + holder);

    var (output, _) = GeneratorHarness.RunGenerator(compilation);

    Assert.Empty(GeneratorHarness.Errors(output));
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation,
      TestContext.Current.CancellationToken));
    Assert.Equal("ROXY0008", diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
    var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
    Assert.Contains("'" + path + "'", message, StringComparison.Ordinal);
    Assert.Contains("CommandBuffer.Reference", message, StringComparison.Ordinal);
  }

  [Fact]
  public async Task Handle_out_of_reach_is_not_reported_without_a_module() {
    const string SOURCE = "using Roxy.Entities; [Component] public struct Holder : IComponent "
                          + "{ private Inner _i; private struct Inner { public Entity E; } }";
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(GeneratorHarness.Compile(SOURCE),
      TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task Listed_types_are_reported_on_the_attribute_that_lists_them() {
    const string SOURCE = """
      using Roxy.Entities;
      [Module]
      [Registers<Box<Entity>>]
      [RegistersResource<Leader>("leader")]
      public partial struct M;
      [Component] public struct Box<T> : IComponent where T : unmanaged { private T _data; }
      public struct Leader { private Inner _i; private struct Inner { public Entity E; } }
      """;
    var token = TestContext.Current.CancellationToken;
    var diagnostics = await GeneratorHarness.AnalyzeAsync(GeneratorHarness.Compile(SOURCE), token);
    var texts = new List<string>();
    foreach (var diagnostic in diagnostics) {
      Assert.Equal("ROXY0008", diagnostic.Id);
      texts.Add((await diagnostic.Location.SourceTree!.GetTextAsync(token)).ToString(diagnostic.Location.SourceSpan));
    }

    Assert.Equal(["Registers<Box<Entity>>", "RegistersResource<Leader>(\"leader\")"],
      texts.Order(StringComparer.Ordinal),
      StringComparer.Ordinal);
  }

  [Fact]
  public void Fields_of_a_referenced_assembly_are_mapped() {
    var library = GeneratorHarness.Compile("""
      using Roxy.Entities;
      public struct Outside(Entity e) { private Entity _e = e; internal Entity Second = e; public Entity Get() => _e == Second ? _e : default; }
      """).WithAssemblyName("Library");
    using var image = new MemoryStream();
    Assert.True(library.Emit(image, cancellationToken: TestContext.Current.CancellationToken).Success);
    var compilation = GeneratorHarness.Compile(PROGRAM +
                                               "[Component] public struct Holder(Entity e) : IComponent { public Outside O = new(e); public Entity Handle => O.Get(); }")
      .AddReferences(MetadataReference.CreateFromImage(image.ToArray()));

    var (output, _) = GeneratorHarness.RunGenerator(compilation);

    Assert.Empty(GeneratorHarness.Errors(output));
    Assert.Equal("mapped", Run(output, image.ToArray()));
  }

  [Fact]
  public void Listed_resources_are_registered_with_their_name_hash_and_mapper() {
    const string SOURCE = """
      namespace Game;
      [Roxy.Entities.Module]
      [Roxy.Entities.RegistersResource<Leader>("the \"leader\"")]
      [Roxy.Entities.RegistersResource<int>("count")]
      public partial struct GameModule;
      public struct Leader { public Roxy.Entities.Entity Handle; }
      """;
    var (output, result) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(SOURCE));
    Assert.Empty(GeneratorHarness.Errors(output));
    var text = Assert.Single(result.GeneratedTrees).ToString();
    Assert.Contains("RegisterResource<global::Game.Leader>(\"the \\\"leader\\\"\", 0x", text, StringComparison.Ordinal);
    Assert.Contains("MapEntityReferences<global::Game.Leader>(EntityReferences0.Map);", text, StringComparison.Ordinal);
    Assert.Contains("RegisterResource<int>(\"count\", 0x", text, StringComparison.Ordinal);
    Assert.DoesNotContain("MapEntityReferences<int>", text, StringComparison.Ordinal);
  }

  [Fact]
  public void Module_without_handles_generates_no_mapper() {
    var (_, result) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(
      "using Roxy.Entities; [Module] public partial struct M; [Component] public struct A : IComponent { public ulong X; public System.Guid G; }"));
    var text = Assert.Single(result.GeneratedTrees).ToString();
    Assert.DoesNotContain("EntityReference", text, StringComparison.Ordinal);
    Assert.DoesNotContain("#pragma", text, StringComparison.Ordinal);
  }

  private static string Run(Compilation compilation, params byte[][] libraries) {
    using var image = new MemoryStream();
    var emitted = compilation.Emit(image);
    Assert.True(emitted.Success, string.Join('\n', emitted.Diagnostics));
    var context = new AssemblyLoadContext(null, true);
    try {
      foreach (var library in libraries) {
        using var stream = new MemoryStream(library);
        context.LoadFromStream(stream);
      }

      image.Position = 0;
      var run = context.LoadFromStream(image).GetType("Program")!.GetMethod("Run",
        BindingFlags.Public | BindingFlags.Static)!;
      return (string)run.Invoke(null, null)!;
    }
    finally {
      context.Unload();
    }
  }
}
