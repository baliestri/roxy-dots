// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Resources;

namespace Roxy.Entities.Registration;

internal readonly unsafe struct RegisteredResource : IRegisteredType {
  private readonly delegate*<ResourceStore, bool> _contains;
  private readonly delegate*<ResourceStore, byte*, int, bool> _tryCopy;
  private readonly delegate*<ResourceStore, byte*, int, void> _write;

  private RegisteredResource(Type type, string displayName, int storageSize, delegate*<ResourceStore, bool> contains,
    delegate*<ResourceStore, byte*, int, bool> tryCopy, delegate*<ResourceStore, byte*, int, void> write) {
    Type = type;
    DisplayName = displayName;
    StorageSize = storageSize;
    _contains = contains;
    _tryCopy = tryCopy;
    _write = write;
  }

  public Type Type { get; }

  public string DisplayName { get; }

  public int StorageSize { get; }

  /// <summary>The hash of the type's fields given at registration, or zero when none was given.</summary>
  public ulong LayoutHash { get; private init; }

  int IRegisteredType.SavedSize => StorageSize;

  bool IRegisteredType.IsTag => false;

  bool IRegisteredType.IsBuffer => false;

  bool IRegisteredType.IsEnableable => false;

  /// <summary>What maps the handles inside the value on restore, or null when nothing was registered for the type.</summary>
  internal EntityReferenceMapping? References { get; init; }

  internal static RegisteredResource Create<T>(string displayName, ulong layoutHash) where T : unmanaged
    => new(typeof(T), displayName, Unsafe.SizeOf<T>(), &ContainsImpl<T>, &TryCopyImpl<T>, &WriteImpl<T>) {
      LayoutHash = layoutHash
    };

  internal bool ExistsIn(ResourceStore store)
    => _contains(store);

  internal bool TryCopy(ResourceStore store, Span<byte> destination) {
    if (StorageSize == 0) {
      return _tryCopy(store, null, 0);
    }

    fixed (byte* pointer = destination) {
      return _tryCopy(store, pointer, destination.Length);
    }
  }

  internal void Write(ResourceStore store, ReadOnlySpan<byte> source) {
    if (StorageSize == 0) {
      _write(store, null, 0);
      return;
    }

    fixed (byte* pointer = source) {
      _write(store, pointer, source.Length);
    }
  }

  private static bool ContainsImpl<T>(ResourceStore store) where T : unmanaged
    => store.Contains<T>();

  private static bool TryCopyImpl<T>(ResourceStore store, byte* destination, int length) where T : unmanaged
    => store.TryCopyRaw<T>(destination, length);

  private static void WriteImpl<T>(ResourceStore store, byte* source, int length) where T : unmanaged
    => store.SetRaw<T>(source, length);
}
