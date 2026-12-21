namespace Supermarket.Core.Events;

/// <summary>
/// Bộ lọc trùng EventId trong bộ nhớ RAM (thread-safe, giới hạn dung lượng và TTL) để giảm thông báo trùng QoS 1.
/// Không phải cơ chế lưu trữ nghiệp vụ bền vững.
/// </summary>
public sealed class EventIdDeduplicator
{
    public const int DefaultMaxCapacity = 1000;
    public static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(30);

    private readonly int _maxCapacity;
    private readonly TimeSpan _ttl;
    private readonly Func<DateTime> _utcNow;
    private readonly object _gate = new();
    private readonly Dictionary<Guid, DateTime> _seen = new();
    private readonly Queue<(Guid EventId, DateTime SeenAtUtc)> _order = new();

    public int MaxCapacity => _maxCapacity;
    public TimeSpan Ttl => _ttl;

    public int Count
    {
        get
        {
            lock (_gate)
            {
                PruneExpiredLocked(GetUtcNow());
                return _seen.Count;
            }
        }
    }

    public EventIdDeduplicator(
        int maxCapacity = DefaultMaxCapacity,
        TimeSpan? ttl = null,
        Func<DateTime>? utcNow = null)
    {
        if (maxCapacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxCapacity), "MaxCapacity phải lớn hơn 0.");

        var effectiveTtl = ttl ?? DefaultTtl;
        if (effectiveTtl <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(ttl), "TTL phải lớn hơn 0.");

        _maxCapacity = maxCapacity;
        _ttl = effectiveTtl;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    /// <summary>
    /// Trả về true nếu EventId chưa từng xuất hiện trong cửa sổ TTL; false nếu là bản sao trùng.
    /// </summary>
    public bool TryMarkSeen(Guid eventId)
    {
        if (eventId == Guid.Empty)
            throw new ArgumentException("EventId không được là Guid.Empty.", nameof(eventId));

        var nowUtc = GetUtcNow();
        lock (_gate)
        {
            PruneExpiredLocked(nowUtc);

            if (_seen.TryGetValue(eventId, out var seenAt) && nowUtc - seenAt < _ttl)
                return false;

            while (_seen.Count >= _maxCapacity && _order.Count > 0)
            {
                var oldest = _order.Dequeue();
                if (_seen.TryGetValue(oldest.EventId, out var currentSeen) && currentSeen == oldest.SeenAtUtc)
                {
                    _seen.Remove(oldest.EventId);
                }
            }

            _seen[eventId] = nowUtc;
            _order.Enqueue((eventId, nowUtc));
            return true;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _seen.Clear();
            _order.Clear();
        }
    }

    private void PruneExpiredLocked(DateTime nowUtc)
    {
        while (_order.Count > 0)
        {
            var head = _order.Peek();
            if (nowUtc - head.SeenAtUtc < _ttl)
                break;

            _order.Dequeue();
            if (_seen.TryGetValue(head.EventId, out var currentSeen) && currentSeen == head.SeenAtUtc)
            {
                _seen.Remove(head.EventId);
            }
        }
    }

    private DateTime GetUtcNow()
    {
        var now = _utcNow();
        if (now.Kind != DateTimeKind.Utc)
            throw new InvalidOperationException("Thời điểm của EventIdDeduplicator phải ở múi giờ UTC.");
        return now;
    }
}
