// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Registration;

namespace Roxy.Entities;

/// <summary>Registers concrete component types explicitly before closing a runtime.</summary>
public sealed class RuntimeBuilder {
  private readonly Dictionary<object, RegisteredComponent> _byType = new(ReferenceEqualityComparer.Instance);
  private readonly Dictionary<string, object> _resourceNames = new(StringComparer.Ordinal);
  private readonly Dictionary<object, RegisteredResource> _resourcesByType = new(ReferenceEqualityComparer.Instance);
  private bool _built;
  private WorkerPool? _workers;

  public RuntimeBuilder RegisterComponent<T>(string displayName) where T : unmanaged, IComponent
    => Register<T>(displayName, false);

  public RuntimeBuilder RegisterTag<T>(string displayName) where T : unmanaged, IComponent
    => Register<T>(displayName, true);

  /// <summary>
  ///   Registers an unmanaged resource type under a stable <paramref name="displayName" /> so snapshots can
  ///   persist and restore its value. Equivalent repeated registrations are idempotent; conflicting ones fail.
  /// </summary>
  public RuntimeBuilder RegisterResource<T>(string displayName) where T : unmanaged {
    ThrowIfBuilt();
    ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
    var key = ResourceKey<T>.Value;
    if (_resourcesByType.TryGetValue(key, out var existing)) {
      if (!string.Equals(existing.DisplayName, displayName, StringComparison.Ordinal)) {
        throw new InvalidOperationException("Conflicting resource registration.");
      }

      return this;
    }

    if (!_resourceNames.TryAdd(displayName, key)) {
      throw new InvalidOperationException("Conflicting resource registration.");
    }

    _resourcesByType.Add(key, RegisteredResource.Create<T>(displayName));
    return this;
  }

  /// <summary>
  ///   Runs the registrations of an explicitly chosen module. Equivalent repeated registrations are idempotent;
  ///   conflicting ones fail.
  /// </summary>
  public RuntimeBuilder AddModule<TModule>() where TModule : IModule {
    ThrowIfBuilt();
    TModule.Register(this);
    return this;
  }

  /// <summary>
  ///   Lends <paramref name="workers" /> to the runtime, which uses them to run parallel work in the Worlds it
  ///   creates. The runtime does not own the pool. Without this call, everything runs on the calling thread.
  ///   Calling it again replaces the pool.
  /// </summary>
  public RuntimeBuilder UseWorkers(WorkerPool workers) {
    ArgumentNullException.ThrowIfNull(workers);
    ThrowIfBuilt();
    _workers = workers;
    return this;
  }

  public Runtime Build() {
    ThrowIfBuilt();
    var runtime = new Runtime(new ComponentRegistry(_byType), _workers, new ResourceRegistry(_resourcesByType.Values));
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
