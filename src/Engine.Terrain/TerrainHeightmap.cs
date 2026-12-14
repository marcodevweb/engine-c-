using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using BitMiracle.LibTiff.Classic;
using TinyEXR;
using TinyEXR.IO;

namespace Engine.Terrain;

/// <summary>
/// Authoritative float32 heightfield with original backup, selection mask, erosion flow debug,
/// collision queries, binary persistence (.heightmap), and lossless 16-bit PNG / RAW(R16) import-export.
/// </summary>
public sealed class TerrainHeightmap : ITerrainCollisionQuery
{
    private const string BinaryMagic = "ENGHM001";

    public int Resolution { get; private set; }
    public float WidthMeters { get; private set; }
    public float LengthMeters { get; private set; }
    public float MinHeightMeters { get; set; }
    public float MaxHeightMeters { get; set; }
    public Vector3 WorldOffset { get; set; } = Vector3.Zero;

    public float[] Heights { get; private set; }
    public float[] OriginalHeights { get; private set; }
    public float[] SelectionMask { get; private set; }
    public float[] ErosionFlow { get; private set; }
    public float[]? CopiedPatchHeights { get; set; }
    public int CopiedPatchWidth { get; set; }
    public int CopiedPatchHeight { get; set; }

    public float StepX => WidthMeters / Math.Max(Resolution - 1, 1);
    public float StepZ => LengthMeters / Math.Max(Resolution - 1, 1);
    public float HalfWidth => WidthMeters * 0.5f;
    public float HalfLength => LengthMeters * 0.5f;

    public TerrainHeightmap(int resolution, float widthMeters, float lengthMeters, float minHeightMeters = -500f, float maxHeightMeters = 1000f)
    {
        Resolution = Math.Clamp(resolution, 9, 4097);
        WidthMeters = Math.Clamp(widthMeters, 10f, 32000f);
        LengthMeters = Math.Clamp(lengthMeters, 10f, 32000f);
        MinHeightMeters = minHeightMeters;
        MaxHeightMeters = Math.Max(maxHeightMeters, minHeightMeters + 10f);

        int count = Resolution * Resolution;
        Heights = new float[count];
        OriginalHeights = new float[count];
        SelectionMask = new float[count];
        ErosionFlow = new float[count];
    }

    public void ResizePreservingShape(int newResolution, float newWidthMeters, float newLengthMeters)
    {
        newResolution = Math.Clamp(newResolution, 9, 4097);
        newWidthMeters = Math.Clamp(newWidthMeters, 10f, 32000f);
        newLengthMeters = Math.Clamp(newLengthMeters, 10f, 32000f);

        if (newResolution == Resolution)
        {
            WidthMeters = newWidthMeters;
            LengthMeters = newLengthMeters;
            return;
        }

        int count = newResolution * newResolution;
        var nextH = new float[count];
        var nextOrig = new float[count];
        var nextSel = new float[count];

        for (int z = 0; z < newResolution; z++)
        {
            float v = (float)z / (newResolution - 1);
            for (int x = 0; x < newResolution; x++)
            {
                float u = (float)x / (newResolution - 1);
                nextH[z * newResolution + x] = SampleArrayBilinear(Heights, u * (Resolution - 1), v * (Resolution - 1));
                nextOrig[z * newResolution + x] = SampleArrayBilinear(OriginalHeights, u * (Resolution - 1), v * (Resolution - 1));
                nextSel[z * newResolution + x] = SampleArrayBilinear(SelectionMask, u * (Resolution - 1), v * (Resolution - 1));
            }
        }

        Resolution = newResolution;
        WidthMeters = newWidthMeters;
        LengthMeters = newLengthMeters;
        Heights = nextH;
        OriginalHeights = nextOrig;
        SelectionMask = nextSel;
        ErosionFlow = new float[count];
    }

    public void SetDimensionsOnly(float newWidthMeters, float newLengthMeters)
    {
        WidthMeters = Math.Clamp(newWidthMeters, 10f, 32000f);
        LengthMeters = Math.Clamp(newLengthMeters, 10f, 32000f);
    }

    public void CaptureAsOriginal()
    {
        Array.Copy(Heights, OriginalHeights, Heights.Length);
    }

    public void GridToWorld(int gx, int gz, out float wx, out float wz)
    {
        wx = WorldOffset.X - HalfWidth + gx * StepX;
        wz = WorldOffset.Z - HalfLength + gz * StepZ;
    }

    public void WorldToGridFloat(float wx, float wz, out float gx, out float gz)
    {
        gx = (wx - (WorldOffset.X - HalfWidth)) / Math.Max(StepX, 1e-5f);
        gz = (wz - (WorldOffset.Z - HalfLength)) / Math.Max(StepZ, 1e-5f);
    }

    public bool ContainsWorldXZ(float wx, float wz)
    {
        float lx = wx - WorldOffset.X;
        float lz = wz - WorldOffset.Z;
        return lx >= -HalfWidth && lx <= HalfWidth && lz >= -HalfLength && lz <= HalfLength;
    }

