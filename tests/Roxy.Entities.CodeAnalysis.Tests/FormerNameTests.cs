// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Roxy.Entities.CodeAnalysis.Classification;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>What a module generates for the types and names of older snapshots.</summary>
public sealed class FormerNameTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    using Roxy.Entities.Serialization;
    [Component] public struct Health : IComponent { public int Current; public int Max; }

    """;

  private const string MODULE = "[Module] public partial struct M;";

  private const string OLD_GAME = """
    using System.Buffers;
    using Roxy.Entities;
    using Roxy.Entities.Serialization;
    namespace Game;
    [Module] [RegistersResource<Leader>("leader")] [RegistersResource<int>("weather")] public partial struct GameModule;
    [Component] public struct Health : IComponent { public int Value; public Entity LastHitBy; }
    [Component] public struct Velocity : IComponent { public float X; }
    [Component] public struct Mana : IComponent { public int Value; }
    [Tag] public struct Hero : IComponent;
    public struct Leader { public Entity Handle; }
    public static class Program {
      public static object Run(object? _) {
        using var world = new RuntimeBuilder().AddModule<GameModule>().Build().CreateWorld();
        var leader = world.Create();
        var entity = world.Create();
        world.Add(entity, new Health { Value = 40, LastHitBy = leader });
        world.Add(entity, new Velocity { X = 3 });
        world.Add(entity, new Mana { Value = 9 });
        world.Add<Hero>(entity);
        world.SetResource(new Leader { Handle = leader });
        world.SetResource(7);
        var buffer = new ArrayBufferWriter<byte>();
        WorldSnapshot.Write(world, buffer);
        return buffer.WrittenSpan.ToArray();
      }
    }
    """;

  private const string NEW_GAME = """
    using Roxy.Entities;
    using Roxy.Entities.Serialization;
    namespace Game.Units;
    [Module]
    [RegistersResource<Leader>("leader")]
    [DropsComponent("Game.Mana")]
    [DropsResource("weather")]
    public partial struct GameModule;
    [Component] public struct Health : IComponent { public Entity LastHitBy; public long Current; public long Max; }
    [Component] [FormerName("Game.Velocity")] public struct Speed : IComponent { public float X; }
    [Tag] [FormerName("Game.Hero")] public struct Player : IComponent;
    public struct Leader { public long Rank; public Entity Handle; }
    [FormerName("Game.Health")]
    public struct HealthV1 : IMigratesTo<Health> {
      public int Value;
      public Entity LastHitBy;
      public Health Migrate() => new() { Current = Value, Max = 100, LastHitBy = LastHitBy };
    }
    [FormerName("leader")]
    public struct LeaderV1 : IMigratesTo<Leader> {
      public Entity Handle;
      public Leader Migrate() => new() { Rank = 1, Handle = Handle };
    }
    public static class Program {
      public static object Run(object? snapshot) {
        using var world = new RuntimeBuilder().AddModule<GameModule>().Build().CreateWorld();
        WorldSnapshot.Read(world, (byte[])snapshot!);
        using var read = world.Query().Read<Health>().Read<Speed>().All<Player>().Prepare().Read();
        foreach (var chunk in read) {
          var health = chunk.Read<Health>()[0];
          using var resources = world.Read();
          var leader = resources.Resource<Leader>();
          return $"{health.Current}/{health.Max} {chunk.Read<Speed>()[0].X} {leader.Rank} " +
                 $"{world.Exists(leader.Handle) && leader.Handle == health.LastHitBy} {world.EntityCount}";
        }

        return "missing";
      }
    }
    """;

  public static TheoryData<string, string> Declarations
    => new() {
      {
        "[FormerName(\"Game.Velocity\")] [Component] public struct Speed : IComponent { public float X; }" + MODULE,
        "RenameComponent<global::Speed>(\"Game.Velocity\");"
      }, {
        "[FormerName(\"Game.Hero\")] [Tag] public struct Player : IComponent;" + MODULE,
        "RenameComponent<global::Player>(\"Game.Hero\");"
      }, {
        "[FormerName(\"Game.Box<int>\")] [Component] public struct Value<T> : IComponent where T : unmanaged { public T X; }"
        + "[Registers<Value<int>>]" + MODULE,
        "RenameComponent<global::Value<int>>(\"Game.Box<int>\");"
      }, {
        "[FormerName(\"a \\\"score\\\"\")] public struct Score { public int X; }" + MODULE,
        "RenameResource<global::Score>(\"a \\\"score\\\"\");"
      }, {
        "[FormerName(\"box\")] public struct Box<T> where T : unmanaged { public T X; } [RegistersResource<Box<int>>(\"Box\")]"
        + MODULE,
        "RenameResource<global::Box<int>>(\"box\");"
      }, {
        "[FormerName(\"Game.Stop\")] [BufferElement] public struct Waypoint : IBufferElement { public float X; }" +
        MODULE,
        "RenameComponent<global::Waypoint>(\"Game.Stop\");"
      },
      { "[DropsComponent(\"Game.Mana\")]" + MODULE, "DropComponent(\"Game.Mana\");" },
      { "[DropsResource(\"weather\")]" + MODULE, "DropResource(\"weather\");" }
    };

  public static TheoryData<string, string> Unusable
    => new() {
      { "public struct Old<T> : IMigratesTo<Health> { public T X; public Health Migrate() => default; }", "generic" }, {
        "public struct Old : IMigratesTo<Health> { public string X; public Health Migrate() => default; }", "unmanaged"
      },
      { "public struct Old { public string X; }", "unmanaged" }, {
        "public struct Old : IMigratesTo<Health>, IMigratesTo<int> { public Health Migrate() => default; int IMigratesTo<int>.Migrate() => 0; }",
        "more than once"
      },
      { "public struct Old : IMigratesTo<Old> { public Old Migrate() => this; }", "itself" }, {
        "[Component] public struct Old : IComponent, IMigratesTo<Health> { public int X; public Health Migrate() => default; }",
        "component"
      }, {
        "[Tag] public struct Old : IComponent, IMigratesTo<Health> { public Health Migrate() => default; }", "component"
      },
      { "file struct Old : IMigratesTo<Health> { public int X; public Health Migrate() => default; }", "accessible" }, {
        "public struct Old : IMigratesTo<Newer> { public Newer Migrate() => default; } [FormerName(\"Newer\")] public struct Newer : IMigratesTo<Health> { public Health Migrate() => default; }",
        "current"
      }, {
        "public struct Old : IMigratesTo<Player> { public int X; public Player Migrate() => default; } [Tag] public struct Player : IComponent;",
        "tag"
      }
    };

  [Theory]
  [MemberData(nameof(Declarations))]
  public async Task Declaration_becomes_a_call_of_the_module(string source, string call) {
    var text = await GenerateAsync(source);
    Assert.Equal(1, Count(text, "builder." + call));
  }

  [Theory]
  [InlineData("")]
  [InlineData(", WithoutHash = true")]
  public async Task Old_struct_is_migrated_with_the_hash_of_the_component_it_copies(string option) {
    const string FIELDS = "{ public int Value; public Entity LastHitBy; ";
    var text = await GenerateAsync($$"""
      [FormerName("Game.Health"{{option}})] public struct HealthV1 : IMigratesTo<Health> {{FIELDS}} public Health Migrate() => default; }
      [FormerName("count"{{option}})] public struct CountV1 : IMigratesTo<long> { public int Value; public long Migrate() => Value; }
      {{MODULE}}
      """);
    var last = option.Length == 0 ? ");" : ", true);";
    Assert.Contains("MigrateComponent<global::HealthV1, global::Health>(\"Game.Health\", " +
                    Hash("using Roxy.Entities; public struct S " + FIELDS + "}") + last, text,
      StringComparison.Ordinal);
    Assert.Contains("MigrateResource<global::CountV1, long>(\"count\", " +
                    Hash("public struct S { public int Value; }") + last, text, StringComparison.Ordinal);
    // An old version is not a component of this runtime, and holds no handle that has to be mapped.
    Assert.DoesNotContain("RegisterComponent<global::HealthV1>", text, StringComparison.Ordinal);
    Assert.DoesNotContain("MapEntityReferences", text, StringComparison.Ordinal);
  }

  [Fact]
  public async Task Old_element_is_migrated_like_a_component() {
    const string FIELDS = "{ public int X; ";
    var text = await GenerateAsync($$"""
      [BufferElement] public struct Waypoint : IBufferElement { public float X; public float Y; }
      [FormerName("Game.Waypoint")] public struct WaypointV1 : IMigratesTo<Waypoint> {{FIELDS}} public Waypoint Migrate() => default; }
      {{MODULE}}
      """);
    Assert.Contains("MigrateComponent<global::WaypointV1, global::Waypoint>(\"Game.Waypoint\", " +
                    Hash("public struct S " + FIELDS + "}") + ");", text, StringComparison.Ordinal);
    Assert.DoesNotContain("RegisterBuffer<global::WaypointV1>", text, StringComparison.Ordinal);
  }

  [Fact]
  public async Task Every_name_is_declared_once_in_a_stable_order() {
    const string SPEED =
      "[FormerName(\"B\")] [FormerName(\"A\")] [Component] public partial struct Speed : IComponent { public float X; }";
    const string SCORE =
      "[FormerName(\"C\")] public partial struct Score { public int X; } [FormerName(\"D\")] public partial struct Score;";
    const string LISTED = "[Registers<Speed>] [RegistersResource<Score>(\"Score\")]" + MODULE;
    var text = await GenerateAsync(SPEED + SCORE + LISTED);
    Assert.Equal(text, await GenerateAsync(LISTED + SCORE + SPEED));
    int[] positions = [
      .. new[] {
        "RenameComponent<global::Speed>(\"A\")", "RenameComponent<global::Speed>(\"B\")",
        "RenameResource<global::Score>(\"C\")", "RenameResource<global::Score>(\"D\")"
      }.Select(call =>
      {
        Assert.Equal(1, Count(text, call));
        return text.IndexOf(call, StringComparison.Ordinal);
      })
    ];
    Assert.Equal(positions.Order(), positions);
  }

  [Fact]
  public async Task Obsolete_old_struct_compiles_without_warnings() {
    var text = await GenerateAsync(
      "[System.Obsolete(\"Only for old saves.\")] [FormerName(\"H\")] public struct HealthV1 : IMigratesTo<Health> { public int X; public Health Migrate() => default; }"
      + MODULE);
    Assert.Contains("MigrateComponent<global::HealthV1", text, StringComparison.Ordinal);
  }

  [Fact]
  public async Task Module_without_declarations_makes_no_call() {
    var text = await GenerateAsync(MODULE);
    Assert.DoesNotContain("Rename", text, StringComparison.Ordinal);
    Assert.DoesNotContain("Migrate", text, StringComparison.Ordinal);
    Assert.DoesNotContain("Drop", text, StringComparison.Ordinal);
    Assert.DoesNotContain("#pragma", text, StringComparison.Ordinal);
  }

  [Theory]
  [MemberData(nameof(Unusable))]
  public async Task Unusable_struct_is_reported_and_left_out(string source, string reason) {
    var diagnostic = await SingleAsync("[FormerName(\"Former\")] " + source + MODULE);
    Assert.Equal("ROXY0009", diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
    Assert.Contains("'Old'", message, StringComparison.Ordinal);
    Assert.Contains(reason, message, StringComparison.Ordinal);
    Assert.DoesNotContain("\"Former\"", Render(PREAMBLE + "[FormerName(\"Former\")] " + source + MODULE),
      StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("private struct Old : IMigratesTo<Health> { public int X; public Health Migrate() => default; }")]
  [InlineData("private struct Old { public int X; }")]
  [InlineData(
    "internal struct Old : IMigratesTo<Target> { public int X; Target IMigratesTo<Target>.Migrate() => default; } private struct Target { public int X; }")]
  public async Task Inaccessible_struct_is_reported(string member)
    => Assert.Equal("ROXY0009",
      (await SingleAsync("public static class Outer { [FormerName(\"Old\")] " + member + "}" + MODULE)).Id);

  [Fact]
  public async Task Without_hash_is_only_for_an_old_struct()
    => Assert.Equal("ROXY0009", (await SingleAsync(
      "[FormerName(\"Old\", WithoutHash = true)] [Component] public struct Speed : IComponent { public int X; }"
      + MODULE)).Id);

  [Fact]
  public async Task Old_struct_without_a_former_name_is_reported() {
    var diagnostic = await SingleAsync(
      "public struct Old : IMigratesTo<Health> { public int X; public Health Migrate() => default; }" + MODULE);
    Assert.Equal("ROXY0010", diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
    Assert.Contains("'Old'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
  }

  [Fact]
  public async Task Old_struct_that_is_declared_by_hand_is_not_reported()
    => Assert.Empty(await AnalyzeAsync("""
      [Component] public struct Old : IComponent, IMigratesTo<Health> { public int X; public Health Migrate() => default; }
      public struct Count : IMigratesTo<long> { public int X; public long Migrate() => X; }
      [Module] public partial struct M;
      public static class Game {
        public static RuntimeBuilder Create() => new RuntimeBuilder().AddModule<M>()
          .MigrateComponent<Old, Health>("Health", 1).MigrateResource<Count, long>("count", 1);
      }
      """));

  [Fact]
  public async Task Nothing_is_reported_without_a_module()
    => Assert.Empty(await AnalyzeAsync("""
      public struct Old : IMigratesTo<Health> { public int X; public Health Migrate() => default; }
      public static class Outer { [FormerName("Older")] private struct Older { public int X; } }
      """));

  [Theory]
  [InlineData("[DropsComponent(\"Mana\")]")]
  [InlineData("[DropsResource(\"weather\")]")]
  public async Task Drop_outside_a_module_is_reported(string attribute)
    => Assert.Equal("ROXY0203", (await SingleAsync(attribute + "public partial struct NotModule;")).Id);

  // Two builds of one game: the hashes and names come from the generator of each, as they do for an application.
  [Fact]
  public void Snapshot_of_an_older_build_is_restored_by_a_newer_one() {
    Assert.Equal("40/100 3 1 True 2", Run(NEW_GAME, "Game.Units.Program", Run(OLD_GAME, "Game.Program", null)));
  }

  private static object Run(string source, string program, object? argument) {
    var (output, _) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(source));
    using var image = new MemoryStream();
    var emitted = output.Emit(image, cancellationToken: TestContext.Current.CancellationToken);
    Assert.True(emitted.Success, string.Join('\n', emitted.Diagnostics));
    var context = new AssemblyLoadContext(null, true);
    try {
      image.Position = 0;
      return context.LoadFromStream(image).GetType(program)!.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)
        !
        .Invoke(null, [argument])!;
    }
    finally {
      context.Unload();
    }
  }

  // The generated module compiles as C# 12 with no warning, and the analyzers accept the declarations.
  private static async Task<string> GenerateAsync(string source) {
    Assert.Empty(await AnalyzeAsync(source).ConfigureAwait(false));
    return Render(PREAMBLE + source);
  }

  private static string Render(string source) {
    var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp12);
    var (output, result) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(parseOptions, source), parseOptions);
    var tree = Assert.Single(result.GeneratedTrees);
    Assert.Empty(output.GetDiagnostics(TestContext.Current.CancellationToken)
      .Where(diagnostic
        => diagnostic.Severity >= DiagnosticSeverity.Warning && diagnostic.Location.SourceTree == tree));
    return tree.ToString();
  }

  private static Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string source)
    => GeneratorHarness.AnalyzeAsync(GeneratorHarness.Compile(PREAMBLE + source),
      TestContext.Current.CancellationToken);

  private static async Task<Diagnostic> SingleAsync(string source)
    => Assert.Single(await AnalyzeAsync(source).ConfigureAwait(false));

  private static int Count(string text, string value)
    => text.Split(value).Length - 1;

  private static string Hash(string source)
    => "0x" + LayoutHash.Of(GeneratorHarness.Compile(source).GetTypeByMetadataName("S")!)
      .ToString("X16", CultureInfo.InvariantCulture) + "UL";
}
