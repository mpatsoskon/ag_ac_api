using RaceAggregator.Application.Statistics;

namespace RaceAggregator.Infrastructure.Statistics;

/// <summary>
/// The lifetime totals and recent per-minute slots of one API. Every field is read and written under
/// <see cref="_gate"/>: one update touches several fields that must stay consistent with each other.
/// </summary>
internal sealed class ApiRequestStats
{
    private readonly Lock _gate = new();
    private readonly int _windowMinutes;
    private readonly Slot[] _slots;
    private readonly Totals[] _buckets = new Totals[3];
    private Totals _all;

    public ApiRequestStats(int windowMinutes)
    {
        _windowMinutes = windowMinutes;
        _slots = new Slot[windowMinutes + 1];
    }

    public void Record(long minute, double milliseconds, bool failed, PerformanceBucket bucket)
    {
        lock (_gate)
        {
            _all.Add(milliseconds);
            if (failed)
            {
                _all.Failed++;
            }

            _buckets[(int)bucket].Add(milliseconds);

            ref var slot = ref _slots[(int)(minute % _slots.Length)];
            if (slot.Minute != minute)
            {
                slot = new Slot { Minute = minute };
            }

            slot.Count++;
            slot.TotalMs += milliseconds;
        }
    }

    public ApiStatistics Snapshot(string name, long currentMinute)
    {
        lock (_gate)
        {
            long recentCount = 0;
            var recentMs = 0.0;
            foreach (var slot in _slots)
            {
                if (slot.Count > 0 && slot.Minute >= currentMinute - _windowMinutes && slot.Minute <= currentMinute)
                {
                    recentCount += slot.Count;
                    recentMs += slot.TotalMs;
                }
            }

            return new ApiStatistics(
                name,
                _all.Count,
                _all.Failed,
                Average(_all.TotalMs, _all.Count),
                ToBucket(_buckets[(int)PerformanceBucket.Fast]),
                ToBucket(_buckets[(int)PerformanceBucket.Average]),
                ToBucket(_buckets[(int)PerformanceBucket.Slow]),
                new WindowStatistics(recentCount, Average(recentMs, recentCount)),
                new WindowStatistics(_all.Count - recentCount, Average(_all.TotalMs - recentMs, _all.Count - recentCount)));
        }
    }

    private static BucketStatistics ToBucket(Totals totals) => new(totals.Count, Average(totals.TotalMs, totals.Count));

    private static double? Average(double totalMs, long count) => count == 0 ? null : totalMs / count;

    private struct Totals
    {
        public long Count;
        public long Failed;
        public double TotalMs;

        public void Add(double milliseconds)
        {
            Count++;
            TotalMs += milliseconds;
        }
    }

    private struct Slot
    {
        public long Minute;
        public long Count;
        public double TotalMs;
    }
}