    public float SampleHeight(float worldX, float worldZ)
    {
        WorldToGridFloat(worldX, worldZ, out float gx, out float gz);
        return WorldOffset.Y + SampleArrayBilinear(Heights, gx, gz);
    }

    public float SampleHeightLocal(float localX, float localZ)
    {
        float gx = (localX + HalfWidth) / Math.Max(StepX, 1e-5f);
        float gz = (localZ + HalfLength) / Math.Max(StepZ, 1e-5f);
        return SampleArrayBilinear(Heights, gx, gz);
    }

    public Vector3 SampleNormal(float worldX, float worldZ)
    {
        float epsX = Math.Max(StepX, 0.25f);
        float epsZ = Math.Max(StepZ, 0.25f);
        float hL = SampleHeight(worldX - epsX, worldZ);
        float hR = SampleHeight(worldX + epsX, worldZ);
        float hD = SampleHeight(worldX, worldZ - epsZ);
        float hU = SampleHeight(worldX, worldZ + epsZ);
        var n = new Vector3((hL - hR) / (2f * epsX), 1f, (hD - hU) / (2f * epsZ));
        return Vector3.Normalize(n);
    }

    public Vector3 ComputeGridNormal(int x, int z)
    {
        int xL = Math.Max(x - 1, 0);
        int xR = Math.Min(x + 1, Resolution - 1);
        int zD = Math.Max(z - 1, 0);
        int zU = Math.Min(z + 1, Resolution - 1);

        float dx = Math.Max((xR - xL) * StepX, 1e-4f);
        float dz = Math.Max((zU - zD) * StepZ, 1e-4f);

        float hL = Heights[z * Resolution + xL];
        float hR = Heights[z * Resolution + xR];
        float hD = Heights[zD * Resolution + x];
        float hU = Heights[zU * Resolution + x];

        return Vector3.Normalize(new Vector3((hL - hR) / dx, 1f, (hD - hU) / dz));
    }

    public float SampleSlopeDegrees(float worldX, float worldZ)
    {
        var n = SampleNormal(worldX, worldZ);
        float dot = Math.Clamp(n.Y, -1f, 1f);
        return MathF.Acos(dot) * (180f / MathF.PI);
    }

    public float DistanceToSurface(Vector3 point)
    {
        float h = SampleHeight(point.X, point.Z);
        return point.Y - h;
    }

    public bool Raycast(Vector3 origin, Vector3 dir, float maxDistance, out Vector3 hitPoint, out Vector3 hitNormal)
    {
        return TerrainRaycaster.RaycastHeightmap(this, origin, dir, maxDistance, out hitPoint, out hitNormal);
    }

    private float SampleArrayBilinear(float[] data, float gx, float gz)
    {
        gx = Math.Clamp(gx, 0f, Resolution - 1f);
        gz = Math.Clamp(gz, 0f, Resolution - 1f);
        int x0 = (int)MathF.Floor(gx);
        int z0 = (int)MathF.Floor(gz);
        int x1 = Math.Min(x0 + 1, Resolution - 1);
        int z1 = Math.Min(z0 + 1, Resolution - 1);
        float fx = gx - x0;
        float fz = gz - z0;

        float h00 = data[z0 * Resolution + x0];
        float h10 = data[z0 * Resolution + x1];
        float h01 = data[z1 * Resolution + x0];
        float h11 = data[z1 * Resolution + x1];

        float hx0 = h00 + (h10 - h00) * fx;
        float hx1 = h01 + (h11 - h01) * fx;
        return hx0 + (hx1 - hx0) * fz;
    }

    /// <summary>
    /// Downsamples the current float heightfield for GPU volumetric fog terrain-following.
    /// </summary>
    public float[] BuildDownsampledGrid(int targetSize)
    {
        int s = Math.Clamp(targetSize, 16, 256);
        var res = new float[s * s];
        for (int z = 0; z < s; z++)
        {
            float gz = ((float)z / (s - 1)) * (Resolution - 1);
            for (int x = 0; x < s; x++)
            {
                float gx = ((float)x / (s - 1)) * (Resolution - 1);
                res[z * s + x] = WorldOffset.Y + SampleArrayBilinear(Heights, gx, gz);
            }
        }
        return res;
    }

    // --- Binary Persistence (.heightmap) ---

