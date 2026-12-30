// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;
using static Roxy.Entities.Tests.QueryOperations.OperationWorld;

namespace Roxy.Entities.Tests.QueryOperations;

/// <summary>Long random histories, where one World changes by query and its twin entity by entity.</summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Every delegate runs before the method that creates it returns and disposes what it captures.")]
public sealed class QueryChangeModelTests {
  private const int STEPS = 150;

  [Theory]
  [InlineData(1)]
  [InlineData(45)]
  [InlineData(4099)]
  public void Random_changes_match_a_loop(int seed) {
    using var byQuery = new OperationWorld(300, seed);
    using var byEntity = new OperationWorld(300, seed);
    var random = new Random(seed);
    string[] names = [.. OperationQueries.Names];
    string[] changes = [.. OperationChange.Names];
    // Prepared once, so that change filters have a long memory.
    var queries = names.Select(name => OperationQueries.Prepare(byQuery.World, name)).ToArray();
    var (applied, refused) = (0, 0);
    for (var step = 0; step < STEPS; step++) {
      if (random.Next(4) == 0) {
        Perturb(byQuery, new Random(step));
        Perturb(byEntity, new Random(step));
      }

      var selection = names[random.Next(names.Length)];
      var name = changes[random.Next(changes.Length)];
      // Most changes are refused without the filters that make them valid.
      var guarded = random.Next(3) != 0;
      var context = $"seed {seed}, step {step}: {name} on {selection}, guarded {guarded}";
      if (Record.Exception(() => OperationChange.Prepare(byEntity.World, selection, name, guarded)) is not null) {
        continue;
      }

      var change = OperationChange.Get(name);
      var query = OperationChange.Prepare(byQuery.World, selection, name, guarded);
      var selected = Traverse(OperationChange.Prepare(byEntity.World, selection, name, guarded));
      Assert.True(selected.Count == query.Count(), context);
      if (selected.Exists(entity => Refuses(byEntity.Capture(entity), name))) {
        refused++;
        Assert.Throws<InvalidOperationException>(() => change.ByQuery(byQuery.World, query));
      }
      else {
        applied += selected.Count == 0 ? 0 : 1;
        Assert.True(change.TryApply(byEntity.World, selected), context);
        change.ByQuery(byQuery.World, query);
      }

      if (step % 5 == 0) {
        byQuery.World.ValidateInvariants();
      }

      if (step % 20 == 0) {
        AssertMatches(byQuery, byEntity, queries, context);
      }
    }

    AssertMatches(byQuery, byEntity, queries, $"seed {seed}, end");
    Assert.True(applied > 20 && refused > 20, $"{applied} applied, {refused} refused");
  }

  // The rule of each change, written apart from the code that applies it.
  private static bool Refuses(State state, string name) {
    if (string.Equals(name, "Destroy", StringComparison.Ordinal)) {
      return state.Awaits;
    }

    var has = name switch {
      "Add tag" or "Remove tag" => state.Player,
      "Add Position" => state.Position is not null,
      "Add default Health" or "Remove Health" => state.Health is not null,
      "Add Stunned" or "Remove Stunned" => state.Stunned is not null,
      "Add Visible" => state.Visible,
      "Add Sound" => state.Sound is not null,
      "Remove Body" => state.Body is not null,
      "Remove cleanup buffer" => state.Voices is not null,
      var _ => state.Items is not null
    };
    return name.StartsWith("Add", StringComparison.Ordinal) ? state.Awaits || has : !has;
  }

  // New entities and enabled states, by the same random numbers in both Worlds.
  private static void Perturb(OperationWorld fixture, Random random) {
    fixture.Fill(random.Next(40), (world, entity, index) =>
    {
      if (random.Next(2) == 0) {
        world.Add(entity, new Health(index));
      }

      if (random.Next(2) == 0) {
        world.Add(entity, new Stunned(index));
      }

      if (random.Next(3) == 0) {
        world.Add(entity, new Body(index));
      }

      if (random.Next(3) == 0) {
        world.AddBuffer(entity, Voices(random.Next(6)));
      }
    });
    for (var count = 0; count < 40; count++) {
      var entity = fixture.Entities[random.Next(fixture.Entities.Count)];
      var enabled = random.Next(2) == 0;
      if (fixture.Capture(entity).Stunned is not null) {
        fixture.SetEnabled<Stunned>(entity, enabled);
      }
    }
  }

  private static void AssertMatches(OperationWorld byQuery, OperationWorld byEntity, PreparedQuery[] queries,
    string context) {
    byQuery.AssertCaptured(byEntity.Capture(), context);
    foreach (var query in queries) {
      var (count, isEmpty) = (query.Count(), query.IsEmpty());
      var selected = Traverse(query).Count;
      Assert.True((selected, selected == 0) == (count, isEmpty), context);
    }
  }
}
