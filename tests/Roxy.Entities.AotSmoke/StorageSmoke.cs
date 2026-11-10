// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;

namespace Roxy.Entities.AotSmoke;

internal static class StorageSmoke {
  internal static void Run() {
    var runtime = new RuntimeBuilder()
      .RegisterComponent<SmokeComponents.Position>("Position")
      .RegisterComponent<SmokeComponents.Value<int>>("Value<int>")
      .RegisterTag<SmokeComponents.Player>("Player")
      .Build();

    if (runtime.Components.Count != 3 ||
        !runtime.Components.Contains<SmokeComponents.Position>() ||
        !runtime.Components.Contains<SmokeComponents.Value<int>>() ||
        !runtime.Components.Contains<SmokeComponents.Player>() ||
        runtime.Components.Contains<SmokeComponents.Value<long>>()) {
      throw new InvalidOperationException("Typed component registration failed.");
    }

    if (Unsafe.SizeOf<SmokeComponents.Position>() != 12 ||
        Unsafe.SizeOf<SmokeComponents.Value<int>>() != 4) {
      throw new InvalidOperationException("Concrete component sizes are incorrect.");
    }

    RunWorldLifecycle(runtime);
  }

  private static void RunWorldLifecycle(Runtime runtime) {
    using var first = runtime.CreateWorld();
    using var second = runtime.CreateWorld();
    if (first.Id == 0 ||
        first.Id == second.Id ||
        first.EntityCount != 0 ||
        first.GetStatistics() != new WorldStatistics(0, 0, 0, 1, 0, 0, 0, 0, 0)) {
      throw new InvalidOperationException("World identity or initial storage is incorrect.");
    }

    using var reader = first.Read();
    using var writer = second.Write();
    var rejected = false;
    try {
      first.Dispose();
    }
    catch (InvalidOperationException) {
      rejected = true;
    }

    if (!rejected ||
        first.EntityCount != 0) {
      throw new InvalidOperationException("Active access did not preserve the World lifetime.");
    }

    reader.Dispose();
    using (var exclusive = first.Write()) { }

    writer.Dispose();
    first.Dispose();
    first.Dispose();
    rejected = false;
    try {
      first.Read();
    }
    catch (ObjectDisposedException) {
      rejected = true;
    }

    if (!rejected ||
        first.Id == 0) {
      throw new InvalidOperationException("Disposed World access was not rejected.");
    }
  }
}
