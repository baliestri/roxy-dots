// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   Declares that the chunks of a system may run at the same time, on the calling thread and on the workers the
///   runtime was lent with <see cref="RuntimeBuilder.UseWorkers" />. Every selected chunk still runs exactly once,
///   and a run still returns only when all of them finished; the order of the chunks is unspecified. Without
///   workers the system runs as it would without the attribute. The system must not write shared state:
///   whatever <c>Execute</c> reaches outside its own row is the same for every thread.
/// </summary>
[AttributeUsage(AttributeTargets.Struct)]
public sealed class ParallelAttribute : Attribute;
