// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Roxy.Entities.Registration;
using Roxy.Entities.Serialization;

namespace Roxy.Entities;

/// <summary>Registers concrete component types explicitly before closing a runtime.</summary>
public sealed partial class RuntimeBuilder {
  private readonly Dictionary<object, RegisteredComponent> _byType = new(ReferenceEqualityComparer.Instance);
  private readonly Dictionary<Type, EntityReferenceMapping> _references = [];
  private readonly Dictionary<string, object> _resourceNames = new(StringComparer.Ordinal);
  private readonly Dictionary<object, RegisteredResource> _resourcesByType = new(ReferenceEqualityComparer.Instance);
  private bool _built;
  private WorkerPool? _workers;

  /// <summary>
  ///   Registers a component without a layout hash. Snapshots match it by <paramref name="displayName" />. Equivalent
  ///   repeated registrations are idempotent; conflicting ones fail.
  /// </summary>
  public RuntimeBuilder RegisterComponent<T>(string displayName) where T : unmanaged, IComponent
    => Register<T>(displayName, false, 0);

  /// <summary>
  ///   Registers a component with a <paramref name="layoutHash" />: a value that changes whenever the meaning of
  ///   the type's bytes changes. Snapshots store it and refuse to restore a component whose hash differs. Modules
  ///   compute it from the type's fields; zero means no hash, which skips the check.
  /// </summary>
  public RuntimeBuilder RegisterComponent<T>(string displayName, ulong layoutHash) where T : unmanaged, IComponent
    => Register<T>(displayName, false, layoutHash);

  /// <summary>
  ///   Registers a tag, a component without data. Snapshots match it by <paramref name="displayName" />. Equivalent
  ///   repeated registrations are idempotent; conflicting ones fail.
  /// </summary>
  public RuntimeBuilder RegisterTag<T>(string displayName) where T : unmanaged, IComponent
    => Register<T>(displayName, true, 0);

  /// <summary>
  ///   Registers an unmanaged resource type under a stable <paramref name="displayName" /> so snapshots can
  ///   persist and restore its value. Equivalent repeated registrations are idempotent; conflicting ones fail.
  /// </summary>
  public RuntimeBuilder RegisterResource<T>(string displayName) where T : unmanaged
    => RegisterResource<T>(displayName, 0);

  /// <summary>
  ///   Registers a resource like <see cref="RegisterResource{T}(string)" />, with a <paramref name="layoutHash" />
  ///   that snapshots compare the way they do for components. Zero means no hash, which skips the check.
  /// </summary>
  public RuntimeBuilder RegisterResource<T>(string displayName, ulong layoutHash) where T : unmanaged {
    ThrowIfBuilt();
    ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
    var key = ResourceKey<T>.Value;
    if (_resourcesByType.TryGetValue(key, out var existing)) {
      if (!string.Equals(existing.DisplayName, displayName, StringComparison.Ordinal) ||
          !TryMergeLayoutHash(existing.LayoutHash, layoutHash, out var merged)) {
        throw new InvalidOperationException("Conflicting resource registration.");
      }

      if (merged != existing.LayoutHash) {
        _resourcesByType[key] = RegisteredResource.Create<T>(displayName, merged);
      }

      return this;
    }

    if (!_resourceNames.TryAdd(displayName, key)) {
      throw new InvalidOperationException("Conflicting resource registration.");
    }

    _resourcesByType.Add(key, RegisteredResource.Create<T>(displayName, layoutHash));
    return this;
  }

  /// <summary>
  ///   Tells snapshots how to map the <see cref="Entity" /> handles held by <typeparamref name="T" />, a component or a
  ///   resource, when a World is restored. Modules call it for the types they register. It may come before or after
  ///   the registration of the type, and mappers added for the same type all run, in order.
  /// </summary>
  public RuntimeBuilder MapEntityReferences<T>(EntityReferenceMapper<T> mapper) where T : unmanaged {
    ArgumentNullException.ThrowIfNull(mapper);
    ThrowIfBuilt();
    if (_references.TryGetValue(typeof(T), out var existing)) {
      ((TypedEntityReferenceMapping<T>)existing).Add(mapper);
    }
    else {
      _references.Add(typeof(T), new TypedEntityReferenceMapping<T>(mapper));
    }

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

  /// <summary>Creates the runtime and closes this builder, which accepts no further calls.</summary>
  public Runtime Build() {
    ThrowIfBuilt();
    // Mappers may be added before or after their type, so they are matched only now.
    var components = new Dictionary<object, RegisteredComponent>(_byType.Count, ReferenceEqualityComparer.Instance);
    foreach (var (key, component) in _byType)
      components.Add(key, component with { References = _references.GetValueOrDefault(component.Type) });
    var resources = _resourcesByType.Values.Select(resource
      => resource with { References = _references.GetValueOrDefault(resource.Type) });
    var runtime = new Runtime(new ComponentRegistry(components, _formerComponents), _workers,
      new ResourceRegistry(resources, _formerResources));
    _built = true;
    return runtime;
  }

  [SuppressMessage("ReSharper", "SuspiciousTypeConversion.Global",
    Justification = "Types that can be disabled are declared by applications, not by this library.")]
  private RuntimeBuilder Register<T>(string displayName, bool isTag, ulong layoutHash) where T : unmanaged, IComponent {
    ThrowIfBuilt();
    ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
    if (default(T) is IBufferElement) {
      throw new InvalidOperationException("A buffer element is registered with RegisterBuffer.");
    }

    var key = ComponentKey<T>.Value;
    var size = isTag ? 0 : Unsafe.SizeOf<T>();
    if (_byType.TryGetValue(key, out var existing)) {
      if (existing.IsTag != isTag ||
          existing.StorageSize != size ||
          !string.Equals(existing.DisplayName, displayName, StringComparison.Ordinal) ||
          !TryMergeLayoutHash(existing.LayoutHash, layoutHash, out var merged)) {
        throw new InvalidOperationException("Conflicting component registration.");
      }

      _byType[key] = existing with { LayoutHash = merged };
      return this;
    }

    var id = new ComponentTypeId(checked(_byType.Count + 1));
    // The interface is all that makes a type enableable; whoever registers it does nothing different.
    _byType.Add(key, new RegisteredComponent(typeof(T), id, size, isTag, displayName) {
      IsEnableable = default(T) is IEnableableComponent,
      LayoutHash = layoutHash
    });
    return this;
  }

  // A registration without a hash agrees with any hash; two different hashes for one type conflict.
  private static bool TryMergeLayoutHash(ulong existing, ulong added, out ulong merged) {
    merged = existing == 0 ? added : existing;
    return existing == 0 || added == 0 || existing == added;
  }

  private void ThrowIfBuilt() {
    if (_built) {
      throw new InvalidOperationException("Registry is already closed.");
    }
  }
}
