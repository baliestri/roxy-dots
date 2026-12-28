// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   An element of a buffer: a component whose value is a list that grows. Declare it with
///   <see cref="BufferElementAttribute" />, and reach the list through <see cref="ReadBuffer{T}" /> and
///   <see cref="WriteBuffer{T}" />.
/// </summary>
public interface IBufferElement : IComponent;
