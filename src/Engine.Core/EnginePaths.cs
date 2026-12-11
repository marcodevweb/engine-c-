namespace Engine.Core;

public static class EnginePaths
{
    public static string RootDirectory { get; } = ResolveRootDirectory();
    public static string ShadersDirectory => Path.Combine(RootDirectory, "Shaders");
    public static string ProjectsDirectory => Path.Combine(RootDirectory, "Projects");
    public static string ResourcesDirectory => Path.Combine(RootDirectory, "Resources");
    public static string LogsDirectory => Path.Combine(RootDirectory, "Logs");
    public static string RuntimeDirectory => Path.Combine(RootDirectory, "Runtime");
    public static string ScreenshotsDirectory => Path.Combine(RootDirectory, "Screenshots");
    public static string FrontendDistDirectory => ResolveFrontendDistDirectory();

    private static string ResolveRootDirectory()
    {
        var baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (Directory.Exists(Path.Combine(baseDir, "Shaders")) &&
            Directory.Exists(Path.Combine(baseDir, "Projects")))
        {
            return baseDir;
        }

        var dir = new DirectoryInfo(baseDir);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Engine.sln")) ||
                Directory.Exists(Path.Combine(dir.FullName, "Shaders")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }

        return baseDir;
    }

    private static string ResolveFrontendDistDirectory()
    {
        var published = Path.Combine(AppContext.BaseDirectory, "EditorFrontend");
        if (Directory.Exists(published) && File.Exists(Path.Combine(published, "index.html")))
        {
            return published;
        }

        var devDist = Path.Combine(RootDirectory, "src", "EditorFrontend", "dist");
        return devDist;
    }

    public static void EnsureBaseDirectories()
    {
        Directory.CreateDirectory(ShadersDirectory);
        Directory.CreateDirectory(ProjectsDirectory);
        Directory.CreateDirectory(ResourcesDirectory);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(RuntimeDirectory);
        Directory.CreateDirectory(ScreenshotsDirectory);
    }
}
