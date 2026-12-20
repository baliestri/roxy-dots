// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Dispatch;

internal interface IJobRunner {
  void ExecuteSingle(object storage, int slot, int count);

  void ExecuteRange(object storage, int slot, int start, int count);

  void Release(object storage, int slot);
}
