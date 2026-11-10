// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

public sealed partial class World {
  public WorldStatistics GetStatistics() {
    EnsureAlive();
    return new WorldStatistics(_entities.AliveCount, _entities.AllocatedSlotCount, _entities.PageCount,
      _archetypes.Count, _chunks.Count, _chunks.ActivePayloadBytes, 0, _chunks.PeakPayloadBytes, _chunks.GrowthEvents);
  }
}
