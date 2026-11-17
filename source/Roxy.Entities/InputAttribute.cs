// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   Marks an <c>Execute</c> parameter as a per-run input instead of a component column. The value is copied once
///   per run as a shallow snapshot and takes no part in the query selection.
/// </summary>
// ReSharper disable RedundantAttributeUsageProperty
[AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false, Inherited = false)]
// ReSharper restore RedundantAttributeUsageProperty
public sealed class InputAttribute : Attribute;
