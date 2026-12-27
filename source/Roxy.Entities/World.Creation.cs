// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Access;
using Roxy.Entities.Commands;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

public sealed partial class World {
  /// <summary>
  ///   Creates the entity of the creation recorded at <paramref name="index" /> together with the components recorded
  ///   right after it, under an already active structural token. Returns how many commands that applied. Zero means
  ///   that nothing was applied, because nothing can be joined to the creation or because joining it failed; the
  ///   commands are then applied one by one, which decides what is reported.
  /// </summary>
  internal int CreateRecorded(AccessToken token, CommandStorage commands, int index, out Entity entity) {
    EnsureAlive();
    _access.EnsureActive(token, AccessKind.Structural);
    entity = default;
    var commitStarted = false;
    try {
      var following = commands.RecordsFrom(index + 1);
      var set = FindRecordedSet(following, commands.RecordsFrom(index)[0].Deferred);
      if (set.Count == 0) {
        return 0;
      }

      var plan = _creations.Prepare(set);
      var additions = following[..set.Count];
      if (!CanWrite(plan, additions)) {
        return 0;
      }

      using var append = _chunks.PrepareAppend(plan.Destination);
      var slot = _entities.Reserve();
      // Nothing from here on allocates or fails.
      commitStarted = true;
      WriteRecorded(plan, additions, commands, append);
      foreach (var column in plan.Destination.Layout.EnableColumns)
        append.Chunk.SetEnabled(column, append.Row, true);

      entity = new Entity(Id, slot.Index, slot.Generation);
      append.Publish(entity);
      append.Chunk.StampAll(ChangeVersion);
      _entities.Publish(slot, new EntityLocation(append.Chunk.Id, checked((uint)append.Row)));
      return set.Count + 1;
    }
    catch (Exception) when (!commitStarted) {
      return 0;
    }
  }

  // The components added to the created entity, up to the first command that is anything else. A component the set
  // already has ends it too, so that the command fails on its own.
  private CreationSet FindRecordedSet(ReadOnlySpan<CommandRecord> following, int deferred) {
    var set = _creations.Empty;
    foreach (ref readonly var record in following) {
      if (record.Deferred != deferred ||
          record.Kind is not (CommandKind.AddDefault or CommandKind.AddValue) ||
          _creations.Extend(set, record.Component) is not { } extended) {
        break;
      }

      set = extended;
    }

    return set;
  }

  private static bool CanWrite(CreationPlan plan, ReadOnlySpan<CommandRecord> additions) {
    var columns = plan.Columns;
    for (var index = 0; index < additions.Length; index++) {
      var supplied = additions[index].Kind == CommandKind.AddValue;
      if (additions[index].PayloadLength != (supplied ? columns[index].Size : 0) ||
          supplied && columns[index].Size == 0) {
        return false;
      }
    }

    return true;
  }

  private static unsafe void WriteRecorded(CreationPlan plan, ReadOnlySpan<CommandRecord> additions,
    CommandStorage commands, AppendReservation append) {
    var columns = plan.Columns;
    for (var index = 0; index < additions.Length; index++) {
      var column = columns[index];
      if (column.Size == 0) {
        continue;
      }

      var address = (void*)(append.Chunk.Payload.Address + column.Offset + append.Row * column.Size);
      // The payload is not cleared between uses, so a component without a value is written too.
      if (additions[index].Kind == CommandKind.AddValue) {
        commands.GetPayload(in additions[index]).CopyTo(new Span<byte>(address, column.Size));
      }
      else {
        NativeMemory.Clear(address, (nuint)column.Size);
      }
    }
  }
}
