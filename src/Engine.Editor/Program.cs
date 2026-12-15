using Engine.Core;

namespace Engine.Editor;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        EnginePaths.EnsureBaseDirectories();
        EngineLogger.Initialize();
        if(args.Contains("--serra-check"))return SerraCheck.Run();
        if(args.Contains("--car-check")) return DriveCheck.Run();
        if(args.Contains("--flora-check")) return FloraCheck.Run();
        if (args.Contains("--pack9")) return Pack9.Run();
        if (args.Contains("--pack9-brush")) return Pack9BrushValidation.Run();

        int terrainCaptureIndex = Array.FindIndex(args, a => string.Equals(a, "--capture-terrain-library", StringComparison.OrdinalIgnoreCase));
        if (terrainCaptureIndex >= 0)
        {
            string libraryRoot = terrainCaptureIndex + 1 < args.Length
                ? Path.GetFullPath(args[terrainCaptureIndex + 1])
                : Path.Combine(EnginePaths.RootDirectory, "Assets", "TerrainLibrary");
            string outputRoot = terrainCaptureIndex + 2 < args.Length
                ? Path.GetFullPath(args[terrainCaptureIndex + 2])
                : Path.Combine(EnginePaths.RootDirectory, "Screenshots", "TerrainCreator", "V1", "Viewport3D");
            int width = 1920, height = 1080;
            int terrainResolutionIndex = Array.FindIndex(args, a => string.Equals(a, "--resolution", StringComparison.OrdinalIgnoreCase));
            if (terrainResolutionIndex >= 0 && terrainResolutionIndex + 1 < args.Length)
            {
                var parts = args[terrainResolutionIndex + 1].Split('x', 'X');
                if (parts.Length == 2 && int.TryParse(parts[0], out int w) && int.TryParse(parts[1], out int h)) { width = w; height = h; }
            }
            return PbrV34ValidationRunner.RunTerrainLibraryCaptures(libraryRoot, outputRoot, width, height);
        }

        if (args.Contains("--benchmark", StringComparer.OrdinalIgnoreCase))
        {
            return BenchmarkRunner.Run();
        }
        if (args.Contains("--benchmark-pbr", StringComparer.OrdinalIgnoreCase))
        {
            int benchWidth = 1280, benchHeight = 720;
            int benchResolutionIndex = Array.FindIndex(args, a => string.Equals(a, "--resolution", StringComparison.OrdinalIgnoreCase));
            if (benchResolutionIndex >= 0 && benchResolutionIndex + 1 < args.Length)
            {
                var benchParts = args[benchResolutionIndex + 1].Split('x', 'X');
                if (benchParts.Length == 2 && int.TryParse(benchParts[0], out int bw) && int.TryParse(benchParts[1], out int bh))
                {
                    benchWidth = bw;
                    benchHeight = bh;
                }
            }
            int frames = 1000, reps = 3, warmup = 120;
            int framesIdx = Array.FindIndex(args, a => string.Equals(a, "--frames", StringComparison.OrdinalIgnoreCase));
            if (framesIdx >= 0 && framesIdx + 1 < args.Length && int.TryParse(args[framesIdx + 1], out int parsedFrames))
                frames = parsedFrames;
            int repsIdx = Array.FindIndex(args, a => string.Equals(a, "--reps", StringComparison.OrdinalIgnoreCase));
            if (repsIdx >= 0 && repsIdx + 1 < args.Length && int.TryParse(args[repsIdx + 1], out int parsedReps))
                reps = parsedReps;
            int warmupIdx = Array.FindIndex(args, a => string.Equals(a, "--warmup", StringComparison.OrdinalIgnoreCase));
            if (warmupIdx >= 0 && warmupIdx + 1 < args.Length && int.TryParse(args[warmupIdx + 1], out int parsedWarmup))
                warmup = parsedWarmup;
            bool allTerrains = args.Contains("--all-terrains", StringComparer.OrdinalIgnoreCase);
            return BenchmarkRunner.RunPbrMaterialBenchmark(benchWidth, benchHeight, frames, reps, warmup, allTerrains);
        }
        if (args.Contains("--capture-pbr-v33-suite", StringComparer.OrdinalIgnoreCase))
        {
            int suiteIdx = Array.FindIndex(args, a => string.Equals(a, "--capture-pbr-v33-suite", StringComparison.OrdinalIgnoreCase));
            string suiteDir = (suiteIdx >= 0 && suiteIdx + 1 < args.Length)
                ? Path.GetFullPath(args[suiteIdx + 1])
                : Path.Combine(EnginePaths.RootDirectory, "Screenshots", "UniversalPBR", "V3_3");
            int suiteW = 1920, suiteH = 1080;
            int resIdx = Array.FindIndex(args, a => string.Equals(a, "--resolution", StringComparison.OrdinalIgnoreCase));
            if (resIdx >= 0 && resIdx + 1 < args.Length)
            {
                var p = args[resIdx + 1].Split('x', 'X');
                if (p.Length == 2 && int.TryParse(p[0], out int sw) && int.TryParse(p[1], out int sh))
                {
                    suiteW = sw;
                    suiteH = sh;
                }
            }
            return PbrV33ValidationRunner.Run(suiteDir, suiteW, suiteH);
        }

        if (args.Contains("--capture-pbr-v34-suite", StringComparer.OrdinalIgnoreCase))
        {
            int suiteIdx = Array.FindIndex(args, a => string.Equals(a, "--capture-pbr-v34-suite", StringComparison.OrdinalIgnoreCase));
            string suiteDir = (suiteIdx >= 0 && suiteIdx + 1 < args.Length)
                ? Path.GetFullPath(args[suiteIdx + 1])
                : Path.Combine(EnginePaths.RootDirectory, "Screenshots", "UniversalPBR", "V3_4");
            int suiteW = 1920, suiteH = 1080;
            int resIdx = Array.FindIndex(args, a => string.Equals(a, "--resolution", StringComparison.OrdinalIgnoreCase));
            if (resIdx >= 0 && resIdx + 1 < args.Length)
            {
                var p = args[resIdx + 1].Split('x', 'X');
                if (p.Length == 2 && int.TryParse(p[0], out int sw) && int.TryParse(p[1], out int sh)) { suiteW = sw; suiteH = sh; }
            }
            return PbrV34ValidationRunner.RunCaptureSuite(suiteDir, suiteW, suiteH);
        }

        if (args.Contains("--benchmark-pbr-v34", StringComparer.OrdinalIgnoreCase))
        {
            int benchW = 1920, benchH = 1080, frames = 1000, reps = 3;
            int resIdx = Array.FindIndex(args, a => string.Equals(a, "--resolution", StringComparison.OrdinalIgnoreCase));
            if (resIdx >= 0 && resIdx + 1 < args.Length)
            {
                var p = args[resIdx + 1].Split('x', 'X');
                if (p.Length == 2 && int.TryParse(p[0], out int bw) && int.TryParse(p[1], out int bh)) { benchW = bw; benchH = bh; }
            }
            int fIdx = Array.FindIndex(args, a => string.Equals(a, "--frames", StringComparison.OrdinalIgnoreCase));
            if (fIdx >= 0 && fIdx + 1 < args.Length && int.TryParse(args[fIdx + 1], out int pf)) frames = pf;
            int rIdx = Array.FindIndex(args, a => string.Equals(a, "--reps", StringComparison.OrdinalIgnoreCase));
            if (rIdx >= 0 && rIdx + 1 < args.Length && int.TryParse(args[rIdx + 1], out int pr)) reps = pr;
            return PbrV34ValidationRunner.RunBenchmarks(benchW, benchH, frames, reps);
        }

        if (args.Contains("--benchmark-terrain", StringComparer.OrdinalIgnoreCase))
        {
            int benchWidth = 1280, benchHeight = 720;
            int benchResolutionIndex = Array.FindIndex(args, a => string.Equals(a, "--resolution", StringComparison.OrdinalIgnoreCase));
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
        int captureIndex = Array.FindIndex(args, a => string.Equals(a, "--capture-material-validation", StringComparison.OrdinalIgnoreCase));
        string? capturePath = captureIndex >= 0 && captureIndex + 1 < args.Length ? Path.GetFullPath(args[captureIndex + 1]) : null;
        int seriesIndex = Array.FindIndex(args, a => string.Equals(a, "--capture-material-distance-series", StringComparison.OrdinalIgnoreCase));
        string? captureSeriesDirectory = seriesIndex >= 0 && seriesIndex + 1 < args.Length ? Path.GetFullPath(args[seriesIndex + 1]) : null;
        int captureWidth = 1920, captureHeight = 1080;
        int resolutionIndex = Array.FindIndex(args, a => string.Equals(a, "--resolution", StringComparison.OrdinalIgnoreCase));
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
