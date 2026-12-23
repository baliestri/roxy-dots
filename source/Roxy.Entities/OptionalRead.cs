// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;

namespace Roxy.Entities;

/// <summary>
///   A read-only reference to a component an entity may or may not have. As a parameter of <c>Execute</c> it
///   declares optional access: the system also runs for entities without the component, and
///   <see cref="HasValue" /> tells the two cases apart. The default value has no value.
/// </summary>
public readonly ref struct OptionalRead<T> where T : unmanaged, IComponent {
  private readonly ref readonly T _value;

  /// <summary>Wraps a component that is present. The reference must outlive this value.</summary>
  public OptionalRead(ref readonly T value)
    => _value = ref value;

  /// <summary>Whether the entity has the component.</summary>
  public bool HasValue => !Unsafe.IsNullRef(in _value);

  /// <summary>The component itself, not a copy. Fails when there is none.</summary>
  public ref readonly T Value {
    get
    {
      if (Unsafe.IsNullRef(in _value)) {
        throw new InvalidOperationException("The optional component is absent.");
      }

      return ref _value;
    }
  }
}
