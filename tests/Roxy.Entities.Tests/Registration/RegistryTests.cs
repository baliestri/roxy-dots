// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Tests.Registration;

public sealed class RegistryTests {
  [Fact]
  public void Registries_resolve_ids_locally_and_freeze_builders() {
    var builder = new RuntimeBuilder()
      .RegisterComponent<Position>(nameof(Position))
      .RegisterComponent<Velocity>(nameof(Velocity));
    var first = builder.Build();
    var second = new RuntimeBuilder()
      .RegisterComponent<Velocity>(nameof(Velocity))
      .RegisterComponent<Position>(nameof(Position))
      .Build();

    Assert.NotSame(first.Components, second.Components);
    Assert.Equal(1, first.Components.Resolve<Position>().Id.Value);
    Assert.Equal(2, second.Components.Resolve<Position>().Id.Value);
    Assert.Equal(first.Components.Resolve<Position>(), first.Components.Resolve(new ComponentTypeId(1)));
    Assert.Equal(second.Components.Resolve<Velocity>(), second.Components.Resolve(new ComponentTypeId(1)));
    Assert.Equal(12, first.Components.Resolve<Position>().StorageSize);
    Assert.Throws<InvalidOperationException>(() => builder.RegisterTag<Player>(nameof(Player)));
    Assert.Equal(2, first.Components.Count);
    Assert.False(first.Components.Contains<Player>());
  }

  [Fact]
  public void Tags_have_zero_storage_and_closed_generics_are_distinct() {
    var runtime = new RuntimeBuilder()
      .RegisterTag<Player>(nameof(Player))
      .RegisterComponent<Value<int>>("Value<int>")
      .RegisterComponent<Value<float>>("Value<float>")
      .Build();

    Assert.Equal(3, runtime.Components.Count);
    Assert.True(runtime.Components.Contains<Player>());
    Assert.True(runtime.Components.Resolve<Player>().IsTag);
    Assert.Equal(0, runtime.Components.Resolve<Player>().StorageSize);
    Assert.NotEqual(runtime.Components.Resolve<Value<int>>().Id, runtime.Components.Resolve<Value<float>>().Id);
    Assert.Equal(4, runtime.Components.Resolve<Value<int>>().StorageSize);
    Assert.Equal(4, runtime.Components.Resolve<Value<float>>().StorageSize);
    Assert.False(runtime.Components.Contains<Value<long>>());
    Assert.Throws<InvalidOperationException>(() => runtime.Components.Resolve<Value<long>>());
  }

  [Fact]
  public void Closed_generic_ids_and_presence_are_local_to_each_registry() {
    var first = new RuntimeBuilder()
      .RegisterComponent<Value<int>>("Integer")
      .RegisterComponent<Value<long>>("Long")
      .Build();
    var second = new RuntimeBuilder()
      .RegisterComponent<Value<float>>("Float")
      .RegisterComponent<Value<int>>("Other integer")
      .Build();

    Assert.Equal(1, first.Components.Resolve<Value<int>>().Id.Value);
    Assert.Equal(2, second.Components.Resolve<Value<int>>().Id.Value);
    Assert.Equal("Integer", first.Components.Resolve<Value<int>>().DisplayName);
    Assert.Equal("Other integer", second.Components.Resolve<Value<int>>().DisplayName);
    Assert.False(first.Components.Contains<Value<float>>());
    Assert.False(second.Components.Contains<Value<long>>());
    Assert.Equal(8, first.Components.Resolve<Value<long>>().StorageSize);
  }

