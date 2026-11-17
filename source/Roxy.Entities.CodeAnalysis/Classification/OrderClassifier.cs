// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Models;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>
///   Judges the order constraints of one type by looking at that type alone. Whether constraints of different
///   systems form a cycle depends on which systems a schedule contains, which only the schedule knows.
/// </summary>
internal static class OrderClassifier {
  /// <summary>Every order constraint of a type, in source order, with where it is written.</summary>
  internal static ImmutableArray<OrderConstraint> Read(INamedTypeSymbol type, CancellationToken cancellationToken) {
    var constraints = ImmutableArray.CreateBuilder<OrderConstraint>();
    foreach (var attribute in type.GetAttributes()) {
      if (attribute.AttributeClass is not { TypeArguments.Length: 1 } attributeClass) {
        continue;
      }

      var before = KnownTypes.Is(attributeClass, KnownTypes.RUN_BEFORE_ATTRIBUTE);
      if (!before &&
          !KnownTypes.Is(attributeClass, KnownTypes.RUN_AFTER_ATTRIBUTE)) {
        continue;
      }

      var location = attribute.ApplicationSyntaxReference is { } reference
        ? reference.GetSyntax(cancellationToken).GetLocation()
        : type.Locations.Length == 0
          ? Location.None
          : type.Locations[0];
      constraints.Add(new OrderConstraint(attributeClass.TypeArguments[0], before, location));
    }

    return constraints.ToImmutable();
  }

  /// <summary>
  ///   Constraints that can never be satisfied: one that names the system itself, and one that contradicts an
  ///   earlier one. A contradiction is reported once per target, on the later of the two attributes.
  /// </summary>
  internal static ImmutableArray<Violation> Errors(INamedTypeSymbol type, ImmutableArray<OrderConstraint> constraints) {
    var errors = ImmutableArray.CreateBuilder<Violation>();
    var contradicted = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
    for (var index = 0; index < constraints.Length; index++) {
      var constraint = constraints[index];
      if (SymbolEqualityComparer.Default.Equals(constraint.Target, type)) {
        errors.Add(new Violation(DiagnosticIds.SELF_ORDER, constraint.Location, type.Name));
        continue;
      }

      if (Earlier(constraints, index, !constraint.Before) &&
          contradicted.Add(constraint.Target)) {
        errors.Add(new Violation(DiagnosticIds.CONTRADICTORY_ORDER, constraint.Location, constraint.Target.Name));
      }
    }

    return errors.ToImmutable();
  }

  /// <summary>
  ///   Constraints that are harmless but pointless: a repetition, and one that no schedule will ever use because
  ///   the system or the system it names takes a per-run input and so cannot be scheduled.
  /// </summary>
  internal static ImmutableArray<Violation> Advice(INamedTypeSymbol type, ImmutableArray<OrderConstraint> constraints,
    bool takesInput) {
    var advice = ImmutableArray.CreateBuilder<Violation>();
    for (var index = 0; index < constraints.Length; index++) {
      var constraint = constraints[index];
      if (Earlier(constraints, index, constraint.Before)) {
        advice.Add(new Violation(DiagnosticIds.DUPLICATE_ORDER, constraint.Location, constraint.Target.Name));
        continue;
      }

      if (takesInput) {
        advice.Add(new Violation(DiagnosticIds.ORDER_WITHOUT_EFFECT, constraint.Location,
          Unschedulable(type.Name)));
      }
      else if (TakesInput(constraint.Target)) {
        advice.Add(new Violation(DiagnosticIds.ORDER_WITHOUT_EFFECT, constraint.Location,
          Unschedulable(constraint.Target.Name)));
      }
    }

    return advice.ToImmutable();
  }

  /// <summary>Constraints on a type that is not a system, which no schedule ever reads.</summary>
  internal static ImmutableArray<Violation> OutsideSystem(INamedTypeSymbol type,
    CancellationToken cancellationToken) {
    var misplaced = ImmutableArray.CreateBuilder<Violation>();
    foreach (var constraint in Read(type, cancellationToken))
      misplaced.Add(new Violation(DiagnosticIds.ORDER_WITHOUT_EFFECT, constraint.Location,
        "'" + type.Name + "' is not marked with [System], so no schedule orders it"));

    return misplaced.ToImmutable();
  }

  private static string Unschedulable(string system)
    => "'" + system + "' takes an [Input], so it cannot be added to a schedule";

  private static bool Earlier(ImmutableArray<OrderConstraint> constraints, int index, bool before) {
    for (var earlier = 0; earlier < index; earlier++)
      if (constraints[earlier].Before == before &&
          SymbolEqualityComparer.Default.Equals(constraints[earlier].Target, constraints[index].Target)) {
        return true;
      }

    return false;
  }

  // Only a declared system is judged: a type without [System] may implement the scheduling contract by hand.
  private static bool TakesInput(ITypeSymbol target) {
    if (!KnownTypes.HasAttribute(target, KnownTypes.SYSTEM_ATTRIBUTE)) {
      return false;
    }

    foreach (var member in target.GetMembers("Execute"))
      if (member is IMethodSymbol method &&
          method.Parameters.Any(static parameter => KnownTypes.HasAttribute(parameter, KnownTypes.INPUT_ATTRIBUTE))) {
        return true;
      }

    return false;
  }

  /// <summary>One <c>[RunBefore]</c> or <c>[RunAfter]</c> application.</summary>
  internal readonly struct OrderConstraint(ITypeSymbol target, bool before, Location location) {
    internal ITypeSymbol Target { get; } = target;

    internal bool Before { get; } = before;

    internal Location Location { get; } = location;
  }
}
