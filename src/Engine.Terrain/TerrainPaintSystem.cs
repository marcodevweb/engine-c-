using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Engine.Terrain;

public enum TerrainPaintTool
{
    Paint,
    Erase,
    Smooth,
    Fill,
    Replace,
    SlopeMask,
    AltitudeMask,
    Procedural,
    Eyedropper,
    Restore,
    Stamp
}

public sealed class TerrainPaintSettings
{
    public string ActiveLayerId { get; set; } = "default";
    public string ReplaceTargetLayerId { get; set; } = "default";
    public float Opacity { get; set; } = 1.0f;
    public float MinSlopeDegrees { get; set; } = 0f;
    public float MaxSlopeDegrees { get; set; } = 45f;
    public float MinAltitudeMeters { get; set; } = -500f;
    public float MaxAltitudeMeters { get; set; } = 500f;
    public float ProceduralNoiseScale { get; set; } = 0.02f;
    public int ProceduralSeed { get; set; } = 1337;
}

public sealed class TerrainPaintPatchUndo
{
    public string Id { get; } = Guid.NewGuid().ToString("N")[..8];
    public string OperationName { get; }
    public int Resolution { get; }
    public int LayerCount { get; }
    public int MinX { get; }
    public int MinZ { get; }
    public int Width { get; }
    public int Height { get; }
    public float[] BeforeWeights { get; }
    public float[] AfterWeights { get; }
    public long MemoryBytes => (BeforeWeights.Length + AfterWeights.Length) * sizeof(float);

    public TerrainPaintPatchUndo(string opName, int res, int layerCount, int minX, int minZ, int w, int h, float[] before, float[] after)
    {
        OperationName = opName;
        Resolution = res;
        LayerCount = layerCount;
        MinX = minX;
        MinZ = minZ;
        Width = w;
        Height = h;
        BeforeWeights = before;
        AfterWeights = after;
    }
}

public sealed class TerrainPaintHistory
{
    private const long MaxMemoryBytes = 64L * 1024L * 1024L;
    private readonly List<TerrainPaintPatchUndo> _undo = new();
    private readonly List<TerrainPaintPatchUndo> _redo = new();

    private readonly Dictionary<(int x, int z), float[]> _activeBefore = new();
    private string _activeOpName = string.Empty;
    private int _minX, _minZ, _maxX, _maxZ;
    private bool _active;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public void BeginOperation(string name)
    {
        _activeOpName = name;
        _activeBefore.Clear();
        _minX = int.MaxValue;
        _minZ = int.MaxValue;
        _maxX = int.MinValue;
        _maxZ = int.MinValue;
        _active = true;
    }

    public void RecordSampleBeforeWrite(TerrainPaintMask mask, int gx, int gz)
    {
        if (!_active) return;
        var key = (gx, gz);
        if (_activeBefore.ContainsKey(key)) return;

        int layers = mask.LayerCount;
        var snap = new float[layers];
        int sampleIdx = gz * mask.Resolution + gx;
        for (int l = 0; l < layers; l++)
        {
            snap[l] = mask.Weights[l][sampleIdx];
        }
        _activeBefore[key] = snap;

        if (gx < _minX) _minX = gx;
        if (gx > _maxX) _maxX = gx;
        if (gz < _minZ) _minZ = gz;
        if (gz > _maxZ) _maxZ = gz;
    }

    public TerrainPaintPatchUndo? CommitOperation(TerrainPaintMask mask)
    {
        if (!_active) return null;
        _active = false;
        if (_activeBefore.Count == 0 || _maxX < _minX || _maxZ < _minZ) return null;

        int w = _maxX - _minX + 1;
        int h = _maxZ - _minZ + 1;
        int layers = mask.LayerCount;
        var before = new float[w * h * layers];
        var after = new float[w * h * layers];

        for (int dz = 0; dz < h; dz++)
        {
            int gz = _minZ + dz;
            for (int dx = 0; dx < w; dx++)
            {
                int gx = _minX + dx;
                int sIdx = gz * mask.Resolution + gx;
                int pBase = (dz * w + dx) * layers;
                _activeBefore.TryGetValue((gx, gz), out var bSnap);

                for (int l = 0; l < layers; l++)
                {
                    after[pBase + l] = mask.Weights[l][sIdx];
                    before[pBase + l] = bSnap is not null && l < bSnap.Length ? bSnap[l] : after[pBase + l];
                }
            }
        }

        _activeBefore.Clear();
        var cmd = new TerrainPaintPatchUndo(_activeOpName, mask.Resolution, layers, _minX, _minZ, w, h, before, after);
        _undo.Add(cmd);
        _redo.Clear();

        long total = _undo.Sum(c => c.MemoryBytes);
        while (total > MaxMemoryBytes && _undo.Count > 1)
        {
            total -= _undo[0].MemoryBytes;
            _undo.RemoveAt(0);
        }
        return cmd;
    }

