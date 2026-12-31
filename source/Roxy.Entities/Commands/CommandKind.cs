// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Commands;

internal enum CommandKind : byte {
  // Those that add a component come first, because playback asks for them together.
  AddDefault,
  AddValue,
  AddBuffer,
  Remove,
  Set,
  Destroy,
  Create,
  Enable,
  Disable,
  SetBuffer,
  AppendToBuffer,
  Clone
}
