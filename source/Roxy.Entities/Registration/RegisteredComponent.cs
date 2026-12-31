// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Registration;

internal readonly record struct RegisteredComponent(
  Type Type,
  ComponentTypeId Id,
  int StorageSize,
  bool IsTag,
  string DisplayName
) : IRegisteredType {
  // Every structural change copies this struct. Both numbers are limited by the size of a chunk, and in 16 bits they fit
  // where the struct had room to spare.
  private readonly ushort _elementSize;
  private readonly ushort _inlineCapacity;

  /// <summary>What maps the handles inside a value on restore, or null when nothing was registered for the type.</summary>
  internal EntityReferenceMapping? References { get; init; }

  /// <summary>The size of one element of a buffer, or zero for anything else.</summary>
  internal int ElementSize {
    get => _elementSize;
    init => _elementSize = checked((ushort)value);
  }

  /// <summary>How many elements of a buffer a row holds.</summary>
  internal int InlineCapacity {
    get => _inlineCapacity;
    init => _inlineCapacity = checked((ushort)value);
  }

  /// <summary>Whether a row is one value of the type, which is not so for a tag or for a buffer.</summary>
  internal bool IsValue => !IsTag && !IsBuffer;

  /// <summary>
  ///   Whether the type implements <see cref="ICleanupComponent" />, so it stays when its entity is destroyed.
  /// </summary>
  internal bool IsCleanup { get; init; }

  /// <summary>
  ///   Whether the type implements <see cref="ILinkComponent" />, so the entities it names are cloned with the one that has
  ///   it.
  /// </summary>
  internal bool IsLink { get; init; }

  /// <summary>Whether each row is a buffer. <see cref="StorageSize" /> is then the header with the inline elements.</summary>
  public bool IsBuffer => _elementSize != 0;

  public int SavedSize => IsBuffer ? _elementSize : StorageSize;

  /// <summary>Whether the type implements <see cref="IEnableableComponent" />, which gives it a bit per row.</summary>
  public bool IsEnableable { get; init; }

  /// <summary>The hash of the type's fields given at registration, or zero when none was given.</summary>
  public ulong LayoutHash { get; init; }

  /// <summary>Whether the type is the tag that only the runtime registers, adds, and removes.</summary>
  // A comparison of two types known at compile time, so it costs nothing where it is asked.
  internal static bool IsReserved<T>() where T : unmanaged
    => typeof(T) == typeof(AwaitingCleanup);

  /// <summary>Refuses to add or remove the tag that belongs to the runtime.</summary>
  internal static void ThrowIfReserved<T>() where T : unmanaged {
    if (IsReserved<T>()) {
      throw new InvalidOperationException("Only the runtime adds and removes AwaitingCleanup.");
    }
  }

  /// <summary>The error of a member that takes one value of a component and was given a buffer.</summary>
  internal static InvalidOperationException BufferUsedAsValue()
    => new("The component is a buffer, not one value; use the members for buffers.");
}
