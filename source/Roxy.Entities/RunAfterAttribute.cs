// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities;

/// <summary>
///   Declares that a system runs after <typeparamref name="T" /> when both are in the same group of a
///   <see cref="Schedule" />. It has no effect when <typeparamref name="T" /> is not in the schedule. Running
///   after a system does not make its recorded commands visible: those are played back when the group ends.
/// </summary>
// ReSharper disable RedundantAttributeUsageProperty
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = true, Inherited = false)]
// ReSharper restore RedundantAttributeUsageProperty
[SuppressMessage("ReSharper", "UnusedTypeParameter",
  Justification = "The type argument is the declared constraint; it is read statically by the generator.")]
public sealed class RunAfterAttribute<T> : Attribute where T : struct, ISystem;
