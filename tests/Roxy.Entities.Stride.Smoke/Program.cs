// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Stride.Smoke;

using var smoke = new SmokeGame();
smoke.Run();
if (smoke.Failure is { } failure) {
  Console.Error.WriteLine($"Stride smoke failed: {failure}");
  return 1;
}

Console.WriteLine($"Stride smoke passed on {Environment.Version}.");
return 0;
