// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Registration;

internal readonly record struct RegisteredComponent(
  ComponentTypeId Id,
  int StorageSize,
  bool IsTag,
  string DisplayName
);
