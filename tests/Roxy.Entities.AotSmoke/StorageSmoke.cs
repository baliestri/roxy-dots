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
  }
}
