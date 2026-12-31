// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Storage;

namespace Roxy.Entities;

/// <summary>
///   Creates entities that start with a whole set of components, directly in their final archetype. It is made by
///   <see cref="World.Blueprint" />, does not change, and can be used any number of times while its World is alive.
/// </summary>
public sealed class EntityBlueprint {
  private readonly World _owner;
  private readonly CreationTemplate _template;

  internal EntityBlueprint(World owner, CreationTemplate template) {
    _owner = owner;
    _template = template;
  }

  /// <summary>
  ///   Creates an entity with the components of this blueprint and their default values. Fails while any access is
  ///   active.
  /// </summary>
  public Entity Create() {
    var token = _owner.AcquireCreation();
    try {
      return _owner.CreateUnderAccess(token, _template).Entity;
    }
    finally {
      _owner.Release(token);
    }
  }

  /// <summary>
  ///   Creates an entity whose <typeparamref name="T1" /> has the given value instead of its default. Fails, creating
  ///   nothing, for a tag, for a component outside this blueprint, and while any access is active.
  /// </summary>
  public Entity Create<T1>(in T1 value1) where T1 : unmanaged, IComponent {
    var token = _owner.AcquireCreation();
    try {
      // The value may alias a World column; copy it before any storage changes.
      var first = value1;
      var column1 = RequireColumn<T1>();
      var row = _owner.CreateUnderAccess(token, _template);
      row.Write(column1, in first);
      return row.Entity;
    }
    finally {
      _owner.Release(token);
    }
  }

  /// <summary>
  ///   Creates an entity with two given values instead of the defaults of their components. Fails, creating nothing,
  ///   for a tag, for a component outside this blueprint, for two values of one type, and while any access is active.
  /// </summary>
  public Entity Create<T1, T2>(in T1 value1, in T2 value2)
    where T1 : unmanaged, IComponent where T2 : unmanaged, IComponent {
    var token = _owner.AcquireCreation();
    try {
      var first = value1;
      var second = value2;
      var column1 = RequireColumn<T1>();
      var column2 = RequireColumn<T2>();
      RequireDistinct([column1.Index], column2, nameof(value2));
      var row = _owner.CreateUnderAccess(token, _template);
      row.Write(column1, in first);
      row.Write(column2, in second);
      return row.Entity;
    }
    finally {
      _owner.Release(token);
    }
  }

  /// <summary>
  ///   Creates an entity with three given values instead of the defaults of their components. Fails, creating nothing,
  ///   for a tag, for a component outside this blueprint, for two values of one type, and while any access is active.
  /// </summary>
  public Entity Create<T1, T2, T3>(in T1 value1, in T2 value2, in T3 value3) where T1 : unmanaged, IComponent
    where T2 : unmanaged, IComponent
    where T3 : unmanaged, IComponent {
    var token = _owner.AcquireCreation();
    try {
      var first = value1;
      var second = value2;
      var third = value3;
      var column1 = RequireColumn<T1>();
      var column2 = RequireColumn<T2>();
      var column3 = RequireColumn<T3>();
      RequireDistinct([column1.Index], column2, nameof(value2));
      RequireDistinct([column1.Index, column2.Index], column3, nameof(value3));
      var row = _owner.CreateUnderAccess(token, _template);
      row.Write(column1, in first);
      row.Write(column2, in second);
      row.Write(column3, in third);
      return row.Entity;
    }
    finally {
      _owner.Release(token);
    }
  }

  /// <summary>
  ///   Creates an entity with four given values instead of the defaults of their components. Fails, creating nothing,
  ///   for a tag, for a component outside this blueprint, for two values of one type, and while any access is active.
  /// </summary>
  public Entity Create<T1, T2, T3, T4>(in T1 value1, in T2 value2, in T3 value3, in T4 value4)
    where T1 : unmanaged, IComponent
    where T2 : unmanaged, IComponent
    where T3 : unmanaged, IComponent
    where T4 : unmanaged, IComponent {
    var token = _owner.AcquireCreation();
    try {
      var first = value1;
      var second = value2;
      var third = value3;
      var fourth = value4;
      var column1 = RequireColumn<T1>();
      var column2 = RequireColumn<T2>();
      var column3 = RequireColumn<T3>();
      var column4 = RequireColumn<T4>();
      RequireDistinct([column1.Index], column2, nameof(value2));
      RequireDistinct([column1.Index, column2.Index], column3, nameof(value3));
      RequireDistinct([column1.Index, column2.Index, column3.Index], column4, nameof(value4));
      var row = _owner.CreateUnderAccess(token, _template);
      row.Write(column1, in first);
      row.Write(column2, in second);
      row.Write(column3, in third);
      row.Write(column4, in fourth);
      return row.Entity;
    }
    finally {
      _owner.Release(token);
    }
  }

  /// <summary>
  ///   Creates <paramref name="count" /> entities with the default values of this blueprint, or none when it fails.
  ///   They exist when this returns. The scope shows them chunk by chunk, to give them other values, and holds
  ///   exclusive access to the World until it is disposed. Fails while any access is active.
  /// </summary>
  public BlueprintScope CreateMany(int count)
    => new(_owner, _owner.CreateMany(_template, count));

  private ColumnLayout RequireColumn<T>() where T : unmanaged, IComponent
    => _template.Destination.RequireValueColumn(_owner.ResolveQueryComponent<T>());

  private static void RequireDistinct(ReadOnlySpan<int> earlier, ColumnLayout column, string parameter) {
    if (earlier.Contains(column.Index)) {
      throw new ArgumentException("A component can be given only one value.", parameter);
    }
  }
}
