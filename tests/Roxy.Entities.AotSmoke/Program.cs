// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;

namespace Roxy.Entities.AotSmoke;

internal static class Program {
  private static int Main() {
    try {
      if (Unsafe.SizeOf<Entity>() != 16) {
        throw new InvalidOperationException("Entity must occupy 16 bytes.");
      }

      StorageSmoke.Run();
      QueryCommandSmoke.Run();
      QueryOperationSmoke.Run();
      GeneratedSmoke.Run();
      SpawnSmoke.Run();
      ScheduleSmoke.Run();
      ExpressiveSmoke.Run();
      ParallelSmoke.Run();
      ConcurrentSmoke.Run();
      LookupSmoke.Run();
      BlueprintSmoke.Run();
      BufferSmoke.Run();
      CleanupSmoke.Run();
      CloneSmoke.Run();
      JobSmoke.Run();
      CollectionsSmoke.Run();
      SerializationSmoke.Run();
      MigrationSmoke.Run();
      HierarchySmoke.Run();
      Console.WriteLine(
        "Native storage, query, command, whole query, generated consumer, deferred creation, resource, schedule, expressive query, parallel system, concurrent group, component lookup, entity blueprint, buffer, cleanup component, clone, snapshot migration and hierarchy workflows passed.");
      return 0;
    }
    catch (Exception exception) {
      Console.Error.WriteLine(exception);
      return 1;
    }
  }
}
