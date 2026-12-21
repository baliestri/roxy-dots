// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities;

/// <summary>Adds <typeparamref name="T" /> to the group of which a selected entity must have at least one.</summary>
// ReSharper disable RedundantAttributeUsageProperty
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = true, Inherited = false)]
// ReSharper restore RedundantAttributeUsageProperty
[SuppressMessage("ReSharper", "UnusedTypeParameter",
  Justification = "The type argument is the declared filter; it is read statically by the generator.")]
public sealed class WithAnyAttribute<T> : Attribute where T : unmanaged, IComponent;
