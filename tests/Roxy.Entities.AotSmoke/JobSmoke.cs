// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.AotSmoke;

internal static class JobSmoke {
  internal static void Run() {
    using var pool = new WorkerPool(2);
    var values = new int[64];

    var init = new InitJob { Values = values }.Schedule(pool, values.Length, 16);
    var scale = new ScaleBatchJob { Values = values, Factor = 3 }.Schedule(pool, values.Length, 16, init);
    var sum = new SumJob { Values = values, Result = new int[1] };
    var sumHandle = sum.Schedule(pool, scale);
    JobHandle.CombineDependencies(scale, sumHandle).Complete();

    if (sum.Result[0] != 64 * 63 / 2 * 3) {
      throw new InvalidOperationException($"Unexpected job checksum: {sum.Result[0]}.");
    }
  }

  private struct InitJob : IJobParallelFor {
    public int[] Values;

    public void Execute(int index)
      => Values[index] = index;
  }

  private struct ScaleBatchJob : IJobParallelForBatch {
    public int[] Values;
    public int Factor;

    public void Execute(int startIndex, int count) {
      for (var index = 0; index < count; index++) Values[startIndex + index] *= Factor;
    }
  }

  private struct SumJob : IJob {
    public int[] Values;
    public int[] Result;

    public void Execute() {
      var total = 0;
      foreach (var value in Values) total += value;
      Result[0] = total;
    }
  }
}
