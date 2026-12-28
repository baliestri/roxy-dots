// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Memory;
using Roxy.Entities.Serialization;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Buffers;

/// <summary>Exercises buffers through scopes, chunks, handles, and lookups.</summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Every delegate runs before the method that creates it returns and disposes what it captures.")]
public sealed class BufferAccessTests {
  // Enough chunks for a parallel traversal to wake a worker.
  private const int MANY = 12_000;
  private const int WORKERS = 3;

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Chunks_hand_out_the_buffers_of_their_rows(bool byHandle) {
    using var world = CreateBufferRuntime().CreateWorld();
    var entities = CreateMany(world);
    var writes = world.Query().Write<Item>().Read<Health>().Prepare();
    var written = writes.Buffers<Item>();
    using (var scope = writes.Write()) {
      foreach (var chunk in scope) {
        var health = chunk.Read<Health>();
        var before = byHandle ? chunk.ReadBuffers(written) : chunk.ReadBuffers<Item>();
        var buffers = byHandle ? chunk.WriteBuffers(written) : chunk.WriteBuffers<Item>();
        Assert.Equal(chunk.Count, buffers.Count);
        Assert.Equal(chunk.Count, before.Count);
        for (var row = 0; row < buffers.Count; row++) {
          Assert.Equal(health[row].Value % 7, before[row].Length);
          buffers[row].Add(new Item(health[row].Value % 7));
        }
      }
    }

    var reads = world.Query().Read<Item>().Prepare();
    var read = reads.Buffers<Item>();
    var visited = 0;
    using (var scope = reads.Read()) {
      foreach (var chunk in scope) {
        var buffers = byHandle ? chunk.ReadBuffers(read) : chunk.ReadBuffers<Item>();
        for (var row = 0; row < buffers.Count; row++) {
          Assert.Equal(Items(buffers[row].Length), buffers[row].AsReadOnlySpan());
          visited++;
        }
      }
    }

    Assert.Equal(MANY, visited);
    Assert.Throws<ArgumentOutOfRangeException>(() => ReadRow(reads, static _ => -1));
    Assert.Throws<ArgumentOutOfRangeException>(() => ReadRow(reads, static count => count));
    Assert.Throws<ArgumentOutOfRangeException>(()
      => ThroughWrite(writes, static chunk => chunk.WriteBuffers<Item>()[chunk.Count].Clear()));
    AssertGrownByOne(world, entities);
  }

  [Fact]
  public void Members_that_take_one_value_refuse_a_buffer() {
    using var world = CreateBufferRuntime().CreateWorld();
    var entity = world.Create();
    var target = world.Create();
    world.Add<Item>(entity);
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    var blueprint = world.Blueprint().Add<Item>().Prepare();

    Refuse(() => world.Add(target, new Item(1)));
    Refuse(() => commands.Add(target, new Item(1)));
    Refuse(() => commands.Add(deferred, new Item(1)));
    Refuse(() => commands.Set(entity, new Item(1)));
    Refuse(() => world.Blueprint().Add(new Item(1)));
    Refuse(() => blueprint.Create(new Item(1)));
    Refuse(() => blueprint.Create(new Item(1), new Outside(1)));
    Refuse(() =>
    {
      using var scope = blueprint.CreateMany(1);
      foreach (var chunk in scope) chunk.Write<Item>();
    });
    Refuse(() =>
    {
      using var scope = world.Read();
      return scope.Get<Item>(entity).Value;
    });
    Refuse(() =>
    {
      using var scope = world.Write();
      return scope.Get<Item>(entity).Value;
    });
    Refuse(() =>
    {
      using var scope = world.Write();
      scope.Set(entity, new Item(1));
    });

    Assert.Equal(1, world.GetStatistics().CommandsRecorded);
    world.ValidateInvariants();
  }

