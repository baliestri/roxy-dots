// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.CodeAnalysis.Models;

/// <summary>One call that tells the runtime what became of a name of older snapshots.</summary>
/// <param name="Method">The method of the runtime builder.</param>
/// <param name="Types">Its type arguments, formatted for emission, or an empty string for a dropped name.</param>
/// <param name="DisplayName">The name in those snapshots, formatted as a C# literal.</param>
/// <param name="LayoutHash">The hash of the old fields, or zero for a call that takes none.</param>
/// <param name="WithoutHash">Whether snapshots without hashes hold this old version.</param>
internal sealed record FormerNameModel(
  string Method,
  string Types,
  string DisplayName,
  ulong LayoutHash = 0,
  bool WithoutHash = false
);
