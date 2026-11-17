// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Registration;

internal readonly record struct RegisteredComponent(
  ComponentTypeId Id,
  int StorageSize,
  bool IsTag,
  string DisplayName
) {
  /// <summary>Whether the type implements <see cref="IEnableableComponent" />, which gives it a bit per row.</summary>
  internal bool IsEnableable { get; init; }
}
