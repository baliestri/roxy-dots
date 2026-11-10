// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities;

/// <summary>Describes why a recorded command could not be applied.</summary>
public enum PlaybackError {
  None,
  InvalidEntity,
  EntityNotAlive,
  ComponentAlreadyPresent,
  ComponentAbsent,

  [SuppressMessage("ReSharper", "UnusedMember.Global",
    Justification = "Public playback contract; reported by command playback when preparation runs out of memory.")]
  ResourceExhausted,

  [SuppressMessage("ReSharper", "UnusedMember.Global",
    Justification = "Public playback contract; recorded by command playback before rethrowing unexpected failures.")]
  Unexpected
}
