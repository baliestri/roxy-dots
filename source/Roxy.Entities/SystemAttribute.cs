// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>Declares a system for static discovery and runner generation.</summary>
// Preserve explicit usage metadata even though structs cannot inherit.
// ReSharper disable RedundantAttributeUsageProperty
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
// ReSharper restore RedundantAttributeUsageProperty
public sealed class SystemAttribute : Attribute;
