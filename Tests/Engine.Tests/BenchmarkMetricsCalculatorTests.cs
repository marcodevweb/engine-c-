using Engine.Core;
using Xunit;

namespace Engine.Tests;

public sealed class BenchmarkMetricsCalculatorTests
{
    [Fact]
    public void ComputeOnePercentLowFps_AveragesTopSlowestOnePercentDistinctFromMinFps()
    {
        // 1000 frames: 989 frames at 8.0 ms (125 FPS), 10 frames at 20.0 ms (50 FPS), 1 outlier at 100.0 ms (10 FPS).
        // Top 1% = 10 slowest frames = 9*20 + 1*100 = 280 ms -> mean = 28.0 ms -> 1% Low = 1000 / 28 = 35.71 FPS
        // Min FPS = 1000 / 100 = 10.0 FPS (strictly distinct from 1% Low), P99 = 20.0 ms.
        var samples = new List<double>(1000);
        for (int i = 0; i < 989; i++) samples.Add(8.0);
        for (int i = 0; i < 10; i++) samples.Add(20.0);
        samples.Add(100.0);

        double onePctLow = BenchmarkMetricsCalculator.ComputeOnePercentLowFps(samples);
        var stats = BenchmarkMetricsCalculator.ComputeDistributionStats(samples);
        double minFps = 1000.0 / stats.Max;

        Assert.Equal(10.0, minFps, 2);
        Assert.Equal(35.71, onePctLow, 2);
        Assert.NotEqual(minFps, onePctLow);
        Assert.Equal(8.0, stats.Median, 3);
        Assert.True(stats.P99 >= 20.0);
    }

    [Fact]
    public void ComputeDistributionStats_ComputesMeanMedianP95P99Correctly()
    {
        double[] data = Enumerable.Range(1, 100).Select(x => (double)x).ToArray();
        var stats = BenchmarkMetricsCalculator.ComputeDistributionStats(data);

        Assert.Equal(100, stats.SampleCount);
        Assert.Equal(50.5, stats.Mean, 3);
        Assert.Equal(50.5, stats.Median, 3);
        Assert.Equal(95.0, stats.P95, 3);
        Assert.Equal(99.0, stats.P99, 3);
        Assert.Equal(1.0, stats.Min, 3);
        Assert.Equal(100.0, stats.Max, 3);
    }

    [Fact]
    public void FilterValidGpuSamples_DiscardsStaleReadbackLatencyFramesAndDuplicates()
    {
        var raw = new List<(long FrameIndex, double GpuMs)>
        {
            (0, 99.9), // stale before validStart=3
            (1, 99.9), // stale
            (2, 99.9), // stale
            (3, 5.1),
            (3, 5.1),  // duplicate from ring before next frame updated
            (4, 5.3),
            (5, 5.2),
            (6, 99.9), // after validEnd=5
        };

        double[] valid = BenchmarkMetricsCalculator.FilterValidGpuSamples(raw, 3, 5, out int discarded);
        Assert.Equal(3, valid.Length);
        Assert.Equal(4, discarded);
        Assert.Equal(new[] { 5.1, 5.3, 5.2 }, valid);
    }

    [Fact]
    public void BuildDeterministicOrder_IsReproduciblePerSeed()
    {
        string[] items = ["A", "B", "C", "D", "E"];
        var run1 = BenchmarkMetricsCalculator.BuildDeterministicOrder(items, 3301);
        var run2 = BenchmarkMetricsCalculator.BuildDeterministicOrder(items, 3301);
        var run3 = BenchmarkMetricsCalculator.BuildDeterministicOrder(items, 3302);

        Assert.Equal(run1, run2);
        Assert.NotEqual(run1, run3);
    }
}
