// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.CodeAnalysis.Models;

/// <summary>How one <c>Execute</c> parameter is supplied by the runner.</summary>
internal enum ParameterKind {
  /// <summary>The entity of the current row, passed by value.</summary>
  Entity,

  /// <summary>The entity of the current row, passed by <c>in</c>.</summary>
  EntityByReference,

  /// <summary>A component column borrowed for writing (<c>ref</c>).</summary>
  WriteColumn,

  /// <summary>A component column borrowed for reading (<c>in</c>).</summary>
  ReadColumn,

  /// <summary>A per-run value copied once (<c>[Input] in</c>).</summary>
  Input
}
