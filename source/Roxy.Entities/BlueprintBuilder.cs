// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

/// <summary>
///   A mutable, World-bound description of the components new entities start with. Preparation creates an independent
///   <see cref="EntityBlueprint" />.
/// </summary>
public sealed class BlueprintBuilder {
  private readonly List<TemplateComponent> _components = [];
  private readonly World _owner;

  internal BlueprintBuilder(World owner)
    => _owner = owner;

  /// <summary>
  ///   Adds <typeparamref name="T" /> with its data set to zero bytes, or adds a tag. One that can be disabled starts
  ///   enabled. Fails when the blueprint already has it.
  /// </summary>
  public BlueprintBuilder Add<T>() where T : unmanaged, IComponent {
    RegisteredComponent.ThrowIfReserved<T>();
    return AddCore(_owner.ResolveQueryComponent<T>(), null, true);
  }

  /// <summary>
  ///   Adds <typeparamref name="T" /> with a value that entities start with unless they are given another one. One that
  ///   can be disabled starts enabled. Tags are rejected. Fails when the blueprint already has the component.
  /// </summary>
  public BlueprintBuilder Add<T>(in T value) where T : unmanaged, IComponent
    => AddValue(in value, true);

  /// <summary>Like <see cref="Add{T}()" />, but the component starts disabled.</summary>
  public BlueprintBuilder AddDisabled<T>() where T : unmanaged, IEnableableComponent
    => AddCore(_owner.ResolveQueryComponent<T>(), null, false);

  /// <summary>Like <see cref="Add{T}(in T)" />, but the component starts disabled.</summary>
  public BlueprintBuilder AddDisabled<T>(in T value) where T : unmanaged, IEnableableComponent
    => AddValue(in value, false);

  /// <summary>
  ///   Adds a buffer that starts with a copy of <paramref name="elements" />. Fails when the blueprint already has it.
  ///   <see cref="Add{T}()" /> adds an empty one.
  /// </summary>
  public BlueprintBuilder AddBuffer<T>(ReadOnlySpan<T> elements) where T : unmanaged, IBufferElement
    => AddCore(_owner.ResolveQueryComponent<T>(),
      elements.IsEmpty ? null : MemoryMarshal.AsBytes(elements).ToArray(), true);

  /// <summary>
  ///   Creates a blueprint with what was added so far. Later changes to this builder do not affect it. Fails while any
  ///   access is active, and when one entity with these components does not fit in a chunk.
  /// </summary>
  public EntityBlueprint Prepare()
    => _owner.PrepareBlueprint(CollectionsMarshal.AsSpan(_components));

  private BlueprintBuilder AddValue<T>(in T value, bool enabled) where T : unmanaged, IComponent {
    var component = _owner.ResolveUnbuffered<T>();
    if (component.IsTag) {
      throw new InvalidOperationException("Tags have no data storage.");
    }

    return AddCore(component, MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in value, 1)).ToArray(), enabled);
  }

  private BlueprintBuilder AddCore(RegisteredComponent component, byte[]? value, bool enabled) {
    foreach (var existing in _components)
      if (existing.Component.Id == component.Id) {
        throw new InvalidOperationException("Component is already part of the blueprint.");
      }

    _components.Add(new TemplateComponent(component, value, enabled));
    return this;
  }
}
