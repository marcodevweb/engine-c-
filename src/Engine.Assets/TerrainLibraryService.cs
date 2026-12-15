using System.IO.Compression;
using System.Net.Http.Headers;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Engine.Assets;

public sealed class TerrainLibraryEntry
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "Landscape";
    public int Resolution { get; set; }
    public string[] Formats { get; set; } = [];
    public string SourceUrl { get; set; } = "";
    public string DownloadUrl { get; set; } = "";
    public string ThumbnailUrl { get; set; } = "";
    public long? DownloadBytes { get; set; }
    public string? DriveFileId { get; set; }
    public string License { get; set; } = "CC0 1.0 Universal (as stated by source)";
    public string Author { get; set; } = "Chris J Mitchell / Motion Forge Pictures";
    public string[] ComplementaryMaps { get; set; } = [];
    public string[] RecommendedPresets { get; set; } = [];
    public bool IsInstalled { get; set; }
    public string? InstalledPath { get; set; }
}

public sealed class TerrainLibraryService
{
    private static readonly IReadOnlyDictionary<string, string> VerifiedDriveFiles = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["8499"] = "1_pJ-S56BWdpNnWxXv6-gIL69z2KxI0IN",
        ["5872"] = "1y_vAI4KOrhxB5Ntt0plDdoBOYggR4UKn",
        ["7030"] = "1GpKgzQez_BrAxjDp-jfgR5H9i5UdtVe3",
        ["7027"] = "17MfYkjUPiEHoJFV7oi_M1Hmeg8O-J2C0",
        ["4953"] = "1s134YDk2aGJrpDAa4LNfWCiFQGXf93DQ",
        ["10152"] = "1HsBf80_qkIh9dxd1GpXbNi4bViNSUD3Q",
        ["4957"] = "1UodEHUCXOS8DtCX4HTcYc6RlRFzbf-k7",
        ["4955"] = "1pOWprGwUQYlpqVQHpU7URBHJ7Xq-FOT7",
        ["4959"] = "1LIl6Vfj2Aqr0Pp7H82Z5KG0EFo525ltI",
        ["4883"] = "1mXiDuOvmDjC-KGTk2FmQUzRkPO_pgzpY",
        ["4960"] = "11K3kJqicnCTAi-gRc3J9iCN9VTDSm0PI"
    };
    private static readonly object CatalogLock = new();
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = true, CookieContainer = new CookieContainer(), UseCookies = true })
    {
        Timeout = TimeSpan.FromMinutes(20)
    };
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
    public string RootDirectory { get; }
    public string CatalogPath => Path.Combine(RootDirectory, "catalog.json");

    public TerrainLibraryService(string rootDirectory)
    {
        RootDirectory = rootDirectory;
        Directory.CreateDirectory(RootDirectory);
        lock (CatalogLock)
        {
            if (!File.Exists(CatalogPath))
            {
                var temp = CatalogPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temp, JsonSerializer.Serialize(new { schemaVersion = 1, source = "https://www.motionforgepictures.com/height-maps/", entries = CreateOfficialCatalog(), preconfiguredPackages = CreateOfficialPackages() }, JsonOptions));
                    if (!File.Exists(CatalogPath)) File.Move(temp, CatalogPath);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
        }
    }

    public IReadOnlyList<TerrainLibraryEntry> List()
    {
        using var stream = File.OpenRead(CatalogPath);
        using var doc = JsonDocument.Parse(stream);
        var entries = JsonSerializer.Deserialize<List<TerrainLibraryEntry>>(doc.RootElement.GetProperty("entries").GetRawText(), JsonOptions) ?? [];
        foreach (var entry in entries)
        {
            entry.DriveFileId ??= GetVerifiedDriveFileId(entry.DownloadUrl);
            var dir = Path.Combine(RootDirectory, "Installed", entry.Id);
            var manifest = Path.Combine(dir, "terrain.json");
            entry.IsInstalled = File.Exists(manifest);
            if (entry.IsInstalled)
            {
                try
                {
                    using var metadata = JsonDocument.Parse(File.ReadAllText(manifest));
                    var relative = metadata.RootElement.GetProperty("heightmap").GetString();
                    entry.InstalledPath = relative is null ? null : Path.Combine(dir, relative);
                    entry.IsInstalled = entry.InstalledPath is not null && File.Exists(entry.InstalledPath);
                }
                catch { entry.IsInstalled = false; entry.InstalledPath = null; }
            }
        }
        return entries;
    }

    public async Task<TerrainDownloadResult> DownloadAsync(string id, IProgress<TerrainDownloadProgress>? progress, CancellationToken cancellationToken)
    {
        var entry = List().FirstOrDefault(x => x.Id == id) ?? throw new KeyNotFoundException("Terreno não encontrado no catálogo.");
        // The catalog is also the source of truth for installed packages. Returning the
        // installed raster here makes this operation idempotent and prevents the UI from
        // downloading multi-gigabyte archives again when the asset is already available.
        if (entry.IsInstalled && !string.IsNullOrWhiteSpace(entry.InstalledPath) && File.Exists(entry.InstalledPath))
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new TerrainDownloadProgress(id, 0, 0, "Já instalado"));
            return new TerrainDownloadResult(id, true, entry.InstalledPath, null);
        }
        if (!Uri.TryCreate(entry.DownloadUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.Host != "www.motionforgepictures.com")
            throw new InvalidDataException("URL de download não é um link HTTPS oficial validado.");
        var cache = Path.Combine(RootDirectory, "Cache"); Directory.CreateDirectory(cache);
        var temp = Path.Combine(cache, id + "." + Guid.NewGuid().ToString("N") + ".download");
        try
        {
            using var response = await OpenDownloadResponseAsync(uri, entry.DriveFileId, cancellationToken).ConfigureAwait(false);
            var contentType = response.Content.Headers.ContentType?.MediaType ?? "";
            if (contentType.Contains("text/html", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("O provedor respondeu com uma página HTML que não contém uma confirmação de download reconhecida.");
            long? total = response.Content.Headers.ContentLength;
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1024 * 128, useAsync: true))
            {
                var buffer = new byte[1024 * 128]; long received = 0; int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    received += read;
                    if (received > 8L * 1024 * 1024 * 1024) throw new InvalidDataException("Download excedeu o limite de 8 GiB.");
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    progress?.Report(new TerrainDownloadProgress(id, received, total, "Baixando"));
                }
            }
            var signature = new byte[4]; await using (var check = File.OpenRead(temp)) _ = await check.ReadAsync(signature, cancellationToken).ConfigureAwait(false);
            bool zip = signature[0] == 'P' && signature[1] == 'K';
            var install = Path.Combine(RootDirectory, "Installed", id); var staging = install + "." + Guid.NewGuid().ToString("N") + ".tmp";
            Directory.CreateDirectory(staging);
            try
            {
                if (zip) ExtractSafe(temp, staging);
                else
                {
                    var fileName = response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName;
                    var ext = !string.IsNullOrWhiteSpace(fileName) ? Path.GetExtension(fileName.Trim('"')) : Path.GetExtension(response.RequestMessage?.RequestUri?.AbsolutePath ?? "");
                    if (string.IsNullOrWhiteSpace(ext)) ext = ".bin";
                    File.Copy(temp, Path.Combine(staging, id + ext), overwrite: false);
                }
                var height = FindHeightmap(staging, entry.Formats);
                if (height is null) throw new InvalidDataException("Download recebido, mas nenhum heightmap compatível foi encontrado.");
                var raster = InspectRaster(height);
                if (raster.Width < 2 || raster.Height < 2 || (long)raster.Width * raster.Height > 268_435_456)
                    throw new InvalidDataException($"O arquivo selecionado não é um raster de elevação seguro ({raster.Width}×{raster.Height}).");
                var files = Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories)
                    .Select(path => new { path, role = ClassifyMap(path) })
                    .Where(x => x.role != "other")
                    .Select(x => new { path = Path.GetRelativePath(staging, x.path), role = x.role, metadata = SafeInspectRaster(x.path) })
                    .ToArray();
                File.WriteAllText(Path.Combine(staging, "terrain.json"), JsonSerializer.Serialize(new
                {
                    schemaVersion = 2, id = entry.Id, source = entry.SourceUrl, downloadedUtc = DateTime.UtcNow,
                    heightmap = Path.GetRelativePath(staging, height), raster, maps = files
                }, JsonOptions));
                Directory.CreateDirectory(Path.GetDirectoryName(install)!);
                string? previousInstall = null;
                if (Directory.Exists(install))
                {
                    previousInstall = install + "." + Guid.NewGuid().ToString("N") + ".old";
                    Directory.Move(install, previousInstall);
                }
                try
                {
                    Directory.Move(staging, install);
                    if (previousInstall is not null) Directory.Delete(previousInstall, true);
                }
                catch
                {
                    if (!Directory.Exists(install) && previousInstall is not null && Directory.Exists(previousInstall))
                        Directory.Move(previousInstall, install);
                    throw;
                }
                return new TerrainDownloadResult(id, true, Path.Combine(install, Path.GetRelativePath(staging, height)), null);
            }
            finally { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
        }
        catch (OperationCanceledException) { throw; }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static async Task<HttpResponseMessage> OpenDownloadResponseAsync(Uri officialUri, string? knownDriveFileId, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(knownDriveFileId))
        {
            var direct = new Uri($"https://drive.usercontent.google.com/download?id={Uri.EscapeDataString(knownDriveFileId)}&export=download");
            var directResponse = await SendAsync(direct, cancellationToken).ConfigureAwait(false);
            if (!(directResponse.Content.Headers.ContentType?.MediaType?.Contains("text/html", StringComparison.OrdinalIgnoreCase) ?? false)) return directResponse;
            var directHtml = await directResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var directConfirmation = ParseDriveConfirmation(directHtml, directResponse.RequestMessage?.RequestUri);
            if (directConfirmation is not null)
            {
                directResponse.Dispose();
                return await SendAsync(directConfirmation, cancellationToken).ConfigureAwait(false);
            }
            directResponse.Dispose();
            throw new InvalidDataException("Google Drive não apresentou um arquivo nem um formulário de confirmação reconhecido.");
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, officialUri);
        request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) EngineTerrainLibrary/2.0");
        var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var finalUri = response.RequestMessage?.RequestUri;
        var driveId = knownDriveFileId ?? ExtractDriveFileId(finalUri);
        if (driveId is not null && (response.Content.Headers.ContentType?.MediaType?.Contains("text/html", StringComparison.OrdinalIgnoreCase) ?? false))
        {
            response.Dispose();
            var direct = new Uri($"https://drive.usercontent.google.com/download?id={Uri.EscapeDataString(driveId)}&export=download");
            response = await SendAsync(direct, cancellationToken).ConfigureAwait(false);
            if (response.Content.Headers.ContentType?.MediaType?.Contains("text/html", StringComparison.OrdinalIgnoreCase) ?? false)
            {
                var html = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                var confirmation = ParseDriveConfirmation(html, response.RequestMessage?.RequestUri);
                if (confirmation is not null)
                {
                    response.Dispose();
                    response = await SendAsync(confirmation, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        return response;
    }

    private static string? GetVerifiedDriveFileId(string downloadUrl)
    {
        if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var uri)) return null;
        string? downloadId = System.Web.HttpUtility.ParseQueryString(uri.Query)["download_id"];
        return downloadId is not null && VerifiedDriveFiles.TryGetValue(downloadId, out var driveId) ? driveId : null;
    }

    private static async Task<HttpResponseMessage> SendAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) EngineTerrainLibrary/2.0");
        var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return response;
    }

    private static string? ExtractDriveFileId(Uri? uri)
    {
        if (uri is null || !uri.Host.EndsWith("google.com", StringComparison.OrdinalIgnoreCase)) return null;
        var match = System.Text.RegularExpressions.Regex.Match(uri.AbsolutePath, @"/file/d/([^/]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (match.Success) return Uri.UnescapeDataString(match.Groups[1].Value);
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        return query["id"];
    }

    private static Uri? ParseDriveConfirmation(string html, Uri? responseUri)
    {
        var form = System.Text.RegularExpressions.Regex.Match(html, "<form\\b[^>]*action=[\\\"']([^\\\"']+)[\\\"'][^>]*>(.*?)</form>", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline);
        if (!form.Success) return null;
        var actionText = WebUtility.HtmlDecode(form.Groups[1].Value);
        if (!Uri.TryCreate(responseUri, actionText, out var action) || action.Scheme != Uri.UriSchemeHttps ||
            action.Host is not ("drive.google.com" or "drive.usercontent.google.com")) return null;
        var query = new List<string>();
        foreach (System.Text.RegularExpressions.Match input in System.Text.RegularExpressions.Regex.Matches(form.Groups[2].Value, "<input\\b[^>]*>", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            var tag = input.Value;
            var type = Attribute(tag, "type");
            var name = Attribute(tag, "name");
            var value = Attribute(tag, "value");
            if (!string.Equals(type, "hidden", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(name)) continue;
            query.Add(Uri.EscapeDataString(name) + "=" + Uri.EscapeDataString(value ?? ""));
        }
        if (query.Count == 0) return null;
        var builder = new UriBuilder(action) { Query = string.Join("&", query) };
        return builder.Uri;
    }

    private static string? Attribute(string tag, string name)
    {
        var match = System.Text.RegularExpressions.Regex.Match(tag, "\\b" + name + "\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s>]+))", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!match.Success) return null;
        var value = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value;
        return WebUtility.HtmlDecode(value);
    }

    internal static string? FindHeightmap(string dir, string[] formats)
    {
        var allowed = formats.Select(f => "." + f.TrimStart('.').ToLowerInvariant()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .Where(f => allowed.Contains(Path.GetExtension(f)))
            .Select(f => new { Path = f, Score = HeightmapNameScore(f) })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => new FileInfo(x.Path).Length)
            .Select(x => x.Path)
            .FirstOrDefault();
    }

    private static int HeightmapNameScore(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        string[] excluded = ["thumbnail", "thumb", "preview", "featured", "diffuse", "albedo", "color", "colour", "normal", "mask", "bump", "roughness", "metallic"];
        if (excluded.Any(token => name.Contains(token, StringComparison.Ordinal))) return 0;
        if (name.Contains("height", StringComparison.Ordinal) || name.Contains("elevation", StringComparison.Ordinal) || name.Contains("dem", StringComparison.Ordinal)) return 100;
        if (name.Contains("terrain", StringComparison.Ordinal) || name.Contains("landscape", StringComparison.Ordinal)) return 30;
        return 1;
    }

    private static string ClassifyMap(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is not (".png" or ".exr" or ".tif" or ".tiff" or ".jpg" or ".jpeg")) return "other";
        var name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        if (HeightmapNameScore(path) >= 100) return "height";
        if (name.Contains("diffuse") || name.Contains("albedo") || name.Contains("color") || name.Contains("colour")) return "diffuse";
        if (name.Contains("normal")) return "normal";
        if (name.Contains("bump")) return "bump";
        if (name.Contains("mask") || name.Contains("river")) return "mask";
        if (name.Contains("thumbnail") || name.Contains("thumb") || name.Contains("preview") || name.Contains("featured")) return "thumbnail";
        return "other";
    }

    private sealed record RasterInfo(int Width, int Height, int BitsPerChannel, string Format, string ChannelType);

    private static RasterInfo SafeInspectRaster(string path)
    {
        try { return InspectRaster(path); }
        catch { return new RasterInfo(0, 0, 0, Path.GetExtension(path).TrimStart('.').ToUpperInvariant(), "unknown"); }
    }

    private static RasterInfo InspectRaster(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".png")
        {
            var header = new byte[26];
            if (stream.Read(header, 0, header.Length) != header.Length || !header.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) throw new InvalidDataException("PNG inválido.");
            int width = ReadBigEndianInt(header, 16), height = ReadBigEndianInt(header, 20);
            int bitDepth = header[24];
            return new RasterInfo(width, height, bitDepth, "PNG", header[25] == 0 ? "grayscale" : "color");
        }
        if (ext is ".jpg" or ".jpeg") return InspectJpeg(reader, stream);
        if (ext == ".exr")
        {
            if (reader.ReadUInt32() != 20000630) throw new InvalidDataException("OpenEXR magic inválido.");
            _ = reader.ReadUInt32();
            int width = 0, height = 0, bits = 0;
            string channelType = "unknown";
            while (true)
            {
                var name = ReadNullTerminated(reader);
                if (name.Length == 0) break;
                var type = ReadNullTerminated(reader);
                int size = reader.ReadInt32();
                if (size < 0 || size > 16 * 1024 * 1024) throw new InvalidDataException("Atributo OpenEXR inválido.");
                var data = reader.ReadBytes(size);
                if (data.Length != size) throw new EndOfStreamException();
                if (name == "dataWindow" && type == "box2i" && size >= 16)
                {
                    int minX = BitConverter.ToInt32(data, 0), minY = BitConverter.ToInt32(data, 4);
                    int maxX = BitConverter.ToInt32(data, 8), maxY = BitConverter.ToInt32(data, 12);
                    width = checked(maxX - minX + 1); height = checked(maxY - minY + 1);
                }
                if (name == "channels" && type == "chlist")
                {
                    int p = 0;
                    while (p < data.Length && data[p] != 0)
                    {
                        while (p < data.Length && data[p++] != 0) { }
                        if (p + 16 > data.Length) break;
                        int pixelType = BitConverter.ToInt32(data, p); p += 16;
                        int channelBits = pixelType == 1 ? 16 : 32;
                        bits = Math.Max(bits, channelBits);
                        channelType = pixelType switch { 0 => "uint", 1 => "half-float", 2 => "float", _ => "unknown" };
                    }
                }
            }
            return new RasterInfo(width, height, bits, "OpenEXR", channelType);
        }
        if (ext is ".tif" or ".tiff") return InspectTiff(reader, stream);
        throw new NotSupportedException($"Inspeção de metadados não implementada para {ext}.");
    }

    private static RasterInfo InspectJpeg(BinaryReader reader, Stream stream)
    {
        if (reader.ReadByte() != 0xFF || reader.ReadByte() != 0xD8) throw new InvalidDataException("JPEG SOI inválido.");
        while (stream.Position + 4 <= stream.Length)
        {
            byte prefix;
            do { prefix = reader.ReadByte(); } while (prefix != 0xFF && stream.Position < stream.Length);
            byte marker;
            do { marker = reader.ReadByte(); } while (marker == 0xFF && stream.Position < stream.Length);
            if (marker is 0xD9 or 0xDA) break;
            if (marker is 0xD8 or 0x01 or >= 0xD0 and <= 0xD7) continue;
            ushort length = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(reader.ReadBytes(2));
            if (length < 2 || stream.Position + length - 2 > stream.Length) throw new InvalidDataException("Segmento JPEG truncado.");
            bool startOfFrame = marker is 0xC0 or 0xC1 or 0xC2 or 0xC3 or 0xC5 or 0xC6 or 0xC7 or 0xC9 or 0xCA or 0xCB or 0xCD or 0xCE or 0xCF;
            if (startOfFrame)
            {
                byte precision = reader.ReadByte();
                ushort height = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(reader.ReadBytes(2));
                ushort width = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(reader.ReadBytes(2));
                byte components = reader.ReadByte();
                return new RasterInfo(width, height, precision, "JPEG", components == 1 ? "grayscale" : "color");
            }
            stream.Position += length - 2;
        }
        throw new InvalidDataException("JPEG não contém um marcador de quadro suportado.");
    }

    private static RasterInfo InspectTiff(BinaryReader reader, Stream stream)
    {
        var order = reader.ReadBytes(2);
        bool littleEndian = order.SequenceEqual(new byte[] { (byte)'I', (byte)'I' });
        if (!littleEndian && !order.SequenceEqual(new byte[] { (byte)'M', (byte)'M' })) throw new InvalidDataException("Ordem de bytes TIFF inválida.");
        ushort U16(long offset)
        {
            stream.Position = offset;
            var b = reader.ReadBytes(2);
            if (b.Length != 2) throw new EndOfStreamException();
            return littleEndian ? BitConverter.ToUInt16(b) : System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(b);
        }
        uint U32(long offset)
        {
            stream.Position = offset;
            var b = reader.ReadBytes(4);
            if (b.Length != 4) throw new EndOfStreamException();
            return littleEndian ? BitConverter.ToUInt32(b) : System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(b);
        }
        ushort magic = U16(2);
        if (magic != 42) throw new NotSupportedException("A inspeção aceita TIFF clássico; BigTIFF ainda não é aceito nesta etapa.");
        uint ifdOffset = U32(4);
        ushort count = U16(ifdOffset);
        int width = 0, height = 0, bits = 1, sampleFormat = 1;
        for (int i = 0; i < count; i++)
        {
            long entry = ifdOffset + 2L + i * 12L;
            ushort tag = U16(entry), type = U16(entry + 2);
            uint valueCount = U32(entry + 4);
            if (tag is not (256 or 257 or 258 or 339)) continue;
            long valueBytes = (long)valueCount * (type == 3 ? 2 : 4);
            long valueOffset = valueBytes <= 4 ? entry + 8 : U32(entry + 8);
            int value = type == 3 ? U16(valueOffset) : checked((int)U32(valueOffset));
            switch (tag)
            {
                case 256: width = value; break;
                case 257: height = value; break;
                case 258: bits = value; break;
                case 339: sampleFormat = value; break;
            }
        }
        return new RasterInfo(width, height, bits, "TIFF", sampleFormat switch { 1 => "uint", 2 => "int", 3 => "float", _ => "unknown" });
    }

    private static string ReadNullTerminated(BinaryReader reader)
    {
        var chars = new List<byte>();
        byte value;
        while ((value = reader.ReadByte()) != 0) chars.Add(value);
        return Encoding.ASCII.GetString(chars.ToArray());
    }

    private static int ReadBigEndianInt(byte[] bytes, int offset) =>
        System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(offset, 4));

    private static void ExtractSafe(string zipPath, string destination)
    {
        long total = 0;
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var item in archive.Entries)
        {
            if (item.Length > 8L * 1024 * 1024 * 1024 || (total += item.Length) > 12L * 1024 * 1024 * 1024) throw new InvalidDataException("Arquivo compactado excede limites seguros.");
            var relative = item.FullName.Replace('\\', '/');
            if (Path.IsPathRooted(relative) || relative.Split('/').Any(s => s == "..")) throw new InvalidDataException("ZIP contém caminho de extração inseguro.");
            var target = Path.GetFullPath(Path.Combine(destination, relative));
            if (!target.StartsWith(Path.GetFullPath(destination) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("ZIP tenta sair do diretório de instalação.");
            if (string.IsNullOrEmpty(item.Name)) { Directory.CreateDirectory(target); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            item.ExtractToFile(target, overwrite: false);
        }
    }

    private static List<TerrainLibraryEntry> CreateOfficialCatalog()
    {
        const string page = "https://www.motionforgepictures.com/height-maps/";
        return new()
        {
            E("landscape-16k","Landscape Height Map",16384,["exr"],8499,"16k-heightmap-Featured-Image-1.jpg",["Diffuse 16K"],"16K","1_pJ-S56BWdpNnWxXv6-gIL69z2KxI0IN"),
            E("mountain-range-8k","Mountain Range Height Map",8192,["exr","png"],5872,"8k-Mountain-Height-Map-Preview.png",["Diffuse 8K EXR linear"],"8K","1y_vAI4KOrhxB5Ntt0plDdoBOYggR4UKn"),
            E("rocky-peaks-4k","Rugged Terrain with Rocky Peaks Height Map",4096,["exr","png"],7030,"Rugged-Terrain-with-Rocky-Peaks.jpg",["Diffuse 4K EXR linear","Bump from height"],"4K","1GpKgzQez_BrAxjDp-jfgR5H9i5UdtVe3"),
            E("rugged-rivers-4k","Rugged Terrain with Rivers Height Map",4096,["exr","png"],7027,"Rugged-Terrain_compressed.jpg",["Diffuse 4K EXR linear","Bump from height"],"4K","17MfYkjUPiEHoJFV7oi_M1Hmeg8O-J2C0"),
            E("grand-mountain-4k","Grand Mountain Height Map",4096,["png","tif","exr"],4953,"Featured-Mountain-Height-Map-Preview-V2.png",["Diffuse 4K EXR/PNG","Bump 4K PNG/TIF"],"4K","1s134YDk2aGJrpDAa4LNfWCiFQGXf93DQ"),
            E("canyon-river-4k","Canyon and River Height Map",4096,["png","exr"],10152,"Canyon-with-River-Featured-Image.jpg",["Diffuse 4K","Normal 4K","River masks 4K"],"4K","1HsBf80_qkIh9dxd1GpXbNi4bViNSUD3Q"),
            E("rocky-land-rivers-2k","Rocky Land and Rivers Height Map",2048,["exr","png"],4957,"Rocky-Landscape-and-Rivers.png",["Diffuse 2K","Bump 2K"],"2K","1UodEHUCXOS8DtCX4HTcYc6RlRFzbf-k7"),
            E("dark-alien-2k","Dark Alien Landscape Height Map",2048,["png","exr"],4955,"Dark-Alien-Landscape.png",["Diffuse 2K","Bump 2K"],"2K","1pOWprGwUQYlpqVQHpU7URBHJ7Xq-FOT7"),
            E("great-lakes-2k","Great Lakes Height Map",2048,["exr"],4959,"Great-Lakes-Preview.png",["Diffuse 2K EXR"],"2K","1LIl6Vfj2Aqr0Pp7H82Z5KG0EFo525ltI"),
            E("ridge-1025","Ridge Through Terrain",1025,["png"],4883,"Small-Ridge-Featured-Image.jpg",[],"2K","1mXiDuOvmDjC-KGTk2FmQUzRkPO_pgzpY"),
            E("rolling-hills-1025","Rolling Hills Height Map",1025,["png"],4960,"Rolling-Hills-Height-Map-Featured-Image.png",[],"2K","11K3kJqicnCTAi-gRc3J9iCN9VTDSm0PI")
        };
        TerrainLibraryEntry E(string id,string name,int res,string[] formats,int downloadId,string thumb,string[] maps,string preset,string driveFileId) => new()
        {
            Id=id, Name=name, Description=$"Heightmap oficial {res}×{res}. Metadados copiados da página Motion Forge Pictures.",
            Resolution=res, Formats=formats, SourceUrl=page, DownloadUrl=$"https://www.motionforgepictures.com/?download_id={downloadId}&sdm_process_download=1",
            ThumbnailUrl="https://www.motionforgepictures.com/wp-content/uploads/"+ThumbPath(thumb),
            ComplementaryMaps=maps, RecommendedPresets=[preset], DownloadBytes=null, DriveFileId=driveFileId
        };
    }

    private static object[] CreateOfficialPackages() =>
    [
        new { id = "grand-mountain-blender", name = "Grand Mountain Height Map – Blender File", resolution = 4096, formats = new[] { "blend", "png" }, downloadUrl = "https://www.motionforgepictures.com/?download_id=5829&sdm_process_download=1", sourceUrl = "https://www.motionforgepictures.com/height-maps/", note = "Blender 4.0.1 project plus PNGs; Blender project is not executed by the engine." },
        new { id = "canyon-river-blender", name = "Canyon with River Height Map – Blender File", resolution = 4096, formats = new[] { "blend", "png" }, downloadUrl = "https://www.motionforgepictures.com/?download_id=10138&sdm_process_download=1", sourceUrl = "https://www.motionforgepictures.com/height-maps/", note = "Blender 4.0.1 project plus PNGs; Blender project is not executed by the engine." }
    ];
    private static string ThumbPath(string name) => name switch
    {
        "16k-heightmap-Featured-Image-1.jpg" => "2023/09/16k-heightmap-Featured-Image-1.jpg",
        "8k-Mountain-Height-Map-Preview.png" => "2022/07/8k-Mountain-Height-Map-Preview.png",
        "Rugged-Terrain-with-Rocky-Peaks.jpg" => "2023/01/Rugged-Terrain-with-Rocky-Peaks.jpg",
        "Rugged-Terrain_compressed.jpg" => "2023/01/Rugged-Terrain_compressed.jpg",
        "Featured-Mountain-Height-Map-Preview-V2.png" => "2022/07/Featured-Mountain-Height-Map-Preview-V2.png",
        "Canyon-with-River-Featured-Image.jpg" => "2024/07/Canyon-with-River-Featured-Image.jpg",
        "Rocky-Landscape-and-Rivers.png" => "2022/07/Rocky-Landscape-and-Rivers.png",
        "Dark-Alien-Landscape.png" => "2022/07/Dark-Alien-Landscape.png",
        "Great-Lakes-Preview.png" => "2022/07/Great-Lakes-Preview.png",
        "Small-Ridge-Featured-Image.jpg" => "2021/04/Small-Ridge-Featured-Image.jpg",
        _ => "2021/04/Rolling-Hills-Height-Map-Featured-Image.png"
    };
}

public sealed record TerrainDownloadProgress(string AssetId, long BytesReceived, long? TotalBytes, string Stage);
public sealed record TerrainDownloadResult(string AssetId, bool Installed, string? HeightmapPath, string? Error);
