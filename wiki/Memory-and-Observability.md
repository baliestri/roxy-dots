# Memory and observability

## Chunks

- Component data lives in native memory, in structure-of-arrays chunks grouped by archetype.
- Chunks use fixed 16 KiB native payloads with 64-byte-aligned bases and column starts.
- Empty chunks are freed immediately.
- Compositions that cannot fit one entity in a payload are rejected rather than using larger payloads. A
  single component that is too large on its own is also reported at compile time
  ([ROXY0007](diagnostics/ROXY0007.md)).
- Each type that [can be disabled](Components-and-Storage.md#enabling-and-disabling) adds one bit column to the
  chunks of the archetypes that have it: one bit per entity, after the data columns. That lowers how many
  entities fit in those chunks. For example, an archetype with only such a tag holds 1,016 entities per chunk
  instead of 1,024. Archetypes without such a type keep their layout and capacity.
- A [buffer](Buffers.md) takes a header of 16 bytes and the room of its inline elements in the chunk of each entity.
  What does not fit is in a block of its own, outside the payload.
- Metadata such as archetypes, query plans, and command records is managed memory.
- Each chunk keeps one change version per data column, and one per tag that can be disabled: 8 bytes each, in
  managed memory. [Change filters](Queries.md#change-filters) compare them. Borrowing a write span stores one
  version per chunk and column, never one per row, and a traversal without a change filter compares nothing.

## Parallel traversal

- A [worker pool](Parallel-Systems.md#the-worker-pool) is managed memory and operating system threads the
  application owns. A World holds a reference to it and nothing more.
- Each prepared query keeps a list of the chunks its last parallel traversal selected: one managed array, empty
  until the first parallel traversal, grown when a traversal selects more chunks than any before it, and
  cleared after each one. Each parallel runner also keeps one object with its copies of the system, the inputs,
  and the resources.
- A World whose buffers are recorded into by parallel runs or by [concurrent groups](Schedules.md#concurrent-groups)
  keeps sets of internal command buffers: a run takes a set, with one buffer per thread or per system of a
  batch, and returns it when it ends, so runs at the same time never share one. Sets are created when first
  needed and reused. They grow like any buffer, keep their capacity, are emptied after each run, and are
  released with the World. They appear in no statistics: a command is counted when it reaches the buffer the
  run was given.
- The buffer the calling thread records into keeps room for everything a parallel run recorded, so it can hold
  a whole run however the threads share the chunks next time, including when the pool is busy and the calling
  thread does all of it. That costs, at most, the memory of one run more than the buffers of the threads need.
- A concurrent group keeps one reusable object for running its batches. While a batch runs, the World keeps,
  for each held acquisition, the query it is for and the resources it used, in arrays reused from one batch to
  the next.

## Changes through a query

- [Changing every entity](Queries.md#changing-every-entity) of a query allocates the chunks they move to before it frees
  the ones they leave. At its peak, the entities that move take twice their memory.
- A World keeps the lists such a change uses: the chunks it found and the rows it reserved. They are managed arrays,
  empty until the first change, emptied after each one, and as long as the largest change so far needed.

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
- prepared query traversal over several chunks, with typed access and with column handles, including
  traversals with a change filter and with row checks for components that can be disabled;
- generated system runners, with and without resources, with optional components, with lookups, with a change
  filter, and over components that can be disabled;
- finding components of other entities through a lookup, in sequential and parallel traversals;
- parallel traversal of a query and parallel system runners, with and without workers, including the ones that
  record commands into a buffer with capacity, measured on the calling thread; what the worker threads
  allocate is not measured;
- reading, changing, and growing [buffers](Buffers.md), through scopes and in parallel traversals, measured on the calling
  thread;
- reading and writing a resource through a scope;
- reading and setting whether a component is enabled through a scope;
- recording into reserved command buffer capacity, including creations, commands on deferred entities,
  [references to them](Command-Buffers.md#referring-to-a-deferred-entity), and enabling or disabling;
- `Set` playback and enabling or disabling playback on existing entities;
- playback that creates entities [with their components in one step](Command-Buffers.md#creating-with-components-in-one-step),
  into chunks with room;
- creating entities from a [blueprint](Components-and-Storage.md#creating-with-components), one by one or many at once,
  into chunks with room, and many at once with buffers;
- [cloning](Cloning.md) an entity, with and without others that belong to it, one by one, many at once, and with commands,
  into chunks with room;
- recording and playing back [commands that add, replace, or extend buffers](Buffers.md#creating-and-changing-with-commands),
  into chunks with room;
- counting the entities of a query and finding the only one;
- adding and removing a component or a [buffer](Buffers.md) through a [query](Queries.md#changing-every-entity), into
  chunks with room;
- destroying entities with [cleanup components](Cleanup-Components.md) and removing these, directly and with commands,
  into chunks with room;
- a run of the [transform system](Hierarchies.md) when nothing changed, when transforms did, and when a few entities are
  attached or detached, into chunks with room;
- scheduling and completing [jobs](Jobs.md) of every kind, with dependencies, measured on the calling thread;
- creating, filling, and disposing [native collections](Native-Collections.md) allocated from an arena, including
  disposal scheduled after a job;
- writing a [snapshot](Snapshots.md) into a reused `IBufferWriter<byte>`.

Query traversal and `Set` playback are also checked for no native allocation.

That is not a claim about every operation: structural changes, expanding buffers, and structural playback can
allocate.

## Statistics

`World.GetStatistics()` returns a snapshot by value, built from maintained counters:

- live entities, allocated slots and pages;
- `AwaitingCleanupCount`: destroyed entities that still have [cleanup components](Cleanup-Components.md), which are not
  in the count of live ones;
- archetypes and chunks;
- active, retained, and peak native payload bytes, and payload growth events;
- `QueryPlanCount`, `QueryBindingCount`, and `QueryGrowthEvents`;
- `CommandsRecorded` and `CommandsExecuted`, cumulative across every buffer of the World;
- `ResourceCount` and `ResourceBytes`: the resources the World holds and the bytes of their values, counted
  apart from the payload bytes above;
- `BufferBlockCount` and `BufferBytes`: the [buffers](Buffers.md) with their elements outside the chunk and the bytes
  allocated for them, also apart from the payload bytes.

`CommandBuffer.GetStatistics()` reports recorded count, capacities, payload bytes, buffer growth, and
cumulative recorded and applied totals. Buffer arrays are managed memory and never count as native payload.

These are not exact managed-heap or system-allocator overhead measurements. Read World statistics before
disposal; storage diagnostics are unavailable afterward.
