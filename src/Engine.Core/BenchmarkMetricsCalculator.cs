namespace Engine.Core;

public sealed record DistributionStats(
    int SampleCount,
    double Mean,
    double Median,
    double P95,
    double P99,
    double Min,
    double Max);

public sealed record BenchmarkRunMetrics(
    int RepetitionIndex,
    string CacheState,
    int WarmupFrames,
    int MeasuredFrames,
    int GpuReadbackLatencyFrames,
    int GpuValidSampleCount,
    int GpuDiscardedStaleSamples,
    double AverageFps,
    double MedianFps,
    double MinFps,
    double OnePercentLowFps,
    string OnePercentLowDefinition,
    DistributionStats FrameTimeMs,
    DistributionStats CpuFrameTimeMs,
    DistributionStats GpuFrameTimeMs,
    ulong VramUsedMb,
    long ProcessRamMb,
    int DrawCalls,
    int TriangleCount);

public static class BenchmarkMetricsCalculator
{
    public const string OnePercentLowFormulaDescription =
        "1000.0 / Mean(Top 1% slowest frametimes), count = Max(1, Ceil(N * 0.01)), distinct from MinFps = 1000.0 / Max(frametime)";

    public static DistributionStats ComputeDistributionStats(IReadOnlyList<double> samples)
    {
        if (samples is null || samples.Count == 0)
            return new DistributionStats(0, 0, 0, 0, 0, 0, 0);

        var sorted = samples.Where(double.IsFinite).OrderBy(x => x).ToArray();
        int n = sorted.Length;
        if (n == 0)
            return new DistributionStats(0, 0, 0, 0, 0, 0, 0);

        double sum = 0;
        for (int i = 0; i < n; i++) sum += sorted[i];
        double mean = sum / n;

        double median = (n % 2 == 1)
            ? sorted[n / 2]
            : 0.5 * (sorted[(n / 2) - 1] + sorted[n / 2]);

        double p95 = PercentileNearestRank(sorted, 0.95);
        double p99 = PercentileNearestRank(sorted, 0.99);

        return new DistributionStats(
            SampleCount: n,
            Mean: Math.Round(mean, 3),
            Median: Math.Round(median, 3),
            P95: Math.Round(p95, 3),
            P99: Math.Round(p99, 3),
            Min: Math.Round(sorted[0], 3),
            Max: Math.Round(sorted[^1], 3));
    }

    public static double ComputeOnePercentLowFps(IReadOnlyList<double> frameTimesMs)
    {
        if (frameTimesMs is null || frameTimesMs.Count == 0)
            return 0.0;

        var descending = frameTimesMs.Where(x => double.IsFinite(x) && x > 0.0).OrderByDescending(x => x).ToArray();
        if (descending.Length == 0)
            return 0.0;

        int slowCount = Math.Max(1, (int)Math.Ceiling(descending.Length * 0.01));
        double sum = 0.0;
        for (int i = 0; i < slowCount; i++)
            sum += descending[i];

        double avgSlowestMs = sum / slowCount;
        return Math.Round(1000.0 / Math.Max(avgSlowestMs, 0.001), 2);
    }

    public static double[] FilterValidGpuSamples(
        IReadOnlyList<(long SampleFrameIndex, double GpuMs)> rawSamples,
        long validStartFrameIndex,
        long validEndFrameIndexInclusive,
        out int discardedLatencySamples)
    {
        var valid = new List<double>(rawSamples.Count);
        discardedLatencySamples = 0;
        var seenFrameIndices = new HashSet<long>();

        foreach (var (frameIdx, gpuMs) in rawSamples)
        {
            if (frameIdx < validStartFrameIndex || frameIdx > validEndFrameIndexInclusive || !double.IsFinite(gpuMs) || gpuMs <= 0.0)
            {
                discardedLatencySamples++;
                continue;
            }
            if (seenFrameIndices.Add(frameIdx))
            {
                valid.Add(gpuMs);
            }
        }
        return valid.ToArray();
    }

    public static T[] BuildDeterministicOrder<T>(IReadOnlyList<T> items, int seed)
    {
        var arr = items.ToArray();
        var rng = new Random(seed);
        for (int i = arr.Length - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (arr[i], arr[j]) = (arr[j], arr[i]);
        }
        return arr;
    }

    public static double ComputeMedian(IReadOnlyList<double> values)
    {
        if (values is null || values.Count == 0) return 0.0;
        var sorted = values.Where(double.IsFinite).OrderBy(x => x).ToArray();
        if (sorted.Length == 0) return 0.0;
        int n = sorted.Length;
        return (n % 2 == 1) ? sorted[n / 2] : 0.5 * (sorted[(n / 2) - 1] + sorted[n / 2]);
    }

    private static double PercentileNearestRank(double[] sorted, double q)
    {
        if (sorted.Length == 0) return 0.0;
        int idx = (int)Math.Ceiling(q * sorted.Length) - 1;
        idx = Math.Clamp(idx, 0, sorted.Length - 1);
        return sorted[idx];
    }
}
