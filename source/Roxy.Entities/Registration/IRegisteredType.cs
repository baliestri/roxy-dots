// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Registration;

/// <summary>What a snapshot compares of a component or a resource.</summary>
internal interface IRegisteredType {
  Type Type { get; }
  string DisplayName { get; }

  /// <summary>The size of what a snapshot saves: a value, or one element of a buffer.</summary>
  int SavedSize { get; }

  ulong LayoutHash { get; }
  bool IsTag { get; }
  bool IsEnableable { get; }
  bool IsBuffer { get; }
}
