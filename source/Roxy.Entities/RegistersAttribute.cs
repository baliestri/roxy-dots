// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities;

/// <summary>
///   Lists a concrete type for a module to register, typically a closed generic component such as
///   <c>Value&lt;int&gt;</c>, which is never registered automatically.
/// </summary>
// ReSharper disable RedundantAttributeUsageProperty
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = true, Inherited = false)]
// ReSharper restore RedundantAttributeUsageProperty
[SuppressMessage("ReSharper", "UnusedTypeParameter",
  Justification = "The type argument is the declared registration; it is read statically by the generator.")]
public sealed class RegistersAttribute<T> : Attribute where T : unmanaged, IComponent;
