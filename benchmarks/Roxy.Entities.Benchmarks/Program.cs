// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Benchmarks;

internal static class Program {
  private static int Main(string[] args) {
    if (args.Length > 1 ||
        args.Length == 1 && !string.Equals(args[0], "--quick", StringComparison.Ordinal)) {
      Console.Error.WriteLine("Usage: Roxy.Entities.Benchmarks [--quick]");
      return 2;
    }

    var quick = args.Length == 1;
    try {
      PrintContext(quick);
      QueryBenchmarks.Run(quick);
      StorageBenchmarks.Run(quick);
      CleanupBenchmarks.Run(quick);
      QueryOperationBenchmarks.Run(quick);
      CommandBenchmarks.Run(quick);
      CreationBenchmarks.Run(quick);
      BufferBenchmarks.Run(quick);
      BufferCreationBenchmarks.Run(quick);
      CloneBenchmarks.Run(quick);
      ScheduleBenchmarks.Run(quick);
      ParallelBenchmarks.Run(quick);
      JobBenchmarks.Run(quick);
      CollectionBenchmarks.Run(quick);
      SnapshotBenchmarks.Run(quick);
      HierarchyBenchmarks.Run(quick);
      Console.WriteLine("All benchmark checksums and final states matched.");
      return 0;
    }
    catch (Exception exception) {
      Console.Error.WriteLine(exception);
      return 1;
    }
  }

  /// <summary>Quick mode keeps two samples for CI smoke runs; the normal mode keeps seven after three warmups.</summary>
  internal static int Samples(bool quick)
    => quick ? 2 : 7;

  private static void PrintContext(bool quick) {
#if DEBUG
    const string CONFIGURATION = "Debug (timings are not representative)";
#else
    const string CONFIGURATION = "Release";
#endif
    var cpu = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ??
              "not available portably; describe it alongside the results";
    Console.WriteLine(FormattableString.Invariant($"runtime={RuntimeInformation.FrameworkDescription}"));
    Console.WriteLine(FormattableString.Invariant(
      $"os={RuntimeInformation.OSDescription}; arch={RuntimeInformation.ProcessArchitecture}"));
    Console.WriteLine(FormattableString.Invariant($"cpu={cpu}; logical processors={Environment.ProcessorCount}"));
    Console.WriteLine(FormattableString.Invariant(
      $"configuration={CONFIGURATION}; mode={(quick ? "quick" : "full")}; samples={Samples(quick)}"));
    Console.WriteLine(FormattableString.Invariant(
      $"tiered compilation={AppContext.TryGetSwitch("System.Runtime.TieredCompilation", out var tiered) && tiered}"));
    Console.WriteLine(FormattableString.Invariant(
      $"position+velocity chunk capacity={BenchmarkComponents.PositionVelocityCapacity}"));
  }
}
