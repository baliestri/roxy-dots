// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   Declares the single module of an assembly. The generator completes the partial struct with the registration of
///   every non-generic component and tag declared in that assembly, plus the types listed with
///   <see cref="RegistersAttribute{T}" />.
/// </summary>
// ReSharper disable RedundantAttributeUsageProperty
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
// ReSharper restore RedundantAttributeUsageProperty
public sealed class ModuleAttribute : Attribute;
