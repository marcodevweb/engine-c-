using Engine.Core;

namespace Engine.Editor;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        EnginePaths.EnsureBaseDirectories();
        EngineLogger.Initialize();

        if (args.Contains("--benchmark", StringComparer.OrdinalIgnoreCase))
        {
            return BenchmarkRunner.Run();
        }
        if (args.Contains("--benchmark-pbr", StringComparer.OrdinalIgnoreCase))
        {
            int benchWidth = 1280, benchHeight = 720;
            int benchResolutionIndex = Array.FindIndex(args, a => a.Equals("--resolution", StringComparison.OrdinalIgnoreCase));
            if (benchResolutionIndex >= 0 && benchResolutionIndex + 1 < args.Length)
            {
                var benchParts = args[benchResolutionIndex + 1].Split('x', 'X');
                if (benchParts.Length == 2 && int.TryParse(benchParts[0], out int bw) && int.TryParse(benchParts[1], out int bh))
                {
                    benchWidth = bw;
                    benchHeight = bh;
                }
            }
            return BenchmarkRunner.RunPbrMaterialBenchmark(benchWidth, benchHeight);
        }
        if (args.Contains("--benchmark-terrain", StringComparer.OrdinalIgnoreCase))
        {
            int benchWidth = 1280, benchHeight = 720;
            int benchResolutionIndex = Array.FindIndex(args, a => a.Equals("--resolution", StringComparison.OrdinalIgnoreCase));
            if (benchResolutionIndex >= 0 && benchResolutionIndex + 1 < args.Length)
            {
                var benchParts = args[benchResolutionIndex + 1].Split('x', 'X');
                if (benchParts.Length == 2 && int.TryParse(benchParts[0], out int bw) && int.TryParse(benchParts[1], out int bh))
                {
                    benchWidth = bw;
                    benchHeight = bh;
                }
            }
            return BenchmarkRunner.RunTerrainBenchmark(benchWidth, benchHeight);
        }

        bool enableCdp = args.Contains("--cdp", StringComparer.OrdinalIgnoreCase);
        int captureIndex = Array.FindIndex(args, a => a.Equals("--capture-material-validation", StringComparison.OrdinalIgnoreCase));
        string? capturePath = captureIndex >= 0 && captureIndex + 1 < args.Length ? Path.GetFullPath(args[captureIndex + 1]) : null;
        int seriesIndex = Array.FindIndex(args, a => a.Equals("--capture-material-distance-series", StringComparison.OrdinalIgnoreCase));
        string? captureSeriesDirectory = seriesIndex >= 0 && seriesIndex + 1 < args.Length ? Path.GetFullPath(args[seriesIndex + 1]) : null;
        int captureWidth = 1920, captureHeight = 1080;
        int resolutionIndex = Array.FindIndex(args, a => a.Equals("--resolution", StringComparison.OrdinalIgnoreCase));
        if (resolutionIndex >= 0 && resolutionIndex + 1 < args.Length)
        {
            var parts = args[resolutionIndex + 1].Split('x', 'X');
            if (parts.Length == 2 && int.TryParse(parts[0], out int w) && int.TryParse(parts[1], out int h))
            {
                captureWidth = w;
                captureHeight = h;
            }
        }
        bool openValidation = args.Contains("--validation-scene", StringComparer.OrdinalIgnoreCase);
        bool openMaterialValidation = args.Contains("--material-validation", StringComparer.OrdinalIgnoreCase) || capturePath is not null || captureSeriesDirectory is not null;

        ApplicationConfiguration.Initialize();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

        using var form = new MainForm(enableCdp, openValidation, openMaterialValidation, capturePath, captureWidth, captureHeight, captureSeriesDirectory);
        Application.Run(form);
        return form.AutomatedCaptureResult is false ? 1 : 0;
    }
}