    public bool Undo(TerrainPaintMask mask)
    {
        if (_undo.Count == 0) return false;
        var cmd = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        ApplyPatch(mask, cmd, useBefore: true);
        _redo.Add(cmd);
        return true;
    }

    public bool Redo(TerrainPaintMask mask)
    {
        if (_redo.Count == 0) return false;
        var cmd = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        ApplyPatch(mask, cmd, useBefore: false);
        _undo.Add(cmd);
        return true;
    }

    private static void ApplyPatch(TerrainPaintMask mask, TerrainPaintPatchUndo cmd, bool useBefore)
    {
        var src = useBefore ? cmd.BeforeWeights : cmd.AfterWeights;
        int layers = Math.Min(cmd.LayerCount, mask.LayerCount);
        for (int dz = 0; dz < cmd.Height; dz++)
        {
            int gz = cmd.MinZ + dz;
            if (gz < 0 || gz >= mask.Resolution) continue;
            for (int dx = 0; dx < cmd.Width; dx++)
            {
                int gx = cmd.MinX + dx;
                if (gx < 0 || gx >= mask.Resolution) continue;
                int sIdx = gz * mask.Resolution + gx;
                int pBase = (dz * cmd.Width + dx) * cmd.LayerCount;
                for (int l = 0; l < layers; l++)
                {
                    mask.Weights[l][sIdx] = src[pBase + l];
                }
            }
        }
    }
}

/// <summary>
/// Normalized multi-layer weight map for terrain texture splatting + binary persistence ("ENGWM001").
/// </summary>
public sealed class TerrainPaintMask
{
    private const string Magic = "ENGWM001";
    public int Resolution { get; }
    public List<TerrainMaterialLayer> Layers { get; } = new();
    public List<float[]> Weights { get; } = new();
    public List<float[]> OriginalWeights { get; } = new();
    public TerrainAutoLandscapeSettings AutoLandscape { get; set; } = new();

    public int LayerCount => Layers.Count;

    public TerrainPaintMask(int resolution)
    {
        Resolution = Math.Clamp(resolution, 9, 4097);
        AddLayer(new TerrainMaterialLayer { Id = "default", Name = "Material Padrão", AssetId = "builtin.checkerboard" }, fillWeight: 1f);
    }

    public int AddLayer(TerrainMaterialLayer layer, float fillWeight = 0f)
    {
        int existing = Layers.FindIndex(l => l.Id == layer.Id);
        if (existing >= 0) return existing;

        int count = Resolution * Resolution;
        var w = new float[count];
        var orig = new float[count];
        if (fillWeight > 0f)
        {
            Array.Fill(w, fillWeight);
            Array.Fill(orig, fillWeight);
        }
        Layers.Add(layer);
        Weights.Add(w);
        OriginalWeights.Add(orig);
        return Layers.Count - 1;
    }

    public bool RemoveLayer(string layerId)
    {
        if (layerId == "default" || Layers.Count <= 1) return false;
        int idx = Layers.FindIndex(l => l.Id == layerId);
        if (idx <= 0) return false;

        int count = Resolution * Resolution;
        for (int i = 0; i < count; i++)
        {
            Weights[0][i] += Weights[idx][i];
        }
        Layers.RemoveAt(idx);
        Weights.RemoveAt(idx);
        OriginalWeights.RemoveAt(idx);
        NormalizeAll();
        return true;
    }

    public int IndexOfLayer(string layerId) => Layers.FindIndex(l => l.Id == layerId);

