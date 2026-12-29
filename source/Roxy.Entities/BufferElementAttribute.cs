// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities;

/// <summary>Declares the element of a buffer for static discovery.</summary>
// Preserve explicit usage metadata even though structs cannot inherit.
// ReSharper disable RedundantAttributeUsageProperty
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
// ReSharper restore RedundantAttributeUsageProperty
public sealed class BufferElementAttribute : Attribute {
  /// <summary>
  ///   How many elements each entity holds inside its chunk, whether or not it uses them. A buffer that outgrows them
  ///   moves to memory of its own. Zero keeps every element outside the chunk. When it is not set, as many as fit in
  ///   128 bytes.
  /// </summary>
  [SuppressMessage("ReSharper", "UnusedAutoPropertyAccessor.Global",
    Justification = "Applications set it in the attribute; the generator reads it statically.")]
  public int InlineCapacity { get; init; }
}
