// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Registration;

/// <summary>
///   Finds what each component or resource of a snapshot becomes in a runtime: the type registered under its name, one
///   that was renamed, a conversion from an older version, or nothing when its name was dropped.
/// </summary>
internal sealed class SavedTypeResolver<T> where T : struct, IRegisteredType {
  private readonly Dictionary<Type, T> _byType = [];
  private readonly FormerNames _formerNames;

  internal SavedTypeResolver(IEnumerable<T> registered, FormerNames formerNames) {
    _formerNames = formerNames;
    var byName = new Dictionary<string, T>(StringComparer.Ordinal);
    foreach (var type in registered) {
      _byType.Add(type.Type, type);
      // A name shared by several types is refused when a snapshot uses it.
      byName.TryAdd(type.DisplayName, type);
    }

    foreach (var name in formerNames.Dropped)
      if (byName.ContainsKey(name) ||
          formerNames.Types.ContainsKey(name)) {
        throw new InvalidOperationException(
          $"The {formerNames.Kind} name '{name}' is dropped, but it is also registered, renamed or migrated.");
      }

    foreach (var (name, types) in formerNames.Types) {
      // Its own name is already the first candidate of a type.
      types.RemoveAll(type => type.Conversion is null && byName.TryGetValue(name, out var current) &&
                              current.Type == type.Current);
      ValidateMigrations(name, types, byName);
    }
  }

  private void ValidateMigrations(string name, List<FormerType> types, Dictionary<string, T> byName) {
    for (var index = 0; index < types.Count; index++) {
      if (types[index] is not { Conversion: { } conversion } migration) {
        continue;
      }

      if (_byType.TryGetValue(migration.Current, out var current) &&
          current.IsTag) {
        throw new InvalidOperationException(
          $"The {_formerNames.Kind} name '{name}' is migrated to '{migration.Current}', which is a tag and has no value.");
      }

      // The runtime would save the current type without a hash, and then convert it as if it were the old one.
      if (migration.WithoutHash &&
          byName.TryGetValue(name, out var registered) &&
          registered is { IsTag: false, LayoutHash: 0 } &&
          registered.IsBuffer == current.IsBuffer &&
          registered.SavedSize == conversion.SourceSize) {
        throw new InvalidOperationException(
          $"'{conversion.SourceType}' claims the snapshots of {_formerNames.Kind} '{name}' without a layout hash, but '{registered.Type}' is registered under that name without one. Give it a layout hash.");
      }

      for (var other = 0; other < index; other++)
        if (types[other].Conversion?.SourceSize == conversion.SourceSize &&
            (types[other].LayoutHash == migration.LayoutHash || types[other].WithoutHash && migration.WithoutHash)) {
          throw new InvalidOperationException(
            $"The {_formerNames.Kind} name '{name}' has two migrations that cannot be told apart: '{types[other].Conversion!.SourceType}' and '{conversion.SourceType}'.");
        }
    }
  }

  /// <summary>
  ///   Resolves <paramref name="saved" />, given the type registered under its name, if any. Equal layout hashes decide
  ///   first; then the only candidate left, or the one that claims the snapshots without a hash.
  /// </summary>
  internal RestoredType<T> Resolve(in SavedSchema saved, T? registered) {
    var former = _formerNames.Types.GetValueOrDefault(saved.Name);
    if (former is null) {
      return registered is { } only && saved.Matches(in only)
        ? new RestoredType<T>(saved, only, null, false)
        : _formerNames.Dropped.Contains(saved.Name)
          ? new RestoredType<T>(saved, default, null, true)
          : throw Mismatch(in saved, registered, null);
    }

    var candidates = new List<Candidate>(former.Count + 1);
    if (registered is { } current &&
        saved.Matches(in current)) {
      candidates.Add(new Candidate(current, null, 0, current.LayoutHash, false));
    }

    foreach (var type in former)
      if (_byType.TryGetValue(type.Current, out var target)) {
        if (type.Conversion is null
              ? saved.Matches(in target)
              : !saved.IsTag && saved.IsBuffer == target.IsBuffer && saved.Size == type.Conversion.SourceSize &&
                saved.AgreesWith(type.LayoutHash)) {
          candidates.Add(type.Conversion is null
            ? new Candidate(target, null, 1, target.LayoutHash, false)
            : new Candidate(target, type.Conversion, 2, type.LayoutHash, type.WithoutHash));
        }
      }

    if (candidates.Count == 0) {
      throw Mismatch(in saved, registered, former);
    }

    var chosen = Choose(in saved, candidates);
    return new RestoredType<T>(saved, chosen.Target, chosen.Conversion, false);
  }

  private Candidate Choose(in SavedSchema saved, List<Candidate> candidates) {
    if (candidates.Count == 1) {
      return candidates[0];
    }

    // A tag has no layout, so its name is all there is to compare.
    var isTag = saved.IsTag;
    var layoutHash = saved.LayoutHash;
    var best = candidates.FindAll(candidate => isTag || layoutHash != 0 && candidate.LayoutHash == layoutHash);
    if (best.Count != 0) {
      var rank = best.Min(static candidate => candidate.Rank);
      best.RemoveAll(candidate => candidate.Rank != rank);
    }
    else if (layoutHash == 0) {
      best = candidates.FindAll(static candidate => candidate.WithoutHash);
    }

    return best.Count == 1
      ? best[0]
      : throw new InvalidOperationException(
        $"Snapshot {_formerNames.Kind} '{saved.Name}' is ambiguous. It was saved as {saved.Describe()}, which fits {string.Join(" and ", candidates.Select(static candidate => $"'{candidate.Type}'"))}.");
  }

  private InvalidOperationException Mismatch(in SavedSchema saved, T? registered, List<FormerType>? former) {
    var reason = "is not registered in the target runtime";
    if (registered is { } current) {
      reason = current.IsBuffer == saved.IsBuffer
        ? "has a different size, field layout or kind in the target runtime"
        : current.IsBuffer
          ? "is a buffer in the target runtime"
          : "is not a buffer in the target runtime";
    }
    else if (former is { Count: > 0 }) {
      var missing = former.Find(type => !_byType.ContainsKey(type.Current)).Current;
      reason = missing is null
        ? "fits none of the types declared for that name"
        : $"becomes '{missing}', which is not registered in the target runtime";
    }

    return new InvalidOperationException(
      $"Snapshot {_formerNames.Kind} '{saved.Name}' {reason}. It was saved as {saved.Describe()}.");
  }

  /// <summary>A type the saved bytes can become. The rank breaks ties: registered, renamed, then migrated.</summary>
  private sealed record Candidate(T Target, ValueConversion? Conversion, int Rank, ulong LayoutHash, bool WithoutHash) {
    internal Type Type => Conversion?.SourceType ?? Target.Type;
  }
}
