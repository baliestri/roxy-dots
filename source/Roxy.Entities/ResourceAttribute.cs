// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   Marks an <c>Execute</c> parameter as a World resource instead of a component column. The parameter refers to
///   the resource in the World, without a copy: <c>in</c> reads it and <c>ref</c> also writes it. It takes no part
///   in the query selection, and a run fails before its first row when the resource does not exist.
/// </summary>
// ReSharper disable RedundantAttributeUsageProperty
[AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false, Inherited = false)]
// ReSharper restore RedundantAttributeUsageProperty
public sealed class ResourceAttribute : Attribute;