    public void NormalizeSample(int sampleIdx)
    {
        float sum = 0f;
        for (int l = 0; l < Weights.Count; l++)
        {
            if (Weights[l][sampleIdx] < 0f) Weights[l][sampleIdx] = 0f;
            sum += Weights[l][sampleIdx];
        }
        if (sum <= 1e-5f)
        {
            Weights[0][sampleIdx] = 1f;
            for (int l = 1; l < Weights.Count; l++) Weights[l][sampleIdx] = 0f;
            return;
        }
        float inv = 1f / sum;
        for (int l = 0; l < Weights.Count; l++)
        {
            Weights[l][sampleIdx] *= inv;
        }
    }

    public void NormalizeAll()
    {
        int count = Resolution * Resolution;
        for (int i = 0; i < count; i++) NormalizeSample(i);
    }

    /// <summary>
    /// Builds a 512x512 RGBA8 weight texture for the four paintable PBR layers.
    /// G stores primary paint. Unused coverage retains the terrain base; B/A/R
    /// store painted layers 2/3/4. The shader's secondary texture slots use this order.
    /// </summary>
    public byte[] BuildGpuRgbaWeightTexture(int texSize = 512, bool preserveBase = true)
    {
        var rgba = new byte[texSize * texSize * 4];
        for (int z = 0; z < texSize; z++)
        {
            float gz = (float)z / Math.Max(texSize - 1, 1) * (Resolution - 1);
            int iz=(int)gz;
            int row=Math.Min(iz+1,Resolution-1)*Resolution;
            float fy=gz-iz;
            for (int x = 0; x < texSize; x++)
            {
                float gx = (float)x / Math.Max(texSize - 1, 1) * (Resolution - 1);
                int ix=(int)gx;
                int sIdx = iz * Resolution + ix;
                int dst = (z * texSize + x) * 4;
                int next=Math.Min(ix+1,Resolution-1);
                float fx=gx-ix;
                float Weight(int layer){
                    var w=Weights[layer];
                    float a=w[sIdx]+fx*(w[iz*Resolution+next]-w[sIdx]);
                    float b=w[row+ix]+fx*(w[row+next]-w[row+ix]);
                    return a+fy*(b-a);
                }

                // Manual strokes leave the original terrain visible outside the brush.
                float wPrimary = !preserveBase && Weights.Count>0 ? Weight(0) : 0f;
                if (Weights.Count > 1 && Layers[1].Visible)
                    wPrimary += Weight(1);
                float paintedSecondary1 = Weights.Count > 2 && Layers[2].Visible ? Weight(2) : 0f;
                float paintedSecondary2 = Weights.Count > 3 && Layers[3].Visible ? Weight(3) : 0f;
                float paintedSecondary3 = Weights.Count > 4 && Layers[4].Visible ? Weight(4) : 0f;
                // Intensity scales automatic distribution only. Multiplying manual
                // paint here made a full-strength brush unable to produce 100% of
                // its selected material (for example a 0.7 layer intensity capped it).
                float wSecondary1 = paintedSecondary1;
                float wSecondary2 = paintedSecondary2;
                float wSecondary3 = paintedSecondary3;

                float sum = Math.Max(wPrimary + wSecondary1 + wSecondary2 + wSecondary3, preserveBase ? 1f : 1e-5f);
                rgba[dst] = (byte)Math.Clamp((int)MathF.Round((wSecondary3 / sum) * 255f), 0, 255);
                rgba[dst + 1] = (byte)Math.Clamp((int)MathF.Round((wPrimary / sum) * 255f), 0, 255);
                rgba[dst + 2] = (byte)Math.Clamp((int)MathF.Round((wSecondary1 / sum) * 255f), 0, 255);
                rgba[dst + 3] = (byte)Math.Clamp((int)MathF.Round((wSecondary2 / sum) * 255f), 0, 255);
            }
        }
        return rgba;
    }

