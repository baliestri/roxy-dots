// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Registration;

/// <summary>What a restore does with one saved component or resource.</summary>
/// <param name="Saved">What the snapshot says about it.</param>
/// <param name="Target">The registered type it becomes; meaningless when it is dropped.</param>
/// <param name="Conversion">How its values become those of the target, or null when the bytes are the same.</param>
/// <param name="IsDropped">Whether its data is skipped.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct RestoredType<T>(
  SavedSchema Saved,
  T Target,
  ValueConversion? Conversion,
  bool IsDropped) where T : struct, IRegisteredType;
