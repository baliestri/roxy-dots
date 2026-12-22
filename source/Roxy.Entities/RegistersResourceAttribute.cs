// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities;

/// <summary>
///   Lists a resource type for a module to register under <paramref name="displayName" />, so snapshots persist it.
///   The module also gives it a layout hash and maps the <see cref="Entity" /> handles it holds.
/// </summary>
// ReSharper disable RedundantAttributeUsageProperty
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = true, Inherited = false)]
// ReSharper restore RedundantAttributeUsageProperty
[SuppressMessage("ReSharper", "UnusedTypeParameter",
  Justification = "The type argument is the declared registration; it is read statically by the generator.")]
public sealed class RegistersResourceAttribute<T>(string displayName) : Attribute where T : unmanaged {
  /// <summary>The stable name that identifies the resource in a snapshot.</summary>
  [SuppressMessage("ReSharper", "UnusedMember.Global",
    Justification = "Exposes the constructor argument, as attributes should; the generator reads it statically.")]
  public string DisplayName { get; } = displayName;
}