    public void SaveBinary(string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = filePath + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var bw = new BinaryWriter(fs, Encoding.UTF8, leaveOpen: false))
        {
            bw.Write(Encoding.ASCII.GetBytes(Magic));
            bw.Write(Resolution);
            bw.Write(Layers.Count);
            foreach (var l in Layers)
            {
                bw.Write(l.Id);
                bw.Write(l.Name);
                bw.Write(l.AssetId);
                bw.Write(l.MaterialPath ?? string.Empty);
                bw.Write(l.Visible);
                bw.Write(l.Locked);
                bw.Write(l.Intensity);
            }
            int byteLen = Resolution * Resolution * sizeof(float);
            var buf = new byte[byteLen];
            foreach (var w in Weights)
            {
                Buffer.BlockCopy(w, 0, buf, 0, byteLen);
                bw.Write(buf);
            }
        }
        File.Move(tmp, filePath, overwrite: true);
    }

    public static TerrainPaintMask LoadBinary(string filePath)
    {
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var br = new BinaryReader(fs, Encoding.UTF8, leaveOpen: false);
        var magic = Encoding.ASCII.GetString(br.ReadBytes(8));
        if (magic != Magic) throw new InvalidDataException("Cabeçalho de weight map inválido.");
        int res = br.ReadInt32();
        int count = br.ReadInt32();

        var mask = new TerrainPaintMask(res);
        mask.Layers.Clear();
        mask.Weights.Clear();
        mask.OriginalWeights.Clear();

        for (int i = 0; i < count; i++)
        {
            var layer = new TerrainMaterialLayer
            {
                Id = br.ReadString(),
                Name = br.ReadString(),
                AssetId = br.ReadString(),
                MaterialPath = br.ReadString(),
                Visible = br.ReadBoolean(),
                Locked = br.ReadBoolean(),
                Intensity = br.ReadSingle()
            };
            if (string.IsNullOrEmpty(layer.MaterialPath)) layer.MaterialPath = null;
            mask.Layers.Add(layer);
        }

        int byteLen = res * res * sizeof(float);
        for (int i = 0; i < count; i++)
        {
            var buf = br.ReadBytes(byteLen);
            var arr = new float[res * res];
            Buffer.BlockCopy(buf, 0, arr, 0, Math.Min(buf.Length, byteLen));
            mask.Weights.Add(arr);
            var orig = new float[res * res];
            Array.Copy(arr, orig, arr.Length);
            mask.OriginalWeights.Add(orig);
        }
        mask.NormalizeAll();
        return mask;
    }

    public TerrainMaterialLayerStack ExportLayerStack(TerrainMaterialBlendSettings? blend = null)
    {
        var stack = TerrainMaterialLayerStack.MigrateLegacy(Layers);
        if (blend is not null) stack.BlendSettings = blend.Clone();
        return stack;
    }

    public void ApplyLayerStackMetadata(TerrainMaterialLayerStack stack)
    {
        for (int i = 0; i < Layers.Count; i++)
        {
            var match = stack.Layers.FirstOrDefault(s => string.Equals(s.Id, Layers[i].Id, StringComparison.OrdinalIgnoreCase));
            if (match is null) continue;
            Layers[i].CategoryKey = match.CategoryKey;
            Layers[i].PhysicalScaleMeters = match.PhysicalScaleMeters;
            Layers[i].NormalStrength = match.NormalStrength;
            Layers[i].RoughnessScale = match.RoughnessScale;
            Layers[i].HeightBlendContrast = match.HeightBlendContrast;
            Layers[i].HeightInfluence = match.HeightInfluence;
            Layers[i].AutoDistribution = match.AutoDistribution;
            Layers[i].AltitudeMinMeters = match.AltitudeMinMeters;
            Layers[i].AltitudeMaxMeters = match.AltitudeMaxMeters;
            Layers[i].SlopeMinDegrees = match.SlopeMinDegrees;
            Layers[i].SlopeMaxDegrees = match.SlopeMaxDegrees;
            Layers[i].CurvatureInfluence = match.CurvatureInfluence;
            Layers[i].RegionalVariationStrength = match.RegionalVariationStrength;
            Layers[i].AntiTilingEnabled = match.AntiTilingEnabled;
            Layers[i].AntiTilingQuality = match.AntiTilingQuality;
            Layers[i].TriplanarEnabled = match.TriplanarEnabled;
            Layers[i].PreserveUvDirection = match.PreserveUvDirection;
            Layers[i].BlendPriority = match.BlendPriority;
            Layers[i].ManualPaintPriority = match.ManualPaintPriority;
            Layers[i].ResolutionLabel = match.ResolutionLabel;
            Layers[i].Intensity = match.Intensity;
            Layers[i].Visible = match.Visible;
        }
    }

    public bool MoveLayer(string layerId, int delta)
    {
        int idx = Layers.FindIndex(l => string.Equals(l.Id, layerId, StringComparison.OrdinalIgnoreCase));
        if (idx <= 0) return false;
        int target = Math.Clamp(idx + delta, 1, Layers.Count - 1);
        if (target == idx) return false;

        var layer = Layers[idx];
        var weight = Weights[idx];
        var orig = OriginalWeights[idx];
        Layers.RemoveAt(idx);
        Weights.RemoveAt(idx);
        OriginalWeights.RemoveAt(idx);
        Layers.Insert(target, layer);
        Weights.Insert(target, weight);
        OriginalWeights.Insert(target, orig);
        return true;
    }

    public static void SaveStackSidecar(string weightFilePath, TerrainMaterialLayerStack stack)
    {
        var opts = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web) { WriteIndented = true };
        string json = System.Text.Json.JsonSerializer.Serialize(stack, opts);
        string sidecar = weightFilePath + ".stack.json";
        string tmp = sidecar + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, sidecar, overwrite: true);
    }

    public static TerrainMaterialLayerStack? LoadStackSidecar(string weightFilePath)
    {
        string sidecar = weightFilePath + ".stack.json";
        if (!File.Exists(sidecar)) return null;
        var opts = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        return System.Text.Json.JsonSerializer.Deserialize<TerrainMaterialLayerStack>(File.ReadAllText(sidecar), opts);
    }

    public static void SaveAutoLandscapeSidecar(string weightFilePath, TerrainAutoLandscapeSettings settings)
    {
        var opts = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web) { WriteIndented = true };
        string sidecar = weightFilePath + ".auto.json";
        string tmp = sidecar + ".tmp";
        File.WriteAllText(tmp, System.Text.Json.JsonSerializer.Serialize(settings, opts));
        File.Move(tmp, sidecar, overwrite: true);
    }

    public static TerrainAutoLandscapeSettings? LoadAutoLandscapeSidecar(string weightFilePath)
    {
        string sidecar = weightFilePath + ".auto.json";
        if (!File.Exists(sidecar)) return null;
        var opts = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        return System.Text.Json.JsonSerializer.Deserialize<TerrainAutoLandscapeSettings>(File.ReadAllText(sidecar), opts);
    }
}

