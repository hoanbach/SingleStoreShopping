using Supermarket.Core.Events;

namespace Supermarket.Tests.Outbox;

public sealed class EventIdDeduplicatorTests
{
    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void TryMarkSeenDetectsDuplicatesAndRejectsEmptyGuid()
    {
        var now = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        var dedup = new EventIdDeduplicator(maxCapacity: 1000, ttl: TimeSpan.FromMinutes(30), utcNow: () => now);
        var id = Guid.NewGuid();

        Xunit.Assert.Throws<ArgumentException>(() => dedup.TryMarkSeen(Guid.Empty));
        Xunit.Assert.True(dedup.TryMarkSeen(id));
        Xunit.Assert.False(dedup.TryMarkSeen(id));
        Xunit.Assert.Equal(1, dedup.Count);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void ExpiredEntriesArePrunedAfterTtl()
    {
        var now = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        var dedup = new EventIdDeduplicator(maxCapacity: 100, ttl: TimeSpan.FromMinutes(30), utcNow: () => now);
        var id = Guid.NewGuid();

        Xunit.Assert.True(dedup.TryMarkSeen(id));
        now = now.AddMinutes(29);
        Xunit.Assert.False(dedup.TryMarkSeen(id));

        // Đủ TTL 30 phút -> hết hạn và được chấp nhận lại.
        now = now.AddMinutes(1);
        Xunit.Assert.Equal(0, dedup.Count);
        Xunit.Assert.True(dedup.TryMarkSeen(id));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void CapacityLimitEvictsOldestEntriesFifo()
    {
        var now = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        var dedup = new EventIdDeduplicator(maxCapacity: 3, ttl: TimeSpan.FromMinutes(30), utcNow: () => now);
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var id3 = Guid.NewGuid();
        var id4 = Guid.NewGuid();

        Xunit.Assert.True(dedup.TryMarkSeen(id1));
        Xunit.Assert.True(dedup.TryMarkSeen(id2));
        Xunit.Assert.True(dedup.TryMarkSeen(id3));
        Xunit.Assert.True(dedup.TryMarkSeen(id4));

        Xunit.Assert.Equal(3, dedup.Count);
        // id2, id3, id4 vẫn còn; id1 đã bị evict nên được nhận lại.
        Xunit.Assert.False(dedup.TryMarkSeen(id2));
        Xunit.Assert.False(dedup.TryMarkSeen(id3));
        Xunit.Assert.False(dedup.TryMarkSeen(id4));
        Xunit.Assert.True(dedup.TryMarkSeen(id1));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task TryMarkSeenIsThreadSafeUnderConcurrentCallsAsync()
    {
        var dedup = new EventIdDeduplicator(maxCapacity: 1000, ttl: TimeSpan.FromMinutes(30));
        var sharedId = Guid.NewGuid();

        var tasks = Enumerable.Range(0, 32)
            .Select(_ => Task.Run(() => dedup.TryMarkSeen(sharedId)))
            .ToArray();
        var results = await Task.WhenAll(tasks);

        // Đúng duy nhất 1 luồng được nhận EventId lần đầu; 31 luồng còn lại phải nhận false.
        Xunit.Assert.Equal(1, results.Count(accepted => accepted));
        Xunit.Assert.Equal(31, results.Count(accepted => !accepted));
    }
}
