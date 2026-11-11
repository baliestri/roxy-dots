// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Registration;

namespace Roxy.Entities;

/// <summary>Registers concrete component types explicitly before closing a runtime.</summary>
public sealed class RuntimeBuilder {
  private readonly Dictionary<object, RegisteredComponent> _byType = new(ReferenceEqualityComparer.Instance);
  private bool _built;

  public RuntimeBuilder RegisterComponent<T>(string displayName) where T : unmanaged, IComponent
    => Register<T>(displayName, false);

  public RuntimeBuilder RegisterTag<T>(string displayName) where T : unmanaged, IComponent
    => Register<T>(displayName, true);

  /// <summary>
  ///   Runs the registrations of an explicitly chosen module. Equivalent repeated registrations are idempotent;
  ///   conflicting ones fail.
  /// </summary>
  public RuntimeBuilder AddModule<TModule>() where TModule : IModule {
    ThrowIfBuilt();
    TModule.Register(this);
    return this;
  }

  public Runtime Build() {
    ThrowIfBuilt();
    var runtime = new Runtime(new ComponentRegistry(_byType));
    _built = true;
    return runtime;
  }

  private RuntimeBuilder Register<T>(string displayName, bool isTag) where T : unmanaged, IComponent {
    ThrowIfBuilt();
    ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
    var key = ComponentKey<T>.Value;
    var size = isTag ? 0 : Unsafe.SizeOf<T>();
    if (_byType.TryGetValue(key, out var existing)) {
      if (existing.IsTag != isTag ||
          existing.StorageSize != size ||
          !string.Equals(existing.DisplayName, displayName, StringComparison.Ordinal)) {
        throw new InvalidOperationException("Conflicting component registration.");
      }

      return this;
    }

    var id = new ComponentTypeId(checked(_byType.Count + 1));
    // The interface is all that makes a type enableable; whoever registers it does nothing different.
    _byType.Add(key, new RegisteredComponent(id, size, isTag, displayName) {
      IsEnableable = default(T) is IEnableableComponent
    });
    return this;
  }

  private void ThrowIfBuilt() {
    if (_built) {
      throw new InvalidOperationException("Registry is already closed.");
    }
  }
}