public enum TerrainAutoLandscapePreset
{
    PaisagemNatural,
    MontanhasRochosas,
    ColinasVerdes,
    ValeNatural,
    TerrenoArido
}

/// <summary>Persisted, deterministic auto-landscape layer distribution settings.</summary>
public sealed class TerrainAutoLandscapeSettings
{
    public bool Enabled { get; set; }
    public TerrainAutoLandscapePreset Preset { get; set; } = TerrainAutoLandscapePreset.PaisagemNatural;
    public int Seed { get; set; } = 1337;
    public float TransitionWidthDegrees { get; set; } = 8f;
    public float NoiseStrength { get; set; } = 0.35f;
    public float NoiseScale { get; set; } = 0.012f;
    public float CurvatureStrength { get; set; } = 0.35f;

    public TerrainAutoLandscapeSettings Clone() => (TerrainAutoLandscapeSettings)MemberwiseClone();
}

/// <summary>
/// Real-time terrain material painting system supporting 11 tools, FPS-independent stroke interpolation,
/// slope/altitude masks, procedural painting, and dirty-patch undo/redo.
/// </summary>
public sealed class TerrainPaintSystem
{
    private readonly TerrainBrush _brush = new();
    private Vector3 _lastWorldPos;
    private bool _strokeActive;

    public void BeginStroke(
        TerrainData terrain,
        TerrainPaintMask mask,
        TerrainPaintTool tool,
        Vector3 worldPos,
        TerrainBrushSettings brushSettings,
        TerrainPaintSettings paintSettings,
        TerrainPaintHistory history)
    {
        _strokeActive = true;
        _lastWorldPos = worldPos;

        if (tool == TerrainPaintTool.Eyedropper)
        {
            terrain.Heightmap.WorldToGridFloat(worldPos.X, worldPos.Z, out float gx, out float gz);
            int ix = Math.Clamp((int)MathF.Round(gx), 0, mask.Resolution - 1);
            int iz = Math.Clamp((int)MathF.Round(gz), 0, mask.Resolution - 1);
            int sIdx = iz * mask.Resolution + ix;
            int bestLayer = 0;
            float bestW = -1f;
            for (int l = 0; l < mask.LayerCount; l++)
            {
                if (mask.Weights[l][sIdx] > bestW)
                {
                    bestW = mask.Weights[l][sIdx];
                    bestLayer = l;
                }
            }
            paintSettings.ActiveLayerId = mask.Layers[bestLayer].Id;
            _strokeActive = false;
            return;
        }

        history.BeginOperation($"Pintura: {tool}");
        ApplyDab(terrain, mask, tool, worldPos, 1f / 30f, brushSettings, paintSettings, history);
    }

