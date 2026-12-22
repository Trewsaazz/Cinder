using System.Globalization;

namespace Cinder.App.Features.Timeline;

internal sealed record TimelineBucket(long Start, ulong Count, ulong FirstLine, ulong Maximum)
{
    public string Label => DateTimeOffset.UnixEpoch.AddTicks(Math.Max(-62135596800000000, Start) * 10).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    public bool HasLines => Count != 0;
    public string CountLabel => Count.ToString("N0", CultureInfo.CurrentCulture);
}

internal sealed class TimelineHistogram
{
    private const int BucketLimit = 120;
    private readonly Dictionary<long, (ulong Count, ulong FirstLine)> _buckets = [];
    private long _minimum = long.MaxValue, _maximum = long.MinValue;
    public long Interval { get; private set; } = 60_000_000;
    public ulong Count { get; private set; }

    public void Add(TimestampRecord record)
    {
        _minimum = Math.Min(_minimum, record.UnixMicros);
        _maximum = Math.Max(_maximum, record.UnixMicros);
        var previous = Interval;
        while ((Floor(_maximum, Interval) - Floor(_minimum, Interval)) / Interval >= BucketLimit)
            Interval *= 2;
        if (Interval != previous)
        {
            var old = _buckets.ToArray();
            _buckets.Clear();
            foreach (var bucket in old) Merge(Floor(bucket.Key, Interval), bucket.Value.Count, bucket.Value.FirstLine);
        }
        Merge(Floor(record.UnixMicros, Interval), 1, record.LineNumber);
        Count++;
    }

    private static long Floor(long value, long interval) => value - ((value % interval + interval) % interval);
    private void Merge(long start, ulong count, ulong line)
    {
        _buckets.TryGetValue(start, out var existing);
        _buckets[start] = (existing.Count + count, existing.Count == 0 ? line : Math.Min(line, existing.FirstLine));
    }

    public IReadOnlyList<TimelineBucket> Rows()
    {
        if (_buckets.Count == 0) return [];
        var maximum = _buckets.Values.Max(bucket => bucket.Count);
        var rows = new List<TimelineBucket>();
        for (var start = Floor(_minimum, Interval); start <= Floor(_maximum, Interval); start += Interval)
        {
            _buckets.TryGetValue(start, out var bucket);
            rows.Add(new(start, bucket.Count, bucket.FirstLine, maximum));
        }
        return rows;
    }
}
