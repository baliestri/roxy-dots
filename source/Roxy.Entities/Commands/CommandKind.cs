// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Commands;

internal enum CommandKind {
  AddDefault,
  AddValue,
  Remove,
  Set,
  Destroy,
  Create,
  Enable,
  Disable
}