  [Fact]
  public void Shared_fixture_registers_exactly_the_six_basic_types_with_dense_ids() {
    var registry = CreateRuntime().Components;

    Assert.Equal(6, registry.Count);
    AssertMetadata<Position>(registry, 1, 12, false, nameof(Position));
    AssertMetadata<Velocity>(registry, 2, 12, false, nameof(Velocity));
    AssertMetadata<Health>(registry, 3, 4, false, nameof(Health));
    AssertMetadata<Player>(registry, 4, 0, true, nameof(Player));
    AssertMetadata<Constructed>(registry, 5, 4, false, nameof(Constructed));
    AssertMetadata<Oversized>(registry, 6, 16384, false, nameof(Oversized));
    Assert.False(registry.Contains<Value<int>>());
    Assert.Equal(4, Unsafe.SizeOf<ComponentTypeId>());
    Assert.Equal(0, default(ComponentTypeId).Value);
  }

  [Fact]
  public void Empty_registry_can_be_built_and_rejects_resolution() {
    var registry = new RuntimeBuilder().Build().Components;

    Assert.Equal(0, registry.Count);
    Assert.False(registry.Contains<Position>());
    Assert.Throws<InvalidOperationException>(() => registry.Resolve<Position>());
    Assert.Throws<ArgumentOutOfRangeException>(() => registry.Resolve(default));
    Assert.Throws<ArgumentOutOfRangeException>(() => registry.Resolve(new ComponentTypeId(1)));
  }

