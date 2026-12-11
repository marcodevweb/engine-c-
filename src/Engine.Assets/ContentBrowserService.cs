namespace Engine.Assets;

public sealed record ContentItem(
    string Name,
    string RelativePath,
    string FullPath,
    bool IsDirectory,
    string Extension,
    long SizeBytes,
    DateTime LastModifiedUtc
);

public sealed class ContentBrowserService : IDisposable
{
    private FileSystemWatcher? _watcher;
    private string? _assetsRoot;

    public event Action? AssetsChanged;

    public void WatchProjectAssets(string projectRoot)
    {
        StopWatching();
        _assetsRoot = Path.Combine(projectRoot, "Assets");
        Directory.CreateDirectory(_assetsRoot);

        _watcher = new FileSystemWatcher(_assetsRoot)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
        };
        _watcher.Created += OnFsEvent;
        _watcher.Deleted += OnFsEvent;
        _watcher.Renamed += OnFsEvent;
        _watcher.Changed += OnFsEvent;
        _watcher.EnableRaisingEvents = true;
    }

    private void OnFsEvent(object sender, FileSystemEventArgs e)
    {
        AssetsChanged?.Invoke();
    }

    public IReadOnlyList<ContentItem> ListDirectory(string projectRoot, string relativeSubPath, string? searchQuery = null)
    {
        var assetsRoot = Path.Combine(projectRoot, "Assets");
        if (!Directory.Exists(assetsRoot)) return Array.Empty<ContentItem>();

        var cleanSub = (relativeSubPath ?? string.Empty).Replace('/', Path.DirectorySeparatorChar).Trim(Path.DirectorySeparatorChar);
        var targetDir = string.IsNullOrEmpty(cleanSub) ? assetsRoot : Path.GetFullPath(Path.Combine(assetsRoot, cleanSub));

        if (!targetDir.StartsWith(Path.GetFullPath(assetsRoot), StringComparison.OrdinalIgnoreCase) || !Directory.Exists(targetDir))
        {
            targetDir = assetsRoot;
        }

        var items = new List<ContentItem>();

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            var q = searchQuery.Trim();
            foreach (var dir in Directory.EnumerateDirectories(assetsRoot, "*", SearchOption.AllDirectories))
            {
                var info = new DirectoryInfo(dir);
                if (info.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                {
                    items.Add(new ContentItem(
                        info.Name,
                        Path.GetRelativePath(assetsRoot, info.FullName).Replace('\\', '/'),
                        info.FullName,
                        true,
                        string.Empty,
                        0,
                        info.LastWriteTimeUtc));
                }
            }
            foreach (var file in Directory.EnumerateFiles(assetsRoot, "*", SearchOption.AllDirectories))
            {
                var info = new FileInfo(file);
                if (info.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                {
                    items.Add(new ContentItem(
                        info.Name,
                        Path.GetRelativePath(assetsRoot, info.FullName).Replace('\\', '/'),
                        info.FullName,
                        false,
                        info.Extension.ToLowerInvariant(),
                        info.Length,
                        info.LastWriteTimeUtc));
                }
            }
        }
        else
        {
            foreach (var dir in Directory.EnumerateDirectories(targetDir))
            {
                var info = new DirectoryInfo(dir);
                items.Add(new ContentItem(
                    info.Name,
                    Path.GetRelativePath(assetsRoot, info.FullName).Replace('\\', '/'),
                    info.FullName,
                    true,
                    string.Empty,
                    0,
                    info.LastWriteTimeUtc));
            }
            foreach (var file in Directory.EnumerateFiles(targetDir))
            {
                var info = new FileInfo(file);
                items.Add(new ContentItem(
                    info.Name,
                    Path.GetRelativePath(assetsRoot, info.FullName).Replace('\\', '/'),
                    info.FullName,
                    false,
                    info.Extension.ToLowerInvariant(),
                    info.Length,
                    info.LastWriteTimeUtc));
            }
        }

        return items
            .OrderByDescending(i => i.IsDirectory)
            .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public void StopWatching()
    {
        if (_watcher is not null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Dispose();
            _watcher = null;
        }
    }

    public void Dispose() => StopWatching();
}