    public void SaveBinary(string filePath, bool includeOriginal = true)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var tempPath = filePath + ".tmp";
        using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var bw = new BinaryWriter(fs, Encoding.ASCII, leaveOpen: false))
        {
            bw.Write(Encoding.ASCII.GetBytes(BinaryMagic));
            bw.Write(Resolution);
            bw.Write(WidthMeters);
            bw.Write(LengthMeters);
            bw.Write(MinHeightMeters);
            bw.Write(MaxHeightMeters);
            bw.Write(includeOriginal ? 1 : 0);

            var bytes = new byte[Heights.Length * sizeof(float)];
            Buffer.BlockCopy(Heights, 0, bytes, 0, bytes.Length);
            bw.Write(bytes);

            if (includeOriginal)
            {
                Buffer.BlockCopy(OriginalHeights, 0, bytes, 0, bytes.Length);
                bw.Write(bytes);
            }
        }
        File.Move(tempPath, filePath, overwrite: true);
    }

    public static TerrainHeightmap LoadBinary(string filePath)
    {
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var br = new BinaryReader(fs, Encoding.ASCII, leaveOpen: false);

        var magic = Encoding.ASCII.GetString(br.ReadBytes(8));
        if (magic != BinaryMagic)
            throw new InvalidDataException($"Cabeçalho de heightmap inválido: {magic}");

        int res = br.ReadInt32();
        float w = br.ReadSingle();
        float l = br.ReadSingle();
        float minH = br.ReadSingle();
        float maxH = br.ReadSingle();
        int hasOrig = br.ReadInt32();

        var hm = new TerrainHeightmap(res, w, l, minH, maxH);
        int byteLen = hm.Heights.Length * sizeof(float);
        var bytes = br.ReadBytes(byteLen);
        if (bytes.Length != byteLen) throw new EndOfStreamException("Dados de heightmap truncados.");
        Buffer.BlockCopy(bytes, 0, hm.Heights, 0, byteLen);

        if (hasOrig != 0 && fs.Position + byteLen <= fs.Length)
        {
            var origBytes = br.ReadBytes(byteLen);
            Buffer.BlockCopy(origBytes, 0, hm.OriginalHeights, 0, byteLen);
        }
        else
        {
            hm.CaptureAsOriginal();
        }
        return hm;
    }

    // --- 16-bit RAW (R16) & 16-bit PNG Import/Export ---

    public void ExportRaw16(string filePath, float minRangeMeters, float maxRangeMeters)
    {
        float span = Math.Max(maxRangeMeters - minRangeMeters, 0.01f);
        var raw = new byte[Heights.Length * 2];
        for (int i = 0; i < Heights.Length; i++)
        {
            float norm = Math.Clamp((Heights[i] - minRangeMeters) / span, 0f, 1f);
            ushort val = (ushort)Math.Clamp((int)MathF.Round(norm * 65535f), 0, 65535);
            BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(i * 2, 2), val);
        }
        File.WriteAllBytes(filePath, raw);
    }

    public void ImportRaw16(string filePath, float minRangeMeters, float maxRangeMeters, bool flipY = false, bool invert = false)
    {
        var info = new FileInfo(filePath);
        if (!info.Exists) throw new FileNotFoundException("RAW/R16 não encontrado.", filePath);
        long byteLength = info.Length;
        if (byteLength == 0 || (byteLength & 1) != 0 || byteLength > 128L * 1024 * 1024)
            throw new InvalidDataException("RAW/R16 precisa conter uma quantidade par de bytes e não exceder 64 megapixels.");
        int pixelCount = checked((int)(byteLength / 2));
        int srcSize = (int)Math.Sqrt(pixelCount);
        if (srcSize * srcSize != pixelCount || srcSize < 9)
            throw new InvalidDataException("Arquivo RAW/R16 quadrado inválido. Use a importação com dimensões explícitas para grades retangulares.");

        var bytes = File.ReadAllBytes(filePath);
        var src = new float[pixelCount];
        float span = maxRangeMeters - minRangeMeters;
        for (int i = 0; i < pixelCount; i++)
        {
            float norm = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i * 2, 2)) / 65535f;
            if (invert) norm = 1f - norm;
            src[i] = minRangeMeters + norm * span;
        }
        ApplyResampledSource(src, srcSize, srcSize, flipY);
    }

    /// <summary>Imports a row-major unsigned 16-bit RAW/R16 raster with explicit dimensions and byte order.</summary>
    public void ImportRaw16(string filePath, int sourceWidth, int sourceHeight, float minRangeMeters, float maxRangeMeters,
        bool flipY = false, bool invert = false, bool bigEndian = false)
    {
        if (sourceWidth < 2 || sourceHeight < 2 || (long)sourceWidth * sourceHeight > 64_000_000)
            throw new InvalidDataException("Dimensões RAW inválidas ou acima do limite seguro de 64 megapixels.");
        var info = new FileInfo(filePath);
        long expectedBytes = checked((long)sourceWidth * sourceHeight * 2);
        if (!info.Exists || info.Length != expectedBytes)
            throw new InvalidDataException($"RAW/R16 deve conter exatamente {expectedBytes:N0} bytes para {sourceWidth}×{sourceHeight} amostras.");

        var bytes = File.ReadAllBytes(filePath);
        int pixelCount = checked(sourceWidth * sourceHeight);

        var src = new float[pixelCount];
        float span = maxRangeMeters - minRangeMeters;
        for (int i = 0; i < pixelCount; i++)
        {
            ushort v = bigEndian
                ? BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(i * 2, 2))
                : BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i * 2, 2));
            float norm = v / 65535f;
            if (invert) norm = 1f - norm;
            src[i] = minRangeMeters + norm * span;
        }
        ApplyResampledSource(src, sourceWidth, sourceHeight, flipY);
    }

    public void ExportPng16(string filePath, float minRangeMeters, float maxRangeMeters)
    {
        float span = Math.Max(maxRangeMeters - minRangeMeters, 0.01f);
        var samples = new ushort[Heights.Length];
        for (int i = 0; i < Heights.Length; i++)
        {
            float norm = Math.Clamp((Heights[i] - minRangeMeters) / span, 0f, 1f);
            samples[i] = (ushort)Math.Clamp((int)MathF.Round(norm * 65535f), 0, 65535);
        }
        Png16Codec.WriteGray16Png(filePath, Resolution, Resolution, samples);
    }

    public void ImportPng(string filePath, float minRangeMeters, float maxRangeMeters, bool flipY = false, bool invert = false, bool normalize = false)
    {
        var (w, h, normPixels) = Png16Codec.ReadGrayNormalizedPng(filePath);
        float minN = 0f, maxN = 1f;
        if (normalize && normPixels.Length > 0)
        {
            minN = float.MaxValue;
            maxN = float.MinValue;
            for (int i = 0; i < normPixels.Length; i++)
            {
                if (normPixels[i] < minN) minN = normPixels[i];
                if (normPixels[i] > maxN) maxN = normPixels[i];
            }
            if (maxN - minN < 1e-5f) { minN = 0f; maxN = 1f; }
        }

        float span = maxRangeMeters - minRangeMeters;
        for (int i = 0; i < normPixels.Length; i++)
        {
            float n = (normPixels[i] - minN) / Math.Max(maxN - minN, 1e-5f);
            if (invert) n = 1f - n;
            normPixels[i] = minRangeMeters + n * span;
        }
        ApplyResampledSource(normPixels, w, h, flipY);
    }

    public void ImportTiff(string filePath, float minRangeMeters, float maxRangeMeters, bool flipY = false, bool invert = false, bool normalize = true)
    {
        using var tiff = Tiff.Open(filePath, "r") ?? throw new InvalidDataException("Não foi possível abrir o TIFF.");
        int width = tiff.GetField(TiffTag.IMAGEWIDTH)?[0].ToInt() ?? 0;
        int height = tiff.GetField(TiffTag.IMAGELENGTH)?[0].ToInt() ?? 0;
        int bits = tiff.GetFieldDefaulted(TiffTag.BITSPERSAMPLE)[0].ToInt();
        int samplesPerPixel = tiff.GetFieldDefaulted(TiffTag.SAMPLESPERPIXEL)[0].ToInt();
        var sampleFormat = (SampleFormat)tiff.GetFieldDefaulted(TiffTag.SAMPLEFORMAT)[0].ToInt();
        var photometric = (Photometric)tiff.GetFieldDefaulted(TiffTag.PHOTOMETRIC)[0].ToInt();
        if (width < 2 || height < 2 || (long)width * height > 64_000_000)
            throw new InvalidDataException("Dimensões TIFF inválidas ou acima do limite seguro de 64 megapixels.");
        if (samplesPerPixel < 1 || samplesPerPixel > 4 || bits is not (16 or 32) || (bits == 16 && sampleFormat != SampleFormat.UINT) || (bits == 32 && sampleFormat != SampleFormat.IEEEFP))
            throw new NotSupportedException("TIFF suportado: 16-bit unsigned ou float32 IEEE, com até quatro canais.");
        if (photometric is not (Photometric.MINISBLACK or Photometric.MINISWHITE or Photometric.RGB))
            throw new NotSupportedException("TIFF precisa ser grayscale ou RGB.");

        int bytesPerSample = bits / 8;
        int expectedRowBytes = checked(width * samplesPerPixel * bytesPerSample);
        int scanlineBytes = checked((int)tiff.ScanlineSize());
        if (scanlineBytes < expectedRowBytes) throw new InvalidDataException("Scanline TIFF menor que os dados declarados no cabeçalho.");
        var row = new byte[scanlineBytes];
        var values = new float[checked(width * height)];
        for (int y = 0; y < height; y++)
        {
            if (!tiff.ReadScanline(row, y)) throw new InvalidDataException($"Falha ao decodificar a linha TIFF {y}.");
            for (int x = 0; x < width; x++)
            {
                int offset = checked(x * samplesPerPixel * bytesPerSample);
                values[y * width + x] = bits == 16
                    ? BitConverter.ToUInt16(row, offset) / 65535f
                    : BitConverter.ToSingle(row, offset);
            }
        }
        if (photometric == Photometric.MINISWHITE && bits == 16)
            for (int i = 0; i < values.Length; i++) values[i] = 1f - values[i];
        ImportFloatRaster(values, width, height, minRangeMeters, maxRangeMeters, flipY, invert, normalize);
    }

    public void ImportExr(string filePath, float minRangeMeters, float maxRangeMeters, string channel = "R", bool flipY = false, bool invert = false, bool normalize = true)
    {
        using var stream = File.OpenRead(filePath);
        using var source = new StreamDataSource(stream, leaveOpen: true);
        using var reader = ExrReader.OpenSource(source, new ReaderOptions());
        var headerResult = reader.ParseHeader();
        if (!headerResult.IsSuccess || reader.NumParts == 0)
            throw new InvalidDataException($"OpenEXR não contém um cabeçalho válido: {headerResult.Status}.", headerResult.Error);

        var header = reader.GetHeader(0);
        long sourceWidth = header.DataWindow.Width;
        long sourceHeight = header.DataWindow.Height;
        if (sourceWidth < 2 || sourceHeight < 2 || sourceWidth > int.MaxValue || sourceHeight > int.MaxValue)
            throw new InvalidDataException("Dimensões OpenEXR inválidas ou fora do intervalo suportado.");
        if (sourceWidth * sourceHeight > 70_000_000)
        {
            ImportLargeScanlineExr(reader, header, minRangeMeters, maxRangeMeters, channel, flipY, invert, normalize);
            return;
        }

        ExrResult result = Exr.LoadEXR(filePath, out float[] rgba, out int width, out int height);
        if (result != ExrResult.Success) throw new InvalidDataException($"OpenEXR falhou ao decodificar o arquivo: {result}.");
        if (width < 2 || height < 2 || (long)width * height > 70_000_000 || rgba.Length != checked(width * height * 4))
            throw new InvalidDataException("Dimensões ou layout OpenEXR inválidos (limite: 70 megapixels).");
        int component = channel.Trim().ToUpperInvariant() switch { "R" => 0, "G" => 1, "B" => 2, "A" => 3, _ => throw new ArgumentException("Canal OpenEXR deve ser R, G, B ou A.", nameof(channel)) };
        var values = new float[checked(width * height)];
        for (int i = 0; i < values.Length; i++) values[i] = rgba[i * 4 + component];
        ImportFloatRaster(values, width, height, minRangeMeters, maxRangeMeters, flipY, invert, normalize);
    }

    private void ImportLargeScanlineExr(ExrReader reader, Header header, float minRangeMeters, float maxRangeMeters, string requestedChannel, bool flipY, bool invert, bool normalize)
    {
        if (header.PartType != PartType.Scanline || header.IsDeep)
            throw new NotSupportedException("Heightmaps OpenEXR acima de 70 megapixels precisam usar scanlines planas; este arquivo usa tiled/deep data.");
        if (!float.IsFinite(minRangeMeters) || !float.IsFinite(maxRangeMeters) || maxRangeMeters <= minRangeMeters)
            throw new InvalidDataException("Faixa de altitude inválida.");

        var window = header.DataWindow;
        int sourceWidth = checked((int)window.Width);
        int sourceHeight = checked((int)window.Height);
        Channel selected = header.Channels.FirstOrDefault(c => string.Equals(c.Name, requestedChannel, StringComparison.OrdinalIgnoreCase))
            ?? (header.Channels.Count == 1 ? header.Channels[0] : throw new InvalidDataException($"Canal '{requestedChannel}' não existe no OpenEXR."));
        if (selected.XSampling != 1 || selected.YSampling != 1)
            throw new NotSupportedException("Heightmaps OpenEXR grandes precisam ter amostragem de canal 1×1.");

        int bytesPerSample = selected.PixelType switch
        {
            PixelType.Half => 2,
            PixelType.Float or PixelType.UInt => 4,
            _ => throw new NotSupportedException($"Tipo de canal OpenEXR não suportado: {selected.PixelType}.")
        };
        float sourceMin = float.PositiveInfinity;
        float sourceMax = float.NegativeInfinity;
        var sampledRows = new bool[Resolution];
        int nextY = window.MinY;
        const int scanlineBatch = 32;

        while (nextY <= window.MaxY)
        {
            int lineCount = Math.Min(scanlineBatch + 1, window.MaxY - nextY + 1);
            var decoded = reader.ReadScanlines(0, nextY, lineCount);
            if (!decoded.IsSuccess)
                throw new InvalidDataException($"OpenEXR falhou ao decodificar scanlines em Y={nextY}: {decoded.Status}.", decoded.Error);

            Part part = decoded.Value ?? throw new InvalidDataException("OpenEXR retornou sucesso sem um bloco de dados.");
            PartLevel level = part.GetLevel(0, 0);
            Box2i region = level.Region;
            int rows = checked((int)region.Height);
            int width = checked((int)region.Width);
            if (width != sourceWidth || rows < 1 || region.MinY > nextY || region.MaxY < nextY)
                throw new InvalidDataException("OpenEXR retornou um bloco de scanlines com dimensões inesperadas.");

            ReadOnlySpan<byte> data = level.GetChannel(selected.Name).Data;
            int expectedSamples = checked(width * rows);
            if (data.Length != checked(expectedSamples * bytesPerSample))
                throw new InvalidDataException("Os bytes do canal OpenEXR não correspondem à região de scanlines.");

            for (int i = 0; i < expectedSamples; i++)
            {
                float value = ReadExrSample(data, selected.PixelType, i);
                if (!float.IsFinite(value)) continue;
                sourceMin = Math.Min(sourceMin, value);
                sourceMax = Math.Max(sourceMax, value);
            }

            for (int outputY = 0; outputY < Resolution; outputY++)
            {
                int sampleY = flipY ? Resolution - 1 - outputY : outputY;
                float sourceY = sampleY * (sourceHeight - 1f) / (Resolution - 1f);
                int y0 = window.MinY + (int)MathF.Floor(sourceY);
                int y1 = Math.Min(y0 + 1, window.MaxY);
                if (y0 < region.MinY || y1 > region.MaxY) continue;
                int row0 = y0 - region.MinY;
                int row1 = y1 - region.MinY;
                float fy = sourceY - MathF.Floor(sourceY);

                for (int outputX = 0; outputX < Resolution; outputX++)
                {
                    float sourceX = outputX * (sourceWidth - 1f) / (Resolution - 1f);
                    int x0 = (int)MathF.Floor(sourceX);
                    int x1 = Math.Min(x0 + 1, sourceWidth - 1);
                    float fx = sourceX - x0;
                    float a = ReadExrSample(data, selected.PixelType, row0 * width + x0);
                    float b = ReadExrSample(data, selected.PixelType, row0 * width + x1);
                    float c = ReadExrSample(data, selected.PixelType, row1 * width + x0);
                    float d = ReadExrSample(data, selected.PixelType, row1 * width + x1);
                    if (!float.IsFinite(a)) a = 0f;
                    if (!float.IsFinite(b)) b = 0f;
                    if (!float.IsFinite(c)) c = 0f;
                    if (!float.IsFinite(d)) d = 0f;
                    float top = a + (b - a) * fx;
                    float bottom = c + (d - c) * fx;
                    Heights[outputY * Resolution + outputX] = top + (bottom - top) * fy;
                }
                sampledRows[outputY] = true;
            }

            if (region.MaxY >= window.MaxY) break;
            int advancedY = region.MaxY;
            if (advancedY <= nextY) throw new InvalidDataException("Leitura OpenEXR não avançou para o próximo bloco de scanlines.");
            nextY = advancedY;
        }

        if (!float.IsFinite(sourceMin) || !float.IsFinite(sourceMax))
            throw new InvalidDataException("OpenEXR não contém amostras de altura finitas.");
        if (sampledRows.Any(sampled => !sampled))
            throw new InvalidDataException("OpenEXR não forneceu scanlines suficientes para reamostrar o heightmap.");

        float sourceSpan = sourceMax - sourceMin;
        if (!float.IsFinite(sourceSpan)) throw new InvalidDataException("A faixa dinâmica OpenEXR excede o intervalo float32.");
        float targetSpan = maxRangeMeters - minRangeMeters;
        for (int i = 0; i < Heights.Length; i++)
        {
            float value = Heights[i];
            if (!float.IsFinite(value)) value = sourceMin;
            float mapped = normalize
                ? minRangeMeters + (sourceSpan > 1e-20f ? Math.Clamp((value - sourceMin) / sourceSpan, 0f, 1f) : 0f) * targetSpan
                : Math.Clamp(value, minRangeMeters, maxRangeMeters);
            if (invert) mapped = minRangeMeters + maxRangeMeters - mapped;
            Heights[i] = Math.Clamp(mapped, minRangeMeters, maxRangeMeters);
        }
    }

    private static float ReadExrSample(ReadOnlySpan<byte> data, PixelType type, int sampleIndex)
    {
        return type switch
        {
            PixelType.Half => (float)BitConverter.UInt16BitsToHalf(BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(checked(sampleIndex * 2), 2))),
            PixelType.Float => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(data.Slice(checked(sampleIndex * 4), 4))),
            PixelType.UInt => BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(checked(sampleIndex * 4), 4)),
            _ => throw new NotSupportedException($"Tipo de canal OpenEXR não suportado: {type}.")
        };
    }

    private void ImportFloatRaster(float[] values, int width, int height, float minRangeMeters, float maxRangeMeters, bool flipY, bool invert, bool normalize)
    {
        if (values.Length != checked(width * height)) throw new InvalidDataException("Quantidade de samples não corresponde às dimensões da imagem.");
        if (!float.IsFinite(minRangeMeters) || !float.IsFinite(maxRangeMeters) || maxRangeMeters <= minRangeMeters)
            throw new InvalidDataException("Faixa de altitude inválida.");
        float sourceMin = float.PositiveInfinity, sourceMax = float.NegativeInfinity;
        foreach (float value in values)
        {
            if (!float.IsFinite(value)) continue;
            sourceMin = Math.Min(sourceMin, value);
            sourceMax = Math.Max(sourceMax, value);
        }
        if (!float.IsFinite(sourceMin) || !float.IsFinite(sourceMax))
            throw new InvalidDataException("O mapa contém apenas NaN ou infinito; nenhum valor de elevação utilizável foi encontrado.");
        float sourceSpan = sourceMax - sourceMin;
        if (!float.IsFinite(sourceSpan)) throw new InvalidDataException("A faixa dinâmica do mapa excede o intervalo float32 suportado.");
        float targetSpan = maxRangeMeters - minRangeMeters;
        for (int i = 0; i < values.Length; i++)
        {
            float value = values[i];
            if (!float.IsFinite(value)) value = sourceMin;
            float mapped = normalize
                ? minRangeMeters + (sourceSpan > 1e-20f ? Math.Clamp((value - sourceMin) / sourceSpan, 0f, 1f) : 0f) * targetSpan
                : Math.Clamp(value, minRangeMeters, maxRangeMeters);
            if (invert) mapped = minRangeMeters + maxRangeMeters - mapped;
            values[i] = Math.Clamp(mapped, minRangeMeters, maxRangeMeters);
        }
        ApplyResampledSource(values, width, height, flipY);
    }

    private void ApplyResampledSource(float[] src, int srcW, int srcH, bool flipY)
    {
        for (int z = 0; z < Resolution; z++)
        {
            float v = (float)z / Math.Max(Resolution - 1, 1);
            if (flipY) v = 1f - v;
            float sy = v * (srcH - 1);
            int y0 = Math.Clamp((int)MathF.Floor(sy), 0, srcH - 1);
            int y1 = Math.Min(y0 + 1, srcH - 1);
            float fy = sy - y0;

            for (int x = 0; x < Resolution; x++)
            {
                float u = (float)x / Math.Max(Resolution - 1, 1);
                float sx = u * (srcW - 1);
                int x0 = Math.Clamp((int)MathF.Floor(sx), 0, srcW - 1);
                int x1 = Math.Min(x0 + 1, srcW - 1);
                float fx = sx - x0;

                float a = src[y0 * srcW + x0];
                float b = src[y0 * srcW + x1];
                float c = src[y1 * srcW + x0];
                float d = src[y1 * srcW + x1];
                float ab = a + (b - a) * fx;
                float cd = c + (d - c) * fx;
                Heights[z * Resolution + x] = Math.Clamp(ab + (cd - ab) * fy, MinHeightMeters, MaxHeightMeters);
            }
        }
    }
}

