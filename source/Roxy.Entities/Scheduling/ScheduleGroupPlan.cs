// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Scheduling;

/// <summary>One group as it will run: its systems in their final order, cut into consecutive batches.</summary>
/// <param name="Name">The name of the group.</param>
/// <param name="Entries">The systems, sorted.</param>
/// <param name="Batches">
///   The size of each batch, in order; they add up to the number of systems. A group that does not run
///   concurrently has a batch of one per system.
/// </param>
internal sealed record ScheduleGroupPlan(string Name, List<ScheduleEntry> Entries, int[] Batches);