    public void ContinueStroke(
        TerrainData terrain,
        TerrainPaintMask mask,
        TerrainPaintTool tool,
        Vector3 worldPos,
        float deltaSeconds,
        TerrainBrushSettings brushSettings,
        TerrainPaintSettings paintSettings,
        TerrainPaintHistory history)
    {
        if (!_strokeActive) return;
        float dt = Math.Clamp(deltaSeconds, 0.001f, 0.1f);
        float dist = Vector2.Distance(new Vector2(_lastWorldPos.X, _lastWorldPos.Z), new Vector2(worldPos.X, worldPos.Z));
        float spacing = Math.Max(brushSettings.RadiusMeters * Math.Clamp(brushSettings.Spacing, 0.05f, 1.5f), 0.35f);
        int steps = Math.Clamp((int)MathF.Floor(dist / spacing), 1, 16);

        if (dist < 0.05f)
        {
            ApplyDab(terrain, mask, tool, worldPos, dt, brushSettings, paintSettings, history);
        }
        else
        {
            float subDt = dt / steps;
            for (int i = 1; i <= steps; i++)
            {
                var p = Vector3.Lerp(_lastWorldPos, worldPos, (float)i / steps);
                ApplyDab(terrain, mask, tool, p, subDt, brushSettings, paintSettings, history);
            }
        }
        _lastWorldPos = worldPos;
    }

    public TerrainPaintPatchUndo? EndStroke(TerrainPaintMask mask, TerrainPaintHistory history)
    {
        if (!_strokeActive) return null;
        _strokeActive = false;
        return history.CommitOperation(mask);
    }

    public void FillLayer(TerrainPaintMask mask, string layerId, TerrainPaintHistory history)
    {
        int targetIdx = mask.IndexOfLayer(layerId);
        if (targetIdx < 0 || mask.Layers[targetIdx].Locked) return;

        history.BeginOperation($"Preencher: {mask.Layers[targetIdx].Name}");
        int count = mask.Resolution * mask.Resolution;
        for (int gz = 0; gz < mask.Resolution; gz++)
        {
            for (int gx = 0; gx < mask.Resolution; gx++)
            {
                int i = gz * mask.Resolution + gx;
                history.RecordSampleBeforeWrite(mask, gx, gz);
                for (int l = 0; l < mask.LayerCount; l++)
                {
                    mask.Weights[l][i] = l == targetIdx ? 1f : 0f;
                }
            }
        }
        history.CommitOperation(mask);
    }

