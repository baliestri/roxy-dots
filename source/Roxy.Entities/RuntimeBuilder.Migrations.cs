// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;
using Roxy.Entities.Serialization;

namespace Roxy.Entities;

public sealed partial class RuntimeBuilder {
  private readonly FormerNames _formerComponents = new("component");
  private readonly FormerNames _formerResources = new("resource");

  /// <summary>
  ///   Restores components and tags that older snapshots saved as <paramref name="formerName" /> as
  ///   <typeparamref name="T" />, whose fields did not change. It may come before or after the registration of the type.
  /// </summary>
  public RuntimeBuilder RenameComponent<T>(string formerName) where T : unmanaged, IComponent
    => AddFormerComponent<T>(formerName, new FormerType(typeof(T), null, 0, false));

  /// <summary>Does what <see cref="RenameComponent{T}" /> does, for a resource.</summary>
  public RuntimeBuilder RenameResource<T>(string formerName) where T : unmanaged
    => AddFormerType(_formerResources, formerName, new FormerType(typeof(T), null, 0, false));

  /// <summary>
  ///   Restores components that older snapshots saved as <paramref name="formerName" /> with the fields of
  ///   <typeparamref name="TOld" />, converting each value to <typeparamref name="TCurrent" />. It may come before or
  ///   after the registration of the current type.
  /// </summary>
  /// <param name="formerName">The display name in those snapshots, which may still be the current one.</param>
  /// <param name="layoutHash">
  ///   The hash the component was registered with then. Zero means it is unknown, so only the size is compared.
  /// </param>
  /// <param name="withoutHash">
  ///   Whether a snapshot without a hash holds the old type when its size fits more than one.
  /// </param>
  public RuntimeBuilder MigrateComponent<TOld, TCurrent>(string formerName, ulong layoutHash, bool withoutHash = false)
    where TOld : unmanaged, IMigratesTo<TCurrent> where TCurrent : unmanaged, IComponent
    => AddFormerComponent<TCurrent>(formerName,
      new FormerType(typeof(TCurrent), new TypedValueConversion<TOld, TCurrent>(), layoutHash, withoutHash));

  /// <summary>Does what <see cref="MigrateComponent{TOld,TCurrent}" /> does, for a resource.</summary>
  /// <param name="formerName">The display name in those snapshots, which may still be the current one.</param>
  /// <param name="layoutHash">
  ///   The hash the resource was registered with then. Zero means it is unknown, so only the size is compared.
  /// </param>
  /// <param name="withoutHash">
  ///   Whether a snapshot without a hash holds the old type when its size fits more than one.
  /// </param>
  public RuntimeBuilder MigrateResource<TOld, TCurrent>(string formerName, ulong layoutHash, bool withoutHash = false)
    where TOld : unmanaged, IMigratesTo<TCurrent> where TCurrent : unmanaged
    => AddFormerType(_formerResources, formerName,
      new FormerType(typeof(TCurrent), new TypedValueConversion<TOld, TCurrent>(), layoutHash, withoutHash));

  /// <summary>
  ///   Skips the components and tags that older snapshots saved as <paramref name="formerName" />. Their entities are
  ///   restored without them. The name can no longer belong to a component of this runtime.
  /// </summary>
  public RuntimeBuilder DropComponent(string formerName) {
    ThrowIfBuilt();
    // Without the tag, the entities it marks would be restored alive.
    ThrowIfReserved<int>(formerName);
    _formerComponents.Drop(formerName);
    return this;
  }

  /// <summary>Does what <see cref="DropComponent" /> does, for a resource.</summary>
  public RuntimeBuilder DropResource(string formerName) {
    ThrowIfBuilt();
    _formerResources.Drop(formerName);
    return this;
  }

  private RuntimeBuilder AddFormerComponent<T>(string formerName, in FormerType type) where T : unmanaged, IComponent {
    ThrowIfReserved<T>(formerName);
    return AddFormerType(_formerComponents, formerName, in type);
  }

  private RuntimeBuilder AddFormerType(FormerNames names, string formerName, in FormerType type) {
    ThrowIfBuilt();
    names.Add(formerName, in type);
    return this;
  }
}
