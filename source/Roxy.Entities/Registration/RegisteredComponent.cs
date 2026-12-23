// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Registration;

internal readonly record struct RegisteredComponent(
  Type Type,
  ComponentTypeId Id,
  int StorageSize,
  bool IsTag,
  string DisplayName
) {
  /// <summary>Whether the type implements <see cref="IEnableableComponent" />, which gives it a bit per row.</summary>
  internal bool IsEnableable { get; init; }

  /// <summary>The hash of the type's fields given at registration, or zero when none was given.</summary>
  internal ulong LayoutHash { get; init; }

  /// <summary>What maps the handles inside a value on restore, or null when nothing was registered for the type.</summary>
  internal EntityReferenceMapping? References { get; init; }
}
