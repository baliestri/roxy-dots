// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

/// <summary>
///   A set of components in the order it was given, linked to the shorter set it extends and to the longer ones that
///   extend it. Walking the links one component at a time finds a known set without building a key for it.
/// </summary>
internal sealed class CreationSet {
  private readonly List<CreationSet> _extensions = [];
  private CreationSet? _latest;

  /// <summary>The set without components, which every other one extends.</summary>
  internal CreationSet() {
  }

  private CreationSet(CreationSet previous, RegisteredComponent component) {
    Previous = previous;
    Component = component;
    Count = previous.Count + 1;
  }

  /// <summary>The set without the last component, or null for the one without components.</summary>
  internal CreationSet? Previous { get; }

  /// <summary>The last component of the set.</summary>
  internal RegisteredComponent Component { get; }

  internal int Count { get; }

  /// <summary>Where entities created with this set go, once something asked for it.</summary>
  internal CreationPlan? Plan { get; set; }

  /// <summary>Finds the set with one more component. The same entities tend to be created in a row.</summary>
  internal CreationSet? Find(ComponentTypeId component) {
    if (_latest?.Component.Id == component) {
      return _latest;
    }

    foreach (var extension in _extensions)
      if (extension.Component.Id == component) {
        _latest = extension;
        return extension;
      }

    return null;
  }

  internal bool Contains(ComponentTypeId component) {
    for (var set = this; set.Previous is not null; set = set.Previous)
      if (set.Component.Id == component) {
        return true;
      }

    return false;
  }

  internal CreationSet Extend(RegisteredComponent component) {
    var extension = new CreationSet(this, component);
    _extensions.Add(extension);
    return extension;
  }
}
