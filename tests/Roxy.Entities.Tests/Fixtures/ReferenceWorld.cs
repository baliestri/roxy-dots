// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;

namespace Roxy.Entities.Tests.Fixtures;

internal sealed class ReferenceWorld {
  private readonly Dictionary<Entity, Row> _entities = [];

  internal IReadOnlyDictionary<Entity, Row> Entities => _entities;

  internal void Create(Entity entity) {
    if (_entities.ContainsKey(entity)) {
      throw new InvalidOperationException("Entity already exists.");
    }

    _entities.Add(entity, new Row());
  }

  internal void Destroy(Entity entity) {
    Require(entity);
    _entities.Remove(entity);
  }

  internal void AddPosition(Entity entity, Vector3 value) {
    var row = Require(entity);
    RequirePresence(row.HasPosition, false);
    row.Position = value;
    row.HasPosition = true;
  }

  internal void RemovePosition(Entity entity) {
    var row = Require(entity);
    RequirePresence(row.HasPosition, true);
    row.HasPosition = false;
  }

  internal void SetPosition(Entity entity, Vector3 value) {
    var row = Require(entity);
    RequirePresence(row.HasPosition, true);
    row.Position = value;
  }

  internal void AddVelocity(Entity entity, Vector3 value) {
    var row = Require(entity);
    RequirePresence(row.HasVelocity, false);
    row.Velocity = value;
    row.HasVelocity = true;
  }

  internal void RemoveVelocity(Entity entity) {
    var row = Require(entity);
    RequirePresence(row.HasVelocity, true);
    row.HasVelocity = false;
  }

  internal void AddHealth(Entity entity, int value) {
    var row = Require(entity);
    RequirePresence(row.HasHealth, false);
    row.Health = value;
    row.HasHealth = true;
  }

  internal void RemoveHealth(Entity entity) {
    var row = Require(entity);
    RequirePresence(row.HasHealth, true);
    row.HasHealth = false;
  }

  internal void SetHealth(Entity entity, int value) {
    var row = Require(entity);
    RequirePresence(row.HasHealth, true);
    row.Health = value;
  }

  internal void AddPlayer(Entity entity) {
    var row = Require(entity);
    RequirePresence(row.HasPlayer, false);
    row.HasPlayer = true;
  }

  internal void RemovePlayer(Entity entity) {
    var row = Require(entity);
    RequirePresence(row.HasPlayer, true);
    row.HasPlayer = false;
  }

  private Row Require(Entity entity) {
    if (!_entities.TryGetValue(entity, out var row)) {
      throw new InvalidOperationException("Entity is not alive.");
    }

    return row;
  }

  private static void RequirePresence(bool actual, bool expected) {
    if (actual != expected) {
      throw new InvalidOperationException(expected ? "Component is absent." : "Component already exists.");
    }
  }

  internal sealed class Row {
    internal bool HasPosition { get; set; }
    internal bool HasVelocity { get; set; }
    internal bool HasHealth { get; set; }
    internal bool HasPlayer { get; set; }
    internal Vector3 Position { get; set; }
    internal Vector3 Velocity { get; set; }
    internal int Health { get; set; }
  }
}
