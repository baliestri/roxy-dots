// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;

namespace Roxy.Entities;

/// <summary>
///   A mutable reference to a component an entity may or may not have. As a parameter of <c>Execute</c> it
///   declares optional write access: the system also runs for entities without the component, and
///   <see cref="HasValue" /> tells the two cases apart. The default value has no value.
/// </summary>
public readonly ref struct OptionalWrite<T> where T : unmanaged, IComponent {
  private readonly ref T _value;

  /// <summary>Wraps a component that is present. The reference must outlive this value.</summary>
  public OptionalWrite(ref T value)
    => _value = ref value;

  /// <summary>Whether the entity has the component.</summary>
  public bool HasValue => !Unsafe.IsNullRef(ref _value);

  /// <summary>The component itself, not a copy. Fails when there is none.</summary>
  public ref T Value {
    get
    {
      if (Unsafe.IsNullRef(ref _value)) {
        throw new InvalidOperationException("The optional component is absent.");
      }

      return ref _value;
    }
  }
}