    private void ApplyDab(
        TerrainData terrain,
        TerrainPaintMask mask,
        TerrainPaintTool tool,
        Vector3 worldPos,
        float dt,
        TerrainBrushSettings brush,
        TerrainPaintSettings paint,
        TerrainPaintHistory history)
    {
        int layerIdx = mask.IndexOfLayer(paint.ActiveLayerId);
        if (layerIdx < 0) layerIdx = 0;
        if (mask.Layers[layerIdx].Locked) return;

        var hm = terrain.Heightmap;
        int res = hm.Resolution;
        hm.WorldToGridFloat(worldPos.X, worldPos.Z, out float cgx, out float cgz);
        int rx = (int)MathF.Ceiling(brush.RadiusMeters / Math.Max(hm.StepX, 0.1f));
        int rz = (int)MathF.Ceiling(brush.RadiusMeters / Math.Max(hm.StepZ, 0.1f));
        int xMin = Math.Clamp((int)MathF.Floor(cgx) - rx, 0, res - 1);
        int xMax = Math.Clamp((int)MathF.Ceiling(cgx) + rx, 0, res - 1);
        int zMin = Math.Clamp((int)MathF.Floor(cgz) - rz, 0, res - 1);
        int zMax = Math.Clamp((int)MathF.Ceiling(cgz) + rz, 0, res - 1);

        float rate = Math.Clamp(brush.Strength * paint.Opacity * Math.Max(dt * 10f, 0.08f), 0.01f, 1f);
        int replaceIdx = Math.Max(0, mask.IndexOfLayer(paint.ReplaceTargetLayerId));

        for (int gz = zMin; gz <= zMax; gz++)
        {
            for (int gx = xMin; gx <= xMax; gx++)
            {
                hm.GridToWorld(gx, gz, out float wx, out float wz);
                float w = _brush.EvaluateWeight(wx - worldPos.X, wz - worldPos.Z, brush);
                if (w <= 1e-4f) continue;

                int sIdx = gz * res + gx;

                if (tool == TerrainPaintTool.SlopeMask)
                {
                    float slope = hm.SampleSlopeDegrees(wx, wz);
                    if (slope < paint.MinSlopeDegrees || slope > paint.MaxSlopeDegrees) continue;
                }
                else if (tool == TerrainPaintTool.AltitudeMask)
                {
                    float alt = hm.WorldOffset.Y + hm.Heights[sIdx];
                    if (alt < paint.MinAltitudeMeters || alt > paint.MaxAltitudeMeters) continue;
                }
                else if (tool == TerrainPaintTool.Procedural)
                {
                    float slope = hm.SampleSlopeDegrees(wx, wz);
                    float alt = hm.WorldOffset.Y + hm.Heights[sIdx];
                    if (slope < paint.MinSlopeDegrees || slope > paint.MaxSlopeDegrees) continue;
                    if (alt < paint.MinAltitudeMeters || alt > paint.MaxAltitudeMeters) continue;
                    float n = TerrainNoise.FbmValue(wx * paint.ProceduralNoiseScale, wz * paint.ProceduralNoiseScale, paint.ProceduralSeed, 3, 2f, 0.5f) * 0.5f + 0.5f;
                    w *= Math.Clamp(n, 0.1f, 1f);
                }

                history.RecordSampleBeforeWrite(mask, gx, gz);
                float step = Math.Clamp(w * rate, 0f, 1f);

                switch (tool)
                {
                    case TerrainPaintTool.Erase:
                        float removed = Math.Min(mask.Weights[layerIdx][sIdx], step);
                        mask.Weights[layerIdx][sIdx] -= removed;
                        if (layerIdx > 0) mask.Weights[0][sIdx] += removed;
                        break;

                    case TerrainPaintTool.Smooth:
                        if (gx > 0 && gx < res - 1 && gz > 0 && gz < res - 1)
                        {
                            for (int l = 0; l < mask.LayerCount; l++)
                            {
                                float avg = (mask.Weights[l][sIdx - 1] + mask.Weights[l][sIdx + 1] + mask.Weights[l][sIdx - res] + mask.Weights[l][sIdx + res]) * 0.25f;
                                mask.Weights[l][sIdx] += (avg - mask.Weights[l][sIdx]) * step;
                            }
                        }
                        break;

                    case TerrainPaintTool.Replace:
                        float curRep = mask.Weights[replaceIdx][sIdx];
                        float move = Math.Min(curRep, step);
                        mask.Weights[replaceIdx][sIdx] -= move;
                        mask.Weights[layerIdx][sIdx] += move;
                        break;

                    case TerrainPaintTool.Restore:
                        for (int l = 0; l < mask.LayerCount; l++)
                        {
                            mask.Weights[l][sIdx] += (mask.OriginalWeights[l][sIdx] - mask.Weights[l][sIdx]) * step;
                        }
                        break;

                    default: // Paint, SlopeMask, AltitudeMask, Procedural, Stamp
                        float target = Math.Min(1f, mask.Weights[layerIdx][sIdx] + step);
                        float remaining = Math.Max(0f, 1f - target);
                        float otherSum = 0f;
                        for (int l = 0; l < mask.LayerCount; l++)
                        {
                            if (l != layerIdx) otherSum += mask.Weights[l][sIdx];
                        }
                        mask.Weights[layerIdx][sIdx] = target;
                        if (otherSum > 1e-5f)
                        {
                            float scale = remaining / otherSum;
                            for (int l = 0; l < mask.LayerCount; l++)
                            {
                                if (l != layerIdx) mask.Weights[l][sIdx] *= scale;
                            }
                        }
                        break;
                }

                mask.NormalizeSample(sIdx);
            }
        }
    }
}
