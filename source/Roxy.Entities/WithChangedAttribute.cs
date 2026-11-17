// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities;

/// <summary>
///   Requires <typeparamref name="T" /> and makes a system run only over the chunks in which it was written since
///   the previous run of the same runner. With several of these, one changed component is enough.
/// </summary>
// ReSharper disable RedundantAttributeUsageProperty
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = true, Inherited = false)]
// ReSharper restore RedundantAttributeUsageProperty
[SuppressMessage("ReSharper", "UnusedTypeParameter",
  Justification = "The type argument is the declared filter; it is read statically by the generator.")]
public sealed class WithChangedAttribute<T> : Attribute where T : unmanaged, IComponent;
