// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;

namespace Roxy.Entities.Tests.Registration;

public sealed class ModuleTests {
  [Fact]
  public void AddModule_registers_through_the_static_contract_and_is_idempotent() {
    var runtime = new RuntimeBuilder().AddModule<HandModule>().AddModule<HandModule>()
      .RegisterComponent<Position>("Position").Build();
    Assert.Equal(2, runtime.Components.Count);
    Assert.True(runtime.Components.Contains<Position>());
    Assert.True(runtime.Components.Contains<Player>());
    using var world = runtime.CreateWorld();
    var entity = world.Create();
    world.Add<Player>(entity);
    using var read = world.Read();
    Assert.True(read.Has<Player>(entity));
  }

  [Fact]
  public void Modules_compose_with_each_other_and_with_manual_registration() {
    var runtime = new RuntimeBuilder().AddModule<HandModule>().AddModule<OtherModule>()
      .RegisterComponent<Health>("Health").Build();
    Assert.Equal(4, runtime.Components.Count);
    Assert.True(runtime.Components.Contains<Velocity>());
    Assert.True(runtime.Components.Contains<Health>());
  }

  [Fact]
  public void Conflicting_manual_registration_and_closed_builder_fail() {
    Assert.Throws<InvalidOperationException>(() =>
      new RuntimeBuilder().AddModule<HandModule>().RegisterComponent<Position>("Other"));
    Assert.Throws<InvalidOperationException>(() =>
      new RuntimeBuilder().RegisterTag<Position>("Position").AddModule<HandModule>());
    var builder = new RuntimeBuilder();
    builder.Build();
    Assert.Throws<InvalidOperationException>(builder.AddModule<HandModule>);
  }

  [Fact]
  public void Declared_system_and_module_carry_the_contract_attributes() {
    var system = typeof(DeclaredSystem);
    Assert.True(typeof(ISystem).IsAssignableFrom(system));
    Assert.Single(system.GetCustomAttributes(typeof(SystemAttribute), false));
    Assert.Single(system.GetCustomAttributes(typeof(WithAllAttribute<Player>), false));
    Assert.Equal(2, system.GetCustomAttributes(false).Count(static attribute
      => attribute is WithAnyAttribute<Health> or WithAnyAttribute<Velocity>));
    Assert.Single(system.GetCustomAttributes(typeof(WithNoneAttribute<Constructed>), false));
    var execute = system.GetMethod(nameof(DeclaredSystem.Execute))!;
    var parameters = execute.GetParameters();
    Assert.False(parameters[0].IsDefined(typeof(InputAttribute), false));
    Assert.True(parameters[1].IsDefined(typeof(InputAttribute), false));
    var module = typeof(DeclaredModule);
    Assert.Single(module.GetCustomAttributes(typeof(ModuleAttribute), false));
    Assert.Single(module.GetCustomAttributes(typeof(RegistersAttribute<Value<int>>), false));
    var position = new Position(new Vector3(1));
    default(DeclaredSystem).Execute(ref position, new Health(2));
    Assert.Equal(3, position.Value.X);
  }

  [Fact]
  public void Declaration_attributes_target_only_their_contract_sites() {
    Assert.Equal(AttributeTargets.Struct, Usage<SystemAttribute>().ValidOn);
    Assert.Equal(AttributeTargets.Parameter, Usage<InputAttribute>().ValidOn);
    Assert.Equal(AttributeTargets.Struct, Usage<ModuleAttribute>().ValidOn);
    Assert.False(Usage<ModuleAttribute>().AllowMultiple);
    foreach (var usage in new[] {
               Usage<WithAllAttribute<Position>>(), Usage<WithAnyAttribute<Position>>(),
               Usage<WithNoneAttribute<Position>>(), Usage<RegistersAttribute<Position>>()
             }) {
      Assert.Equal(AttributeTargets.Struct, usage.ValidOn);
      Assert.True(usage.AllowMultiple);
    }

    Assert.True(typeof(ISystem).IsInterface);
  }

  private static AttributeUsageAttribute Usage<T>() where T : Attribute
    => (AttributeUsageAttribute)Attribute.GetCustomAttribute(typeof(T), typeof(AttributeUsageAttribute))!;

  private readonly struct HandModule : IModule {
    public static void Register(RuntimeBuilder builder)
      => builder.RegisterComponent<Position>("Position").RegisterTag<Player>("Player");
  }

  // The declaration surface a consumer writes; nothing is generated for it in this project.
  [System]
  [WithAll<Player>]
  [WithAny<Health>]
  [WithAny<Velocity>]
  [WithNone<Constructed>]
  private readonly struct DeclaredSystem : ISystem {
    public void Execute(ref Position position, [Input] in Health bonus)
      => position.Value.X += bonus.Value;
  }

  [Module]
  [Registers<Value<int>>]
  private readonly struct DeclaredModule;

  private readonly struct OtherModule : IModule {
    public static void Register(RuntimeBuilder builder)
      => builder.RegisterComponent<Velocity>("Velocity").RegisterComponent<Position>("Position");
  }
}