  [Fact]
  public void Unregistered_types_are_rejected_even_if_registered_elsewhere() {
    var registered = CreateRuntime().Components;
    var registry = new RuntimeBuilder().RegisterComponent<Health>(nameof(Health)).Build().Components;

    Assert.True(registered.Contains<Position>());
    Assert.False(registry.Contains<Position>());
    Assert.False(registry.Contains<Player>());
    Assert.Throws<InvalidOperationException>(() => registry.Resolve<Position>());
    Assert.Throws<InvalidOperationException>(() => registry.Resolve<Player>());
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Equivalent_registration_is_idempotent_and_preserves_dense_ids(bool isTag) {
    var builder = new RuntimeBuilder();
    Assert.Same(builder, RegisterPosition(builder, isTag, "Position"));
    Assert.Same(builder, RegisterPosition(builder, isTag, "Position"));
    var registry = builder.RegisterComponent<Health>(nameof(Health)).Build().Components;

    Assert.Equal(2, registry.Count);
    AssertMetadata<Position>(registry, 1, isTag ? 0 : 12, isTag, "Position");
    Assert.Equal(2, registry.Resolve<Health>().Id.Value);
  }

  [Theory]
  [InlineData(false, true, "Position")]
  [InlineData(true, false, "Position")]
  [InlineData(false, false, "position")]
  [InlineData(true, true, "Position ")]
  public void Conflicting_registration_fails_without_replacing_metadata(bool firstTag, bool secondTag,
    string secondName) {
    var builder = RegisterPosition(new RuntimeBuilder(), firstTag, "Position");

    Assert.Throws<InvalidOperationException>(() => RegisterPosition(builder, secondTag, secondName));
    var registry = builder.RegisterComponent<Health>(nameof(Health)).Build().Components;

    Assert.Equal(2, registry.Count);
    AssertMetadata<Position>(registry, 1, firstTag ? 0 : 12, firstTag, "Position");
    Assert.Equal(2, registry.Resolve<Health>().Id.Value);
  }

  [Theory]
  [InlineData(false, "")]
  [InlineData(false, " ")]
  [InlineData(false, "\t\r\n")]
  [InlineData(true, "")]
  [InlineData(true, " ")]
  [InlineData(true, "\t\r\n")]
  public void Empty_or_whitespace_names_fail_without_consuming_an_id(bool isTag, string name) {
    var builder = new RuntimeBuilder();

    Assert.Throws<ArgumentException>(() => RegisterPosition(builder, isTag, name));
    var registry = RegisterPosition(builder, isTag, "Position").Build().Components;

    Assert.Equal(1, registry.Count);
    Assert.Equal(1, registry.Resolve<Position>().Id.Value);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Null_names_are_rejected(bool isTag) {
    var builder = new RuntimeBuilder();

    Assert.Throws<ArgumentNullException>(() => RegisterPosition(builder, isTag, null!));
    Assert.Equal(0, builder.Build().Components.Count);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Build_closes_both_registration_paths_and_cannot_be_repeated(bool empty) {
    var builder = new RuntimeBuilder();
    if (!empty) {
      builder.RegisterComponent<Position>(nameof(Position));
    }

    var registry = builder.Build().Components;

    Assert.Throws<InvalidOperationException>(builder.Build);
    Assert.Throws<InvalidOperationException>(() => builder.RegisterComponent<Position>(nameof(Position)));
    Assert.Throws<InvalidOperationException>(() => builder.RegisterTag<Player>(nameof(Player)));
    Assert.Throws<InvalidOperationException>(() => builder.RegisterComponent<Health>(" "));
    Assert.Equal(empty ? 0 : 1, registry.Count);
    Assert.Equal(!empty, registry.Contains<Position>());
  }

  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  [InlineData(int.MinValue)]
  [InlineData(7)]
  [InlineData(int.MaxValue)]
  public void Zero_negative_and_out_of_range_ids_are_rejected(int value) {
    var registry = CreateRuntime().Components;

    Assert.Throws<ArgumentOutOfRangeException>(() => registry.Resolve(new ComponentTypeId(value)));
  }

  [Fact]
  public void Component_keys_are_only_shared_type_keys_not_registry_ids() {
    Assert.Same(ComponentKey<Position>.Value, ComponentKey<Position>.Value);
    Assert.NotSame(ComponentKey<Position>.Value, ComponentKey<Velocity>.Value);
    Assert.NotSame(ComponentKey<Value<int>>.Value, ComponentKey<Value<float>>.Value);
  }

  [Fact]
  public void Snapshot_owns_its_collections_and_indexes_by_id_not_enumeration_order() {
    var position = new RegisteredComponent(typeof(Position), new ComponentTypeId(1), 12, false, nameof(Position));
    var velocity = new RegisteredComponent(typeof(Velocity), new ComponentTypeId(2), 12, false, nameof(Velocity));
    var registrations = new Dictionary<object, RegisteredComponent>(ReferenceEqualityComparer.Instance) {
      [ComponentKey<Velocity>.Value] = velocity,
      [ComponentKey<Position>.Value] = position
    };
    var registry = new ComponentRegistry(registrations);

    registrations.Clear();
    registrations.Add(ComponentKey<Player>.Value,
      new RegisteredComponent(typeof(Player), new ComponentTypeId(1), 0, true, "Player"));

    Assert.Equal(2, registry.Count);
    Assert.Equal(position, registry.Resolve<Position>());
    Assert.Equal(velocity, registry.Resolve<Velocity>());
    Assert.Equal(position, registry.Resolve(new ComponentTypeId(1)));
    Assert.Equal(velocity, registry.Resolve(new ComponentTypeId(2)));
    Assert.False(registry.Contains<Player>());
  }

  [Fact]
  public void Empty_data_is_not_inferred_as_a_tag() {
    var registry = new RuntimeBuilder().RegisterComponent<Player>("Empty data").Build().Components;

    AssertMetadata<Player>(registry, 1, Unsafe.SizeOf<Player>(), false, "Empty data");
  }

  private static RuntimeBuilder RegisterPosition(RuntimeBuilder builder, bool isTag, string displayName)
    => isTag ? builder.RegisterTag<Position>(displayName) : builder.RegisterComponent<Position>(displayName);

  private static void AssertMetadata<T>(ComponentRegistry registry, int id, int size, bool isTag, string name)
    where T : unmanaged, IComponent {
    var metadata = registry.Resolve<T>();

    Assert.True(registry.Contains<T>());
    Assert.Equal(id, metadata.Id.Value);
    Assert.Equal(size, metadata.StorageSize);
    Assert.Equal(isTag, metadata.IsTag);
    Assert.Equal(name, metadata.DisplayName);
    Assert.Equal(metadata, registry.Resolve(new ComponentTypeId(id)));
  }
}