/// <summary>
/// Pure managed lossless 16-bit & 8-bit PNG reader/writer for terrain heightmaps and brush alpha masks.
/// </summary>
public static class Png16Codec
{
    private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

    public static void WriteGray16Png(string filePath, int width, int height, ushort[] pixels)
    {
        using var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
        fs.Write(Signature);

        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4, 4), height);
        ihdr[8] = 16; // bit depth
        ihdr[9] = 0;  // grayscale
        ihdr[10] = 0;
        ihdr[11] = 0;
        ihdr[12] = 0;
        WriteChunk(fs, "IHDR", ihdr);

        byte[] compressed;
        using (var ms = new MemoryStream())
        {
            using (var zlib = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            {
                var row = new byte[1 + width * 2];
                for (int y = 0; y < height; y++)
                {
                    row[0] = 0; // filter None
                    int rowBase = y * width;
                    for (int x = 0; x < width; x++)
                    {
                        BinaryPrimitives.WriteUInt16BigEndian(row.AsSpan(1 + x * 2, 2), pixels[rowBase + x]);
                    }
                    zlib.Write(row);
                }
            }
            compressed = ms.ToArray();
        }
        WriteChunk(fs, "IDAT", compressed);
        WriteChunk(fs, "IEND", Array.Empty<byte>());
    }

    public static (int Width, int Height, float[] NormalizedGray) ReadGrayNormalizedPng(string filePath)
    {
        var fileInfo = new FileInfo(filePath);
        if (!fileInfo.Exists) throw new FileNotFoundException("PNG não encontrado.", filePath);
        if (fileInfo.Length > 512L * 1024 * 1024)
            throw new InvalidDataException("PNG excede o limite seguro de 512 MiB para importação não segmentada.");
        var bytes = File.ReadAllBytes(filePath);
        if (bytes.Length < 33 || !bytes.AsSpan(0, 8).SequenceEqual(Signature))
            throw new InvalidDataException("Arquivo não é um PNG válido.");

        int pos = 8;
        int width = 0, height = 0;
        byte bitDepth = 0, colorType = 0;
        using var idat = new MemoryStream();

        while (pos + 8 <= bytes.Length)
        {
            uint len = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(pos, 4));
            string type = Encoding.ASCII.GetString(bytes, pos + 4, 4);
            pos += 8;
            if (pos + len + 4 > bytes.Length) break;

            var data = bytes.AsSpan(pos, (int)len);
            if (type == "IHDR")
            {
                width = BinaryPrimitives.ReadInt32BigEndian(data.Slice(0, 4));
                height = BinaryPrimitives.ReadInt32BigEndian(data.Slice(4, 4));
                bitDepth = data[8];
                colorType = data[9];
            }
            else if (type == "IDAT")
            {
                idat.Write(data);
            }
            else if (type == "IEND")
            {
                break;
            }
            pos += (int)len + 4;
        }

        if (width <= 0 || height <= 0 || (bitDepth != 8 && bitDepth != 16))
            throw new NotSupportedException($"PNG não suportado ({width}x{height}, {bitDepth} bits).");
        if ((long)width * height > 64_000_000)
            throw new InvalidDataException("PNG excede o limite de 64 megapixels deste importador.");

        int channels = colorType switch
        {
            0 => 1, // Gray
            2 => 3, // RGB
            4 => 2, // GrayAlpha
            6 => 4, // RGBA
            _ => throw new NotSupportedException($"ColorType PNG {colorType} não suportado (use escala de cinza ou RGB/RGBA 8/16 bits).")
        };

        int bpp = (bitDepth / 8) * channels;
        int stride = checked(width * bpp);
        idat.Position = 0;
        using var zlib = new ZLibStream(idat, CompressionMode.Decompress);
        var raw = new byte[checked(height * (1 + stride))];
        int totalRead = 0;
        while (totalRead < raw.Length)
        {
            int n = zlib.Read(raw, totalRead, raw.Length - totalRead);
            if (n <= 0) break;
            totalRead += n;
        }
        if (totalRead != raw.Length) throw new InvalidDataException("Dados PNG truncados ou inválidos.");

        var prev = new byte[stride];
        var curr = new byte[stride];
        var result = new float[width * height];

        for (int y = 0; y < height; y++)
        {
            int rowStart = y * (1 + stride);
            byte filter = raw[rowStart];
            Array.Copy(raw, rowStart + 1, curr, 0, stride);

            for (int i = 0; i < stride; i++)
            {
                byte a = i >= bpp ? curr[i - bpp] : (byte)0;
                byte b = prev[i];
                byte c = i >= bpp ? prev[i - bpp] : (byte)0;
                curr[i] = filter switch
                {
                    0 => curr[i],
                    1 => (byte)(curr[i] + a),
                    2 => (byte)(curr[i] + b),
                    3 => (byte)(curr[i] + ((a + b) >> 1)),
                    4 => (byte)(curr[i] + Paeth(a, b, c)),
                    _ => curr[i]
                };
            }

            for (int x = 0; x < width; x++)
            {
                int off = x * bpp;
                float val;
                if (bitDepth == 16)
                {
                    if (channels == 1 || channels == 2)
                    {
                        val = BinaryPrimitives.ReadUInt16BigEndian(curr.AsSpan(off, 2)) / 65535f;
                    }
                    else
                    {
                        float r = BinaryPrimitives.ReadUInt16BigEndian(curr.AsSpan(off, 2)) / 65535f;
                        float g = BinaryPrimitives.ReadUInt16BigEndian(curr.AsSpan(off + 2, 2)) / 65535f;
                        float bl = BinaryPrimitives.ReadUInt16BigEndian(curr.AsSpan(off + 4, 2)) / 65535f;
                        val = 0.2126f * r + 0.7152f * g + 0.0722f * bl;
                    }
                }
                else
                {
                    if (channels == 1 || channels == 2)
                    {
                        val = curr[off] / 255f;
                    }
                    else
                    {
                        val = (0.2126f * curr[off] + 0.7152f * curr[off + 1] + 0.0722f * curr[off + 2]) / 255f;
                    }
                }
                result[y * width + x] = val;
            }
            Array.Copy(curr, prev, stride);
        }

        return (width, height, result);
    }

    private static byte Paeth(byte a, byte b, byte c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a);
        int pb = Math.Abs(p - b);
        int pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        var lenBuf = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(lenBuf, data.Length);
        s.Write(lenBuf);

        var typeBytes = Encoding.ASCII.GetBytes(type);
        s.Write(typeBytes);
        if (data.Length > 0) s.Write(data);

        uint crc = Crc32(typeBytes, data);
        BinaryPrimitives.WriteUInt32BigEndian(lenBuf, crc);
        s.Write(lenBuf);
    }

    private static uint Crc32(byte[] a, byte[] b)
    {
        uint crc = 0xFFFFFFFFu;
        crc = UpdateCrc(crc, a);
        crc = UpdateCrc(crc, b);
        return ~crc;
    }

    private static uint UpdateCrc(uint crc, byte[] data)
    {
        for (int i = 0; i < data.Length; i++)
        {
            crc ^= data[i];
            for (int k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return crc;
    }
}