  [Fact]
  public void Queries_do_not_hand_out_a_buffer_as_a_column_of_values() {
    using var world = CreateBufferRuntime().CreateWorld();
    world.Add<Item>(world.Create());
    var query = world.Query().Write<Item>().Prepare();
    var reads = world.Query().Read<Item>().ReadLookup<Item>().Prepare();
    var lookups = world.Query().WriteLookup<Item>().Prepare();

    Refuse(() => world.Query().OptionalRead<Item>());
    Refuse(() => world.Query().OptionalWrite<Item>());
    Refuse(() => query.Column<Item>());
    Refuse(() => reads.Lookup<Item>());
    RefuseInWrite(query, static chunk => chunk.Read<Item>());
    RefuseInWrite(query, static chunk => chunk.Write<Item>());
    RefuseInWrite(query, static chunk => chunk.TryRead<Item>(out var _));
    RefuseInWrite(query, static chunk => chunk.TryWrite<Item>(out var _));
    RefuseInRead(reads, static chunk => chunk.Read<Item>());
    RefuseInRead(reads, static chunk => chunk.TryRead<Item>(out var _));
    RefuseInRead(reads, static chunk => chunk.ReadLookup<Item>());
    RefuseInWrite(lookups, static chunk => chunk.ReadLookup<Item>());
    RefuseInWrite(lookups, static chunk => chunk.WriteLookup<Item>());
  }

  [Fact]
  public void Filters_and_presence_work_as_for_any_component() {
    using var world = CreateBufferRuntime().CreateWorld();
    var with = world.Create();
    world.Add<Item>(with);
    var without = world.Create();
    world.Add(without, new Health(1));

    Assert.Equal([with], Select(world.Query().All<Item>().Prepare()));
    Assert.Equal([without], Select(world.Query().None<Item>().All<Health>().Prepare()));
    Assert.Equal([with], Select(world.Query().Any<Item>().Any<Player>().Prepare()));
    using var read = world.Read();
    Assert.True(read.Has<Item>(with));
    Assert.False(read.Has<Item>(without));
    Assert.Throws<InvalidOperationException>(() => GetLength(world, without));
    Assert.Throws<InvalidOperationException>(() => GetLength(world, default));
  }

  [Fact]
  public void Undeclared_access_and_foreign_handles_are_refused() {
    using var world = CreateBufferRuntime().CreateWorld();
    var entity = world.Create();
    world.Add<Item>(entity);
    world.Add<Outside>(entity);
    var reads = world.Query().Read<Item>().ReadLookup<Outside>().Prepare();
    var writes = world.Query().Write<Outside>().Read<Item>().Prepare();
    var foreign = world.Query().Read<Item>().ReadLookup<Outside>().All<Outside>().Prepare();

    Assert.Throws<InvalidOperationException>(() => reads.Buffers<Outside>());
    Assert.Throws<InvalidOperationException>(() => reads.BufferLookup<Item>());
    ThrowsInRead(reads, static chunk => chunk.ReadBuffers<Outside>());
    ThrowsInRead(reads, chunk => chunk.ReadBuffers(foreign.Buffers<Item>()));
    ThrowsInRead(reads, static chunk => chunk.ReadBuffers(default(QueryBuffers<Item>)));
    ThrowsInRead(reads, static chunk => chunk.ReadBufferLookup<Item>());
    ThrowsInRead(reads, chunk => chunk.ReadBufferLookup(foreign.BufferLookup<Outside>()));
    ThrowsInWrite(writes, static chunk => chunk.WriteBuffers<Item>());
    ThrowsInWrite(writes, chunk => chunk.WriteBuffers(writes.Buffers<Item>()));
    ThrowsInWrite(writes, static chunk => chunk.WriteBufferLookup<Item>());
  }

