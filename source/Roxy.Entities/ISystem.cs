// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   Marks a kernel with immutable configuration. A system is a <c>readonly partial struct</c> marked with
///   <see cref="SystemAttribute" /> that declares a single <c>Execute</c> method; its runner is generated.
/// </summary>
public interface ISystem;
