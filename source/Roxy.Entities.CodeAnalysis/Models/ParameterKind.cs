// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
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
  Input,

  /// <summary>A World resource borrowed for reading (<c>[Resource] in</c>).</summary>
  ReadResource,

  /// <summary>A World resource borrowed for writing (<c>[Resource] ref</c>).</summary>
  WriteResource,

  /// <summary>The command buffer the run records into, passed by value.</summary>
  Commands,

  /// <summary>A component the entity may not have, borrowed for reading (<c>OptionalRead&lt;T&gt;</c>).</summary>
  OptionalRead,

  /// <summary>A component the entity may not have, borrowed for writing (<c>OptionalWrite&lt;T&gt;</c>).</summary>
  OptionalWrite,

  /// <summary>A component of any entity, borrowed for reading (<c>ReadLookup&lt;T&gt;</c>).</summary>
  ReadLookup,

  /// <summary>A component of any entity, borrowed for writing (<c>WriteLookup&lt;T&gt;</c>).</summary>
  WriteLookup,

  /// <summary>The buffer of the current row, borrowed for reading (<c>ReadBuffer&lt;T&gt;</c>).</summary>
  ReadBuffer,

  /// <summary>The buffer of the current row, borrowed for writing (<c>WriteBuffer&lt;T&gt;</c>).</summary>
  WriteBuffer,

  /// <summary>The buffers of any entity, borrowed for reading (<c>ReadBufferLookup&lt;T&gt;</c>).</summary>
  ReadBufferLookup,

  /// <summary>The buffers of any entity, borrowed for writing (<c>WriteBufferLookup&lt;T&gt;</c>).</summary>
  WriteBufferLookup
}
