// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;

namespace Roxy.Entities.AotSmoke;

internal static class Program {
  private static int Main() {
    if (Unsafe.SizeOf<Entity>() == 16) {
      return 0;
    }

    Console.Error.WriteLine("Entity must occupy 16 bytes.");
    return 1;
  }
}
