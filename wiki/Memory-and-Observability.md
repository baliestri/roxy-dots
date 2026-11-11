# Memory and observability

## Chunks

- Component data lives in native memory, in structure-of-arrays chunks grouped by archetype.
- Chunks use fixed 16 KiB native payloads with 64-byte-aligned bases and column starts.
- Empty chunks are freed immediately.
- Compositions that cannot fit one entity in a payload are rejected rather than using larger payloads. A
  single component that is too large on its own is also reported at compile time
  ([ROXY0007](diagnostics/ROXY0007.md)).
- Metadata such as archetypes, query plans, and command records is managed memory.

## Resources

- Each [resource](Resources.md) is one native allocation of its own, aligned to 64 bytes and owned by the
  World. It is not part of any chunk.
- The allocation is freed when the resource is removed and when the World is disposed. Replacing a value writes
  over the same allocation.

## Allocation

Structural preparation may grow managed metadata and allocate native payloads; neither `Create` nor migration
has a universal zero-allocation or constant-latency guarantee.

Tests measure zero managed allocation, after warm-up, for:

- scoped access through `World.Read()` and `World.Write()`;
- prepared query traversal over several chunks, with typed access and with column handles;
- generated system runners, with and without resources;
- reading and writing a resource through a scope;
- recording into reserved command buffer capacity, including creations and commands on deferred entities;
- `Set` playback on existing entities.

Query traversal and `Set` playback are also checked for no native allocation.

That is not a claim about every operation: structural changes, expanding buffers, and structural playback can
allocate.

## Statistics

`World.GetStatistics()` returns a snapshot by value, built from maintained counters:

- live entities, allocated slots and pages;
- archetypes and chunks;
- active, retained, and peak native payload bytes, and payload growth events;
- `QueryPlanCount`, `QueryBindingCount`, and `QueryGrowthEvents`;
- `CommandsRecorded` and `CommandsExecuted`, cumulative across every buffer of the World;
- `ResourceCount` and `ResourceBytes`: the resources the World holds and the bytes of their values, counted
  apart from the payload bytes above.

`CommandBuffer.GetStatistics()` reports recorded count, capacities, payload bytes, buffer growth, and
cumulative recorded and applied totals. Buffer arrays are managed memory and never count as native payload.

These are not exact managed-heap or system-allocator overhead measurements. Read World statistics before
disposal; storage diagnostics are unavailable afterward.