  [Fact]
  public void Borrowing_for_writing_is_a_change_and_reading_is_not() {
    using var world = CreateBufferRuntime().CreateWorld();
    var entity = world.Create();
    world.AddBuffer(entity, Items(2));
    var watcher = world.Query().Changed<Item>().Prepare();
    var writer = world.Query().Write<Item>().Prepare();
    var lookup = world.Query().All<Item>().WriteLookup<Item>().Prepare();
    Assert.Single(Select(watcher));
    Assert.Empty(Select(watcher));

    using (var read = world.Read()) {
      Assert.Equal(2, read.GetBuffer<Item>(entity).Length);
    }

    ThroughWrite(writer, static chunk => Assert.Equal(2, chunk.ReadBuffers<Item>()[0].Length));
    ThroughWrite(lookup, chunk => Assert.True(chunk.WriteBufferLookup<Item>().Has(entity)));
    ThroughWrite(lookup, static chunk => Assert.False(chunk.WriteBufferLookup<Item>().TryFind(default, out var _)));
    Assert.Empty(Select(watcher));

    using (var write = world.Write()) {
      write.GetBuffer<Item>(entity);
    }

    Assert.Single(Select(watcher));
    ThroughWrite(writer, static chunk => chunk.WriteBuffers<Item>());
    Assert.Single(Select(watcher));
    ThroughWrite(writer, chunk => chunk.WriteBuffers(writer.Buffers<Item>()));
    Assert.Single(Select(watcher));
    ThroughWrite(lookup, chunk => Assert.True(chunk.WriteBufferLookup<Item>().TryFind(entity, out var _)));
    Assert.Single(Select(watcher));
    Assert.Empty(Select(watcher));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Lookups_reach_the_buffers_of_any_entity(bool byHandle) {
    using var world = CreateBufferRuntime().CreateWorld();
    using var other = CreateBufferRuntime().CreateWorld();
    var source = world.Create();
    world.Add(source, new Health(1));
    var inline = world.Create();
    world.AddBuffer(inline, Items(2));
    var outside = world.Create();
    world.AddBuffer(outside, Items(20));
    world.Add<Player>(outside);
    var destroyed = world.Create();
    world.AddBuffer(destroyed, Items(2));
    world.Destroy(destroyed);
    var stranger = other.Create();
    other.AddBuffer(stranger, Items(2));
    var writes = world.Query().All<Health>().WriteLookup<Item>().Prepare();
    ThroughWrite(writes, chunk =>
    {
      var items = byHandle ? chunk.WriteBufferLookup(writes.BufferLookup<Item>()) : chunk.WriteBufferLookup<Item>();
      foreach (var target in new[] { inline, outside }) {
        Assert.True(items.Has(target));
        Assert.True(items.TryFind(target, out var buffer));
        buffer.Add(new Item(buffer.Length));
      }

      foreach (var target in new[] { source, destroyed, stranger, default }) {
        Assert.False(items.Has(target));
        Assert.False(items.TryFind(target, out var _));
      }
    });

    var reads = world.Query().All<Health>().ReadLookup<Item>().Prepare();
    ThroughRead(reads, chunk =>
    {
      var items = byHandle ? chunk.ReadBufferLookup(reads.BufferLookup<Item>()) : chunk.ReadBufferLookup<Item>();
      Assert.True(items.TryFind(inline, out var first));
      Assert.Equal(Items(3), first.AsReadOnlySpan());
      Assert.True(items.TryFind(outside, out var second));
      Assert.Equal(Items(21), second.AsReadOnlySpan());
      foreach (var target in new[] { source, destroyed, stranger, default }) {
        Assert.False(items.Has(target));
        Assert.False(items.TryFind(target, out var _));
      }
    });
    world.ValidateInvariants();
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_query_that_writes_through_a_lookup_also_reads_through_it(bool byHandle) {
    using var world = CreateBufferRuntime().CreateWorld();
    var entity = world.Create();
    world.AddBuffer(entity, Items(20));
    var query = world.Query().All<Item>().WriteLookup<Item>().Prepare();

    ThroughWrite(query, chunk =>
    {
      var items = byHandle ? chunk.ReadBufferLookup(query.BufferLookup<Item>()) : chunk.ReadBufferLookup<Item>();
      Assert.True(items.TryFind(entity, out var buffer));
      Assert.Equal(Items(20), buffer.AsReadOnlySpan());
    });
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_parallel_traversal_grows_the_buffers_of_its_rows(bool withWorkers) {
    var allocator = new ExclusiveAllocator();
    using var pool = new WorkerPool(WORKERS);
    var builder = CreateBuilder();
    using var world = (withWorkers ? builder.UseWorkers(pool) : builder).Build().CreateWorld(allocator);
    var entities = CreateMany(world);
    var query = world.Query().Write<Item>().Prepare();
    // With workers, no thread starts before another one is there, so that they do allocate together.
    using var together = new Barrier(withWorkers ? 2 : 1);
    var work = new AppendWork(query.Buffers<Item>(), 40, together);

    using (var scope = query.Write()) {
      allocator.Watch();
      scope.ForEachParallel(work);
    }

    using (var read = world.Read()) {
      for (var index = 0; index < MANY; index++)
        Assert.Equal(Items(index % 7 + 40), read.GetBuffer<Item>(entities[index]).AsReadOnlySpan());
    }

    world.ValidateInvariants();
    Assert.False(allocator.WasShared);
    var lookup = world.Query().WriteLookup<Item>().Prepare();
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = lookup.Write();
      scope.ForEachParallel(work);
    });
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Reading_writing_and_growing_allocate_no_managed_memory(bool withWorkers) {
    using var pool = new WorkerPool(WORKERS);
    var builder = CreateBuilder();
    using var world = (withWorkers ? builder.UseWorkers(pool) : builder).Build().CreateWorld();
    var entities = CreateMany(world);
    var query = world.Query().Write<Item>().ReadLookup<Outside>().Prepare();
    var grow = new AppendWork(query.Buffers<Item>(), 40);
    var shrink = new ShrinkWork(query.Buffers<Item>());
    var sum = 0;
    for (var round = 0; round < 3; round++) sum += Round();

    var before = AllocationMeasurement.Start();
    for (var round = 0; round < 3; round++) sum += Round();
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0, allocated);
    Assert.Equal(6 * Items(40).Sum(static item => item.Value), sum);

    int Round() {
      using (var scope = query.Write()) {
        scope.ForEachParallel(shrink);
      }

      using (var scope = query.Write()) {
        scope.ForEachParallel(grow);
      }

      using (var write = world.Write()) {
        var buffer = write.GetBuffer<Item>(entities[3]);
        buffer[0] = new Item(0);
        buffer.RemoveAt(buffer.Length - 1);
        buffer.Add(new Item(39));
      }

      var total = 0;
      using var read = world.Read();
      foreach (ref readonly var item in read.GetBuffer<Item>(entities[3]).AsReadOnlySpan()) total += item.Value;
      return total;
    }
  }

  [Fact]
  public void A_snapshot_is_not_written_with_the_addresses_of_buffers() {
    using var world = CreateBufferRuntime().CreateWorld();
    var entity = world.Create();
    world.Add<Item>(entity);
    var destination = new ArrayBufferWriter<byte>();

    Assert.Throws<InvalidOperationException>(() => WorldSnapshot.Write(world, destination));
    Assert.Equal(0, destination.WrittenCount);

    world.Remove<Item>(entity);
    WorldSnapshot.Write(world, destination);
  }

  [Fact]
  public void A_component_of_a_snapshot_does_not_become_a_buffer() {
    using var source = new RuntimeBuilder().RegisterComponent<Value<Entity>>("Row").Build().CreateWorld();
    source.Add(source.Create(), new Value<Entity>(new Entity(1, 2, 3)));
    var destination = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(source, destination);
    // A row of this buffer has the size of the component that was saved under its name.
    using var target = new RuntimeBuilder().RegisterBuffer<Item>("Row", inlineCapacity: 0).Build().CreateWorld();

    Refuse(() => WorldSnapshot.Read(target, destination.WrittenSpan));
  }

  private static Entity[] CreateMany(World world) {
    var entities = new Entity[MANY];
    for (var index = 0; index < MANY; index++) {
      entities[index] = world.Create();
      world.AddBuffer(entities[index], Items(index % 7));
      world.Add(entities[index], new Health(index));
    }

    return entities;
  }

  private static void AssertGrownByOne(World world, Entity[] entities) {
    using var read = world.Read();
    for (var index = 0; index < entities.Length; index++)
      Assert.Equal(Items(index % 7 + 1), read.GetBuffer<Item>(entities[index]).AsReadOnlySpan());
    world.ValidateInvariants();
  }

  private static void ReadRow(PreparedQuery query, Func<int, int> choose)
    => ThroughRead(query, chunk => _ = chunk.ReadBuffers<Item>()[choose(chunk.Count)].Length);

  private static int GetLength(World world, Entity entity) {
    using var read = world.Read();
    return read.GetBuffer<Item>(entity).Length;
  }

  private static List<Entity> Select(PreparedQuery query) {
    var selected = new List<Entity>();
    using var scope = query.Read();
    foreach (var chunk in scope) selected.AddRange(chunk.Entities);
    return selected;
  }

  private static void Refuse(Action action)
    => Assert.Contains("buffer", Assert.Throws<InvalidOperationException>(action).Message, StringComparison.Ordinal);

  private static void Refuse(Func<object?> action)
    => Assert.Contains("buffer", Assert.Throws<InvalidOperationException>(action).Message, StringComparison.Ordinal);

  private static void RefuseInRead(PreparedQuery query, ReadAction action)
    => Refuse(() => ThroughRead(query, action));

  private static void RefuseInWrite(PreparedQuery query, WriteAction action)
    => Refuse(() => ThroughWrite(query, action));

  private static void ThrowsInRead(PreparedQuery query, ReadAction action)
    => Assert.Throws<InvalidOperationException>(() => ThroughRead(query, action));

  private static void ThrowsInWrite(PreparedQuery query, WriteAction action)
    => Assert.Throws<InvalidOperationException>(() => ThroughWrite(query, action));

  private static void ThroughRead(PreparedQuery query, ReadAction action) {
    var visited = false;
    using var scope = query.Read();
    foreach (var chunk in scope) {
      visited = true;
      action(chunk);
    }

    Assert.True(visited);
  }

  private static void ThroughWrite(PreparedQuery query, WriteAction action) {
    var visited = false;
    using var scope = query.Write();
    foreach (var chunk in scope) {
      visited = true;
      action(chunk);
    }

    Assert.True(visited);
  }

  private delegate void ReadAction(QueryReadChunk chunk);

  private delegate void WriteAction(QueryWriteChunk chunk);

  private sealed class AppendWork(QueryBuffers<Item> handle, int count, Barrier? together = null) : IWriteChunkWork {
    private int _started;

    public void Execute(QueryWriteChunk chunk) {
      if (together is not null &&
          Interlocked.Increment(ref _started) <= together.ParticipantCount) {
        Assert.True(together.SignalAndWait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
      }

      var buffers = chunk.WriteBuffers(handle);
      for (var row = 0; row < buffers.Count; row++) {
        var buffer = buffers[row];
        for (var index = 0; index < count; index++) buffer.Add(new Item(buffer.Length));
      }
    }
  }

  private sealed class ShrinkWork(QueryBuffers<Item> handle) : IWriteChunkWork {
    public void Execute(QueryWriteChunk chunk) {
      var buffers = chunk.WriteBuffers(handle);
      for (var row = 0; row < buffers.Count; row++) {
        buffers[row].Clear();
        buffers[row].TrimExcess();
      }
    }
  }

  /// <summary>Notices when two threads are inside it at the same time.</summary>
  private sealed class ExclusiveAllocator : INativeAllocator {
    // How many calls still wait a little for another thread to come in.
    private int _delays;
    private int _inside;
    private int _shared;

    internal bool WasShared => Volatile.Read(ref _shared) != 0;

    public nint Allocate(nuint bytes, nuint alignment) {
      Enter();
      var address = AlignedNativeAllocator.Shared.Allocate(bytes, alignment);
      Interlocked.Decrement(ref _inside);
      return address;
    }

    public void Free(nint address) {
      Enter();
      AlignedNativeAllocator.Shared.Free(address);
      Interlocked.Decrement(ref _inside);
    }

    internal void Watch()
      => _delays = 50;

    private void Enter() {
      if (Interlocked.Increment(ref _inside) != 1) {
        Interlocked.Exchange(ref _shared, 1);
      }

      if (Interlocked.Decrement(ref _delays) >= 0) {
        Thread.Sleep(1);
      }
    }
  }
}
