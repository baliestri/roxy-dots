// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Text;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>
///   Pins the code generated for systems that are not parallel. The snapshot was taken before parallel runners
///   existed, so a change to the template that leaks into the sequential path shows up here as a difference.
/// </summary>
public sealed class SequentialSnapshotTests {
  private const string SNAPSHOT = "SequentialRunners.txt";

  // Set to a non-empty value to rewrite the snapshot instead of comparing with it. Only do that for a change
  // to the sequential path that is meant, and review the difference.
  private const string REWRITE_VARIABLE = "ROXY_REWRITE_SNAPSHOT";

  private const string SOURCE = """
    using Roxy.Entities;

    namespace Game
    {
      [Component] public struct Position : IComponent { public float X; }
      [Component] public struct Velocity : IComponent { public float X; }
      [Component] public struct Shield : IEnableableComponent { public int Value; }
      [Tag] public struct Player : IComponent;
      public struct Step { public float Value; }
      public struct Gravity { public float Value; }

      public static partial class Systems
      {
        [System]
        public readonly partial struct Move : ISystem
        {
          public void Execute(ref Position position, in Velocity velocity, [Input] in Step step) { }
        }

        [System]
        [WithAll<Player>]
        [WithNone<Velocity>]
        public readonly partial struct Count : ISystem
        {
          public void Execute(Entity entity, in Position position, [Resource] ref Gravity gravity) { }
        }

        [System]
        [WithChanged<Position>]
        [RunAfter<Count>]
        public readonly partial struct Track : ISystem
        {
          public void Execute(in Position position, OptionalWrite<Shield> shield, [Resource] in Gravity gravity,
            CommandBuffer commands) { }
        }

        [System]
        [WithAny<Player>]
        [WithAny<Shield>]
        public readonly partial struct Guard : ISystem
        {
          public void Execute(ref Shield shield, OptionalRead<Velocity> velocity, in Entity entity) { }
        }
      }
    }

    [System]
    public readonly partial struct Global : ISystem
    {
      public void Execute(in Game.Position position) { }
    }
    """;

  // Parallel systems that record no commands. Their snapshot was taken before a parallel system could record
  // any, so a change made for those that do shows up here if it leaks.
  private const string PARALLEL_SOURCE = """
    using Roxy.Entities;

    namespace Game
    {
      [Component] public struct Position : IComponent { public float X; }
      [Component] public struct Velocity : IComponent { public float X; }
      [Component] public struct Shield : IEnableableComponent { public int Value; }
      [Tag] public struct Player : IComponent;
      public struct Step { public float Value; }
      public struct Gravity { public float Value; }

      [System]
      [Parallel]
      public readonly partial struct Move : ISystem
      {
        public void Execute(ref Position position, in Velocity velocity, [Input] in Step step,
          [Resource] in Gravity gravity) { }
      }

      [System]
      [Parallel]
      [WithAll<Player>]
      [WithChanged<Position>]
      [RunAfter<Move>]
      public readonly partial struct Watch : ISystem
      {
        public void Execute(Entity entity, in Position position, OptionalRead<Shield> shield) { }
      }

      [System]
      [Parallel]
      public readonly partial struct Guard : ISystem
      {
        public void Execute(ref Shield shield, OptionalWrite<Velocity> velocity) { }
      }
    }
    """;

  [Fact]
  public void Systems_that_are_not_parallel_generate_what_they_always_did()
    => AssertSnapshot(SOURCE, SNAPSHOT);

  [Fact]
  public void Parallel_systems_that_record_no_commands_generate_what_they_did_before_they_could()
    => AssertSnapshot(PARALLEL_SOURCE, "ParallelRunners.txt");

  private static void AssertSnapshot(string source, string snapshot) {
    var (output, result) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(source));
    Assert.Empty(GeneratorHarness.Errors(output));
    var text = new StringBuilder();
    foreach (var tree in result.GeneratedTrees.OrderBy(static tree => Path.GetFileName(tree.FilePath),
               StringComparer.Ordinal)) {
      text.Append("// ==== ").Append(Path.GetFileName(tree.FilePath)).Append('\n');
      text.Append(tree.ToString().ReplaceLineEndings("\n")).Append('\n');
    }

    // One newline ends the file, however the last generated tree ends.
    var actual = text.ToString().TrimEnd('\n') + "\n";
    var path = Path.Combine(SnapshotDirectory(), snapshot);
    if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(REWRITE_VARIABLE))) {
      File.WriteAllText(path, actual);
    }

    Assert.Equal(File.ReadAllText(path).ReplaceLineEndings("\n"), actual);
  }

  private static string SnapshotDirectory() {
    for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
         directory is not null;
         directory = directory.Parent) {
      var candidate = Path.Combine(directory.FullName, "tests", "Roxy.Entities.CodeAnalysis.Tests", "Snapshots");
      if (Directory.Exists(candidate)) {
        return candidate;
      }
    }

    throw new DirectoryNotFoundException("The snapshot directory was not found above the test assembly.");
  }
}
