using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Engine.Assets;
using Engine.Core;
using Engine.Graphics;
using Engine.Scene;
using Engine.Terrain;

namespace Engine.Editor.Bridge;

public sealed record LandscapeStateDto(
    string Mode,
    string ActiveTool,
    string EffectiveTool,
    string? ActiveTerrainId,
    bool HasRaycastHit,
    Vector3 HitWorldPos,
    Vector3 HitNormal,
    float HitSlopeDegrees,
    TerrainBrushHit LastHit,
    bool IsSculpting,
    bool IsTwoButtonLowering,
    TerrainBrushSettings Brush,
    IReadOnlyList<TerrainBrushPreset> Presets,
    string? ResolutionWarning,
    TerrainStats? Stats,
    TerrainRampState Ramp,
    bool CanUndo,
    bool CanRedo,
    IReadOnlyList<TerrainHistoryEntryDto> History,
    bool ErosionRunning,
    float ErosionProgress
);

/// <summary>
/// Manages interactive Landscape Editor state, multi-chunk terrains, real raycasting,
/// dual-button camera conflict resolution, 3D brush preview, undo/redo, and heightmap persistence.
/// </summary>
public sealed class TerrainEditorController
{
    private readonly Dictionary<string, TerrainData> _terrains = new();
    private readonly Dictionary<string, TerrainHistory> _histories = new();
    private readonly Dictionary<string, int[]> _uploadedChunkLods = new();
    private readonly TerrainSculptSystem _sculpt = new();
    private readonly Dictionary<string, TerrainPaintMask> _paintMasks = new();
    private readonly Dictionary<string, TerrainPaintHistory> _paintHistories = new();
    private readonly TerrainPaintSystem _paintSystem = new();
    private readonly TerrainPaintSettings _paintSettings = new();
    private TerrainPaintTool _activePaintTool = TerrainPaintTool.Paint;
    private PbrMaterialTuning _layer1Tuning = new();
    private bool _paintWeightDirty = true;
    private bool _terrainCurvatureDirty = true;
    private bool _paintTexturesDirty;
    private bool _materialOriginalMode;
    private string? _layer1AlbedoPath;
    private string? _layer1NormalPath;
    private string? _layer1RoughnessPath;
    private string? _layer1AoPath;
    private string? _layer1DisplacementPath;
    private string? _layer1MetallicPath;
    private string? _layer1EmissivePath;
    private string? _layer1ClearCoatPath;
    private string? _layer1ClearCoatRoughnessPath;
    private string? _layer1MesoModulationPath;
    private string? _layer1RegionalModulationPath;
    private string? _layer1MacroModulationPath;
    private string? _layer1MesoNormalPath;
    private string? _layer1MaterialDocumentPath;
    private PbrMaterialStatistics _layer1Statistics = new();

    private LandscapeEditorMode _mode = LandscapeEditorMode.Select;
    private TerrainSculptTool _activeTool = TerrainSculptTool.Sculpt;
    private readonly TerrainBrushSettings _brush = new();
    private string? _activeTerrainId;

    private TerrainBrushHit _lastHit = new();
    private Vector3 _lastRayOrigin;
    private Vector3 _lastRayDir = -Vector3.UnitZ;
    private readonly List<TerrainBrushPreset> _customPresets = new();
    private bool _sculptedThisFrame;

    private bool _hasHit => _lastHit.IsValid;
    private Vector3 _hitWorldPos => _lastHit.WorldPosition;
    private Vector3 _hitNormal => _lastHit.Normal;
    private float _hitSlopeDeg => _lastHit.SlopeDegrees;

    private bool _leftDown;
    private bool _rightDown;
    private bool _shiftDown;
    private bool _twoButtonLowerActive;
    private bool _selectionDragging;
    private Vector3 _selectionStartWorld;

    private DateTime _lastRenderTimeUtc = DateTime.UtcNow;
    private DateTime _lastFogHeightfieldUploadUtc = DateTime.MinValue;
    private bool _heightfieldDirtyForFog = true;
    private double _lastStatsUpdateMs;

    private CancellationTokenSource? _erosionCts;
    private volatile bool _erosionRunning;
    private float _erosionProgress;

    public static readonly IReadOnlyList<TerrainBrushPreset> BuiltInPresets = new[]
    {
        new TerrainBrushPreset("colina_natural", "Colina Natural", 40f, 0.30f, 0.85f, TerrainBrushFalloffProfile.Smooth, 24f, true, 0.22f),
        new TerrainBrushPreset("montanha_suave", "Montanha Suave", 100f, 0.45f, 0.80f, TerrainBrushFalloffProfile.BroadHill, 32f, true, 0.25f),
        new TerrainBrushPreset("pequenas_irregularidades", "Pequenas Irregularidades", 5f, 0.15f, 0.90f, TerrainBrushFalloffProfile.Gaussian, 12f, false, 0.15f),
        new TerrainBrushPreset("escultura_precisa", "Escultura Precisa", 2f, 0.10f, 0.60f, TerrainBrushFalloffProfile.Linear, 10f, false, 0.10f)
    };

    public LandscapeEditorMode Mode => _mode;
    public TerrainSculptTool ActiveTool => _activeTool;
    public TerrainBrushSettings Brush => _brush;
    public string? ActiveTerrainId => _activeTerrainId;
    public bool IsSculptModeActive => _mode == LandscapeEditorMode.Sculpt;
    public bool IsPaintModeActive => _mode == LandscapeEditorMode.Paint;
    public bool IsSculptingActive => (_mode == LandscapeEditorMode.Sculpt || _mode == LandscapeEditorMode.Paint) && _leftDown;
    public bool ShouldSuspendCameraLook => (_mode == LandscapeEditorMode.Sculpt || _mode == LandscapeEditorMode.Paint) && (_leftDown || _twoButtonLowerActive);
    public TerrainPaintSettings PaintSettings => _paintSettings;
    public bool MaterialOriginalMode => _materialOriginalMode;
    public TerrainPaintTool ActivePaintTool => _activePaintTool;
    public PbrMaterialTuning Layer1Tuning => _layer1Tuning;
    public bool HasHit => _hasHit;
    public Vector3 HitWorldPos => _hitWorldPos;

    public void Clear()
    {
        CancelErosion();
        _terrains.Clear();
        _histories.Clear();
        _uploadedChunkLods.Clear();
        _sculpt.ClearRamp();
        _lastHit = new TerrainBrushHit();
        _leftDown = false;
        _rightDown = false;
        _twoButtonLowerActive = false;
        _selectionDragging = false;
        _activeTerrainId = null;
        _heightfieldDirtyForFog = true;
    }

    public TerrainData? TryGetTerrainData(string entityId) =>
        _terrains.TryGetValue(entityId, out var data) ? data : null;

    public TerrainHistory GetOrCreateHistory(string entityId)
    {
        if (!_histories.TryGetValue(entityId, out var hist))
        {
            hist = new TerrainHistory();
            _histories[entityId] = hist;
        }
        return hist;
    }

    public TerrainData EnsureTerrainData(SceneEntity entity, string? projectDirectory)
    {
        if (entity.Terrain is null)
            throw new InvalidOperationException("Entidade não possui componente de terreno.");

        if (_terrains.TryGetValue(entity.Id, out var existing))
        {
            if (Vector3.DistanceSquared(existing.Heightmap.WorldOffset, entity.Transform.Position) > 1e-6f)
            {
                existing.Heightmap.WorldOffset = entity.Transform.Position;
                existing.UpdateAllBounds();
            }
            if (existing.Heightmap.Resolution != entity.Terrain.Resolution ||
                MathF.Abs(existing.Heightmap.WidthMeters - entity.Terrain.WidthMeters) > 0.01f ||
                MathF.Abs(existing.Heightmap.LengthMeters - entity.Terrain.LengthMeters) > 0.01f)
            {
                existing.Heightmap.ResizePreservingShape(entity.Terrain.Resolution, entity.Terrain.WidthMeters, entity.Terrain.LengthMeters);
                existing.RebuildChunkGrid();
                _heightfieldDirtyForFog = true;
            }
            return existing;
        }

        int chunkQuads = Math.Clamp(entity.Terrain.ChunkSizeQuads, 16, 128);
        var hm = new TerrainHeightmap(
            entity.Terrain.Resolution,
            entity.Terrain.WidthMeters,
            entity.Terrain.LengthMeters,
            entity.Terrain.MinHeightMeters,
            entity.Terrain.MaxHeightMeters)
        {
            WorldOffset = entity.Transform.Position
        };

        if (!string.IsNullOrWhiteSpace(projectDirectory) && !string.IsNullOrWhiteSpace(entity.Terrain.HeightmapRelativePath))
        {
            var fullPath = Path.Combine(projectDirectory, entity.Terrain.HeightmapRelativePath);
            if (File.Exists(fullPath))
            {
                hm = TerrainHeightmap.LoadBinary(fullPath);
                hm.WorldOffset = entity.Transform.Position;
            }
        }

        if (entity.Terrain.HeightmapRelativePath is { Length: > 0 } relative && string.IsNullOrWhiteSpace(projectDirectory))
            throw new InvalidOperationException("Não é possível importar heightmap para uma cena sem diretório de projeto persistente.");

        var data = new TerrainData(entity.Id, hm, chunkQuads);
        _terrains[entity.Id] = data;
        GetOrCreateHistory(entity.Id);
        _activeTerrainId ??= entity.Id;
        _heightfieldDirtyForFog = true;
        var loadedMask = GetOrCreatePaintMask(data, projectDirectory);
        var pbrLayer = loadedMask.Layers.Skip(1).FirstOrDefault(l => !string.IsNullOrWhiteSpace(l.MaterialPath) && Directory.Exists(l.MaterialPath));
        if (pbrLayer is not null)
            AddMaterialLayer(data, projectDirectory, pbrLayer.AssetId, pbrLayer.Name, pbrLayer.MaterialPath!);
        return data;
    }

    public void RegisterPrebuiltTerrain(string entityId, TerrainData data, string? projectDirectory = null)
    {
        _terrains[entityId] = data;
        GetOrCreateHistory(entityId);
        _activeTerrainId = entityId;
        _heightfieldDirtyForFog = true;
        if (!string.IsNullOrWhiteSpace(projectDirectory))
        {
            SaveTerrainBinary(entityId, projectDirectory);
        }
    }

    public void ReplaceTerrainHeightmap(string entityId, TerrainHeightmap heightmap)
    {
        if (!_terrains.TryGetValue(entityId, out var terrain))
            throw new InvalidOperationException("Os dados do terreno não foram inicializados para substituir o heightmap.");
        heightmap.WorldOffset = terrain.Heightmap.WorldOffset;
        terrain.ReplaceHeightmap(heightmap);
        _heightfieldDirtyForFog = true;
    }

    public void SaveAllTerrains(SceneDocument scene, string projectDirectory)
    {
        foreach (var entity in scene.Entities)
        {
            if (entity.Kind != EntityKind.Terrain || entity.Terrain is null) continue;
            if (!_terrains.TryGetValue(entity.Id, out var data)) continue;

            var relH = string.IsNullOrWhiteSpace(entity.Terrain.HeightmapRelativePath)
                ? Path.Combine("Heightmaps", $"{entity.Id}.heightmap")
                : entity.Terrain.HeightmapRelativePath;
            var fullH = Path.Combine(projectDirectory, relH);

            data.Heightmap.SaveBinary(fullH, includeOriginal: true);
            if (_paintMasks.TryGetValue(entity.Id, out var paintMask))
            {
                var fullW = Path.Combine(projectDirectory, "WeightMaps", $"{entity.Id}.weights");
                paintMask.SaveBinary(fullW);
                TerrainPaintMask.SaveAutoLandscapeSidecar(fullW, paintMask.AutoLandscape);
                TerrainPaintMask.SaveStackSidecar(fullW, paintMask.ExportLayerStack());
            }
            entity.Terrain.HeightmapRelativePath = relH.Replace('\\', '/');
            entity.Terrain.OriginalHeightmapRelativePath = relH.Replace('\\', '/');
            entity.Terrain.MinHeightMeters = data.Heightmap.MinHeightMeters;
            entity.Terrain.MaxHeightMeters = data.Heightmap.MaxHeightMeters;
            entity.Terrain.Resolution = data.Heightmap.Resolution;
            entity.Terrain.WidthMeters = data.Heightmap.WidthMeters;
            entity.Terrain.LengthMeters = data.Heightmap.LengthMeters;
        }
    }

    private void SaveTerrainBinary(string entityId, string projectDirectory)
    {
        if (!_terrains.TryGetValue(entityId, out var data)) return;
        var fullH = Path.Combine(projectDirectory, "Heightmaps", $"{entityId}.heightmap");
        data.Heightmap.SaveBinary(fullH, includeOriginal: true);
        if (_paintMasks.TryGetValue(entityId, out var paintMask))
        {
            var fullW = Path.Combine(projectDirectory, "WeightMaps", $"{entityId}.weights");
            paintMask.SaveBinary(fullW);
            TerrainPaintMask.SaveAutoLandscapeSidecar(fullW, paintMask.AutoLandscape);
            TerrainPaintMask.SaveStackSidecar(fullW, paintMask.ExportLayerStack());
        }
    }

    public void RemoveTerrain(string entityId, IViewportRenderer renderer)
    {
        if (_terrains.Remove(entityId, out var data))
        {
            foreach (var ch in data.EnumerateChunks())
            {
                renderer.RemoveMesh(ch.MeshId);
            }
        }
        renderer.RemoveMesh(entityId); // clean legacy key if any
        _histories.Remove(entityId);
        _uploadedChunkLods.Remove(entityId);
        if (_activeTerrainId == entityId) _activeTerrainId = _terrains.Keys.FirstOrDefault();
        _heightfieldDirtyForFog = true;
    }

    public TerrainData? ResolveActiveTerrain(SceneDocument? scene, string? projectDirectory = null)
    {
        if (scene is null) return null;

        var selected = scene.Entities.FirstOrDefault(e => e.Id == scene.SelectedEntityId && e.Kind == EntityKind.Terrain && e.Terrain is not null);
        if (selected is not null)
        {
            _activeTerrainId = selected.Id;
            return EnsureTerrainData(selected, projectDirectory);
        }

        if (!string.IsNullOrEmpty(_activeTerrainId))
        {
            var byId = scene.Entities.FirstOrDefault(e => e.Id == _activeTerrainId && e.Kind == EntityKind.Terrain && e.Terrain is not null);
            if (byId is not null) return EnsureTerrainData(byId, projectDirectory);
        }

        var first = scene.Entities.FirstOrDefault(e => e.Kind == EntityKind.Terrain && e.Terrain is not null);
        if (first is not null)
        {
            _activeTerrainId = first.Id;
            return EnsureTerrainData(first, projectDirectory);
        }
        return null;
    }

    public void SetMode(LandscapeEditorMode mode, SceneDocument? scene, string? projectDirectory)
    {
        if (_mode == mode) return;
        EndAnyActiveStroke(scene);
        _mode = mode;
        if (mode == LandscapeEditorMode.Sculpt || mode == LandscapeEditorMode.Paint)
        {
            var t = ResolveActiveTerrain(scene, projectDirectory);
            if (t is not null && scene is not null)
            {
                scene.SelectedEntityId = t.EntityId;
                if (mode == LandscapeEditorMode.Paint)
                {
                    GetOrCreatePaintMask(t, projectDirectory);
                }
            }
        }
        else
        {
            _lastHit = new TerrainBrushHit();
            _sculpt.ClearRamp();
        }
    }

    public IReadOnlyList<TerrainBrushPreset> GetAllPresets()
    {
        var list = new List<TerrainBrushPreset>(BuiltInPresets.Count + _customPresets.Count);
        list.AddRange(BuiltInPresets);
        list.AddRange(_customPresets);
        return list;
    }

    public bool ApplyPreset(string presetId)
    {
        var p = GetAllPresets().FirstOrDefault(x => string.Equals(x.Id, presetId, StringComparison.OrdinalIgnoreCase));
        if (p is null) return false;
        _brush.ActivePresetId = p.Id;
        _brush.RadiusMeters = p.RadiusMeters;
        _brush.Strength = p.Strength;
        _brush.Falloff = p.Falloff;
        _brush.FalloffProfile = p.FalloffProfile;
        _brush.RaiseSpeedMps = p.RaiseSpeedMps;
        _brush.AutoSmoothEnabled = p.AutoSmoothEnabled;
        _brush.AutoSmoothStrength = p.AutoSmoothStrength;
        return true;
    }

    public TerrainBrushPreset SaveCustomPreset(string name)
    {
        var cleanName = string.IsNullOrWhiteSpace(name) ? $"Preset {_customPresets.Count + 1}" : name.Trim();
        var id = "custom_" + Guid.NewGuid().ToString("N")[..8];
        var preset = new TerrainBrushPreset(
            id, cleanName, _brush.RadiusMeters, _brush.Strength, _brush.Falloff,
            _brush.FalloffProfile, _brush.RaiseSpeedMps, _brush.AutoSmoothEnabled, _brush.AutoSmoothStrength, IsCustom: true);
        _customPresets.Add(preset);
        _brush.ActivePresetId = id;
        return preset;
    }

    public void MarkNewRenderFrame()
    {
        _sculptedThisFrame = false;
    }

    public void SetActiveTool(TerrainSculptTool tool)
    {
        _activeTool = tool;
        if (tool != TerrainSculptTool.Ramp)
        {
            _sculpt.ClearRamp();
        }
    }

    public TerrainSculptTool GetEffectiveTool(bool shiftDown)
    {
        if (_twoButtonLowerActive || (_mode == LandscapeEditorMode.Sculpt && _leftDown && _rightDown && _activeTool == TerrainSculptTool.Sculpt))
        {
            return TerrainSculptTool.Lower;
        }
        if (shiftDown && _activeTool != TerrainSculptTool.Select && _activeTool != TerrainSculptTool.Ramp)
        {
            return TerrainSculptTool.Smooth;
        }
        return _activeTool;
    }

    private void UpdateHitFromRay(
        TerrainData terrain,
        Vector3 rayOrigin,
        Vector3 rayDir,
        float mouseLocalX,
        float mouseLocalY,
        float viewportW,
        float viewportH,
        Matrix4x4 viewProj)
    {
        _lastRayOrigin = rayOrigin;
        _lastRayDir = rayDir;
        var hit = TerrainRaycaster.RaycastTerrainHit(terrain, rayOrigin, rayDir, 25000f);
        if (!hit.IsValid)
        {
            _lastHit = hit;
            return;
        }

        hit.MouseLocalX = mouseLocalX;
        hit.MouseLocalY = mouseLocalY;
        if (viewportW > 1f && viewportH > 1f && viewProj != Matrix4x4.Identity &&
            ViewportGizmoController.ProjectWorldToScreen(hit.WorldPosition, viewProj, viewportW, viewportH, out float sx, out float sy, out float nx, out float ny))
        {
            hit.NdcX = nx;
            hit.NdcY = ny;
            float dx = sx - mouseLocalX;
            float dy = sy - mouseLocalY;
            hit.ReprojectionErrorPx = MathF.Sqrt(dx * dx + dy * dy);
        }
        else if (viewportW > 1f && viewportH > 1f)
        {
            hit.NdcX = (mouseLocalX / viewportW) * 2f - 1f;
            hit.NdcY = 1f - (mouseLocalY / viewportH) * 2f;
        }
        _lastHit = hit;
    }

    public bool HandlePointerDown(
        SceneDocument? scene,
        Vector3 rayOrigin,
        Vector3 rayDir,
        bool isLeft,
        bool isRight,
        bool shiftDown,
        out bool consumedForTerrain,
        out bool terrainModified,
        float mouseLocalX = 0f,
        float mouseLocalY = 0f,
        float viewportW = 0f,
        float viewportH = 0f,
        Matrix4x4 viewProj = default)
    {
        consumedForTerrain = false;
        terrainModified = false;
        _shiftDown = shiftDown;
        if (isLeft) _leftDown = true;
        if (isRight) _rightDown = true;

        if ((_mode != LandscapeEditorMode.Sculpt && _mode != LandscapeEditorMode.Paint) || scene is null) return false;
        var terrain = ResolveActiveTerrain(scene, null);
        if (terrain is null) return false;

        UpdateHitFromRay(terrain, rayOrigin, rayDir, mouseLocalX, mouseLocalY, viewportW, viewportH, viewProj);
        bool hitNow = _lastHit.IsValid;
        var hitPos = _lastHit.WorldPosition;

        if (_mode == LandscapeEditorMode.Paint)
        {
            if (_leftDown && _rightDown) _twoButtonLowerActive = true;
            if (!_leftDown || !hitNow) return false;
            consumedForTerrain = true;
            terrainModified = TickPaint(terrain, null, 1f / 60f);
            return true;
        }

        // Case A: User is holding RMB (camera look) and clicks LMB -> immediately suspend camera, recalculate raycast, start lowering!
        if (_leftDown && _rightDown)
        {
            _twoButtonLowerActive = true;
            if (!hitNow) return false;

            var hist = GetOrCreateHistory(terrain.EntityId);
            if (hist.IsStrokeActive)
            {
                _sculpt.EndStroke(terrain, hist);
            }
            _sculpt.BeginStroke(terrain, TerrainSculptTool.Lower, hitPos, _brush, hist);
            _sculptedThisFrame = true;
            consumedForTerrain = true;
            terrainModified = true;
            _terrainCurvatureDirty = true;
            _heightfieldDirtyForFog = true;
            return true;
        }

        // Case B: Only LMB down -> begin tool stroke or area selection
        if (isLeft && !_rightDown)
        {
            if (!hitNow) return false;

            if (_activeTool == TerrainSculptTool.Flatten && _brush.FlattenTarget == TerrainFlattenTarget.Eyedropper)
            {
                _brush.FlattenHeightMeters = hitPos.Y - terrain.Heightmap.WorldOffset.Y;
            }

            if (_activeTool == TerrainSculptTool.Select &&
                (_brush.SelectionMode == TerrainSelectionMode.Rectangle || _brush.SelectionMode == TerrainSelectionMode.Circle))
            {
                _selectionDragging = true;
                _selectionStartWorld = hitPos;
                consumedForTerrain = true;
                return true;
            }

            var effectiveTool = GetEffectiveTool(shiftDown);
            var hist = GetOrCreateHistory(terrain.EntityId);
            _sculpt.BeginStroke(terrain, effectiveTool, hitPos, _brush, hist);
            _sculptedThisFrame = true;
            consumedForTerrain = true;
            terrainModified = true;
            _terrainCurvatureDirty = true;
            _heightfieldDirtyForFog = true;
            return true;
        }

        return false;
    }

    public bool HandlePointerMove(
        SceneDocument? scene,
        Vector3 rayOrigin,
        Vector3 rayDir,
        bool leftDown,
        bool rightDown,
        bool shiftDown,
        float deltaSeconds,
        out bool terrainModified,
        float mouseLocalX = 0f,
        float mouseLocalY = 0f,
        float viewportW = 0f,
        float viewportH = 0f,
        Matrix4x4 viewProj = default)
    {
        terrainModified = false;
        _leftDown = leftDown;
        _rightDown = rightDown;
        _shiftDown = shiftDown;

        if ((_mode != LandscapeEditorMode.Sculpt && _mode != LandscapeEditorMode.Paint) || scene is null)
        {
            _lastHit = new TerrainBrushHit();
            return false;
        }

        var terrain = ResolveActiveTerrain(scene, null);
        if (terrain is null)
        {
            _lastHit = new TerrainBrushHit();
            return false;
        }

        UpdateHitFromRay(terrain, rayOrigin, rayDir, mouseLocalX, mouseLocalY, viewportW, viewportH, viewProj);
        bool hitNow = _lastHit.IsValid;
        var hitPos = _lastHit.WorldPosition;

        if (_leftDown && _rightDown)
        {
            _twoButtonLowerActive = true;
        }
        else if (!_rightDown)
        {
            _twoButtonLowerActive = false;
        }

        if (_mode == LandscapeEditorMode.Paint)
        {
            if (_leftDown && hitNow && !_sculptedThisFrame && deltaSeconds > 0.0005f)
            {
                terrainModified = TickPaint(terrain, null, deltaSeconds);
                _sculptedThisFrame = true;
            }
            return _leftDown && hitNow;
        }

        if (_selectionDragging && _leftDown && hitNow)
        {
            return true;
        }

        if (_leftDown && hitNow)
        {
            // Sculpt stroke accumulation happens at most once per rendered frame using real frame deltaSeconds
            if (!_sculptedThisFrame && deltaSeconds > 0.0005f)
            {
                var effective = GetEffectiveTool(shiftDown);
                var hist = GetOrCreateHistory(terrain.EntityId);
                _sculpt.ContinueStroke(terrain, effective, hitPos, deltaSeconds, _brush, hist);
                _sculptedThisFrame = true;
                terrainModified = true;
                _terrainCurvatureDirty = true;
                _heightfieldDirtyForFog = true;
            }
            return true;
        }

        return false;
    }

    public bool TickContinuousHold(SceneDocument? scene, float deltaSeconds, out bool terrainModified)
    {
        terrainModified = false;
        if (_mode == LandscapeEditorMode.Paint && scene is not null && _leftDown && _lastHit.IsValid && !_sculptedThisFrame)
        {
            var paintTerrain = ResolveActiveTerrain(scene, null);
            if (paintTerrain is null) return false;
            terrainModified = TickPaint(paintTerrain, null, deltaSeconds);
            _sculptedThisFrame = true;
            return terrainModified;
        }
        if (_mode != LandscapeEditorMode.Sculpt || scene is null || !_leftDown || !_lastHit.IsValid || _selectionDragging)
            return false;

        if (_activeTool is TerrainSculptTool.Stamp or TerrainSculptTool.Ramp)
            return false;

        if (_sculptedThisFrame)
        {
            return false;
        }

        var terrain = ResolveActiveTerrain(scene, null);
        if (terrain is null) return false;

        var effective = GetEffectiveTool(_shiftDown);
        var hist = GetOrCreateHistory(terrain.EntityId);
        _sculpt.ContinueStroke(terrain, effective, _lastHit.WorldPosition, deltaSeconds, _brush, hist);
        _sculptedThisFrame = true;
        _terrainCurvatureDirty = true;

        float updatedY = terrain.Heightmap.SampleHeight(_lastHit.WorldPosition.X, _lastHit.WorldPosition.Z);
        _lastHit.WorldPosition = new Vector3(_lastHit.WorldPosition.X, updatedY, _lastHit.WorldPosition.Z);
        _lastHit.LocalPosition = _lastHit.WorldPosition - terrain.Heightmap.WorldOffset;
        _lastHit.Normal = terrain.Heightmap.SampleNormal(_lastHit.WorldPosition.X, _lastHit.WorldPosition.Z);
        _lastHit.SlopeDegrees = MathF.Acos(Math.Clamp(_lastHit.Normal.Y, -1f, 1f)) * (180f / MathF.PI);

        terrainModified = true;
        _heightfieldDirtyForFog = true;
        return true;
    }

    public bool HandlePointerUp(SceneDocument? scene, bool isLeft, bool isRight, out bool committedStroke)
    {
        committedStroke = false;
        if (isLeft) _leftDown = false;
        if (isRight) _rightDown = false;

        if (!_leftDown || !_rightDown)
        {
            _twoButtonLowerActive = false;
        }

        if ((_mode != LandscapeEditorMode.Sculpt && _mode != LandscapeEditorMode.Paint) || scene is null) return false;
        var terrain = ResolveActiveTerrain(scene, null);
        if (terrain is null) return false;

        if (_mode == LandscapeEditorMode.Paint)
        {
            if (isLeft && _paintStrokeActive)
            {
                var mask = GetOrCreatePaintMask(terrain, null);
                committedStroke = _paintSystem.EndStroke(mask, GetOrCreatePaintHistory(terrain.EntityId)) is not null;
                _paintStrokeActive = false;
                _paintWeightDirty = true;
            }
            return committedStroke;
        }

        if (isLeft && _selectionDragging)
        {
            _selectionDragging = false;
            var center = (_selectionStartWorld + _hitWorldPos) * 0.5f;
            float hx = MathF.Max(MathF.Abs(_hitWorldPos.X - _selectionStartWorld.X) * 0.5f, 2f);
            float hz = MathF.Max(MathF.Abs(_hitWorldPos.Z - _selectionStartWorld.Z) * 0.5f, 2f);
            if (_brush.SelectionMode == TerrainSelectionMode.Circle)
            {
                float r = MathF.Sqrt(hx * hx + hz * hz);
                hx = r;
                hz = r;
            }
            _sculpt.SelectRegionShape(terrain, center, hx, hz, _brush.SelectionMode == TerrainSelectionMode.Circle, !_brush.InvertMask);
            return true;
        }

        if (isLeft)
        {
            var hist = GetOrCreateHistory(terrain.EntityId);
            var cmd = _sculpt.EndStroke(terrain, hist);
            committedStroke = cmd is not null;
            if (committedStroke) _terrainCurvatureDirty = true;
            if (committedStroke && scene.Environment.BakedLighting.HasBakedData)
            {
                scene.Environment.BakedLighting.IsDirty = true;
            }
            return committedStroke;
        }

        return false;
    }

    public void EndAnyActiveStroke(SceneDocument? scene)
    {
        _leftDown = false;
        _rightDown = false;
        _twoButtonLowerActive = false;
        _selectionDragging = false;
        if (scene is null) return;
        var terrain = ResolveActiveTerrain(scene, null);
        if (terrain is null) return;
        var hist = GetOrCreateHistory(terrain.EntityId);
        _sculpt.EndStroke(terrain, hist);
        if (_paintStrokeActive)
        {
            var mask = GetOrCreatePaintMask(terrain, null);
            _paintSystem.EndStroke(mask, GetOrCreatePaintHistory(terrain.EntityId));
            _paintStrokeActive = false;
            _paintWeightDirty = true;
        }
    }

    public bool HandleWheelShortcut(float wheelDelta, bool alt, bool ctrl)
    {
        if (_mode != LandscapeEditorMode.Sculpt && _mode != LandscapeEditorMode.Paint) return false;
        if (alt)
        {
            _brush.RadiusMeters = Math.Clamp(_brush.RadiusMeters * MathF.Pow(1.12f, wheelDelta), 1f, 300f);
            return true;
        }
        if (ctrl)
        {
            _brush.Strength = Math.Clamp(_brush.Strength + wheelDelta * 0.05f, 0.02f, 1.5f);
            return true;
        }
        return false;
    }

    public bool HandleBracketKey(bool increase)
    {
        if (_mode != LandscapeEditorMode.Sculpt && _mode != LandscapeEditorMode.Paint) return false;
        _brush.RadiusMeters = Math.Clamp(_brush.RadiusMeters * (increase ? 1.15f : 0.87f), 1f, 300f);
        return true;
    }

    public bool HandleDeleteInSculpt(SceneDocument scene)
    {
        if (_mode != LandscapeEditorMode.Sculpt) return false;
        var terrain = ResolveActiveTerrain(scene, null);
        if (terrain is null) return false;
        if (!_sculpt.HasActiveSelection(terrain.Heightmap)) return true; // Absorb Delete so terrain entity isn't accidentally deleted!

        var hist = GetOrCreateHistory(terrain.EntityId);
        _sculpt.RestoreSelectedOrAll(terrain, TerrainRestoreMode.Original, 0f, onlySelected: true, hist);
        _heightfieldDirtyForFog = true;
        return true;
    }

    public bool HandleEscape(SceneDocument? scene)
    {
        if (_mode != LandscapeEditorMode.Sculpt && _mode != LandscapeEditorMode.Paint) return false;
        if (_leftDown || _selectionDragging || _sculpt.GetRampState(_brush).HasStart)
        {
            EndAnyActiveStroke(scene);
            _sculpt.ClearRamp();
            return true;
        }
        SetMode(LandscapeEditorMode.Select, scene, null);
        return true;
    }

    public bool TryUndoTerrain(SceneDocument scene)
    {
        var terrain = ResolveActiveTerrain(scene, null);
        if (terrain is null) return false;
        var hist = GetOrCreateHistory(terrain.EntityId);
        if (hist.Undo(terrain))
        {
            _heightfieldDirtyForFog = true;
            return true;
        }
        return false;
    }

    public bool TryRedoTerrain(SceneDocument scene)
    {
        var terrain = ResolveActiveTerrain(scene, null);
        if (terrain is null) return false;
        var hist = GetOrCreateHistory(terrain.EntityId);
        if (hist.Redo(terrain))
        {
            _heightfieldDirtyForFog = true;
            return true;
        }
        return false;
    }

    public bool JumpToHistoryEntry(SceneDocument scene, string commandId)
    {
        var terrain = ResolveActiveTerrain(scene, null);
        if (terrain is null) return false;
        var hist = GetOrCreateHistory(terrain.EntityId);
        if (hist.JumpToCommand(terrain, commandId))
        {
            _heightfieldDirtyForFog = true;
            return true;
        }
        return false;
    }

    public void SyncTerrainChunksToRenderer(
        IViewportRenderer renderer,
        SceneDocument scene,
        Vector3 cameraPos,
        Matrix4x4 viewProj,
        string? projectDirectory,
        List<SceneRenderable> outputRenderables,
        ref RenderSettings renderSettings,
        bool forceAllChunks = false)
    {
        var sw = Stopwatch.StartNew();
        var frustumPlanes = TerrainData.ExtractFrustumPlanes(viewProj);
        bool debugChunks = renderSettings.DebugView is >= DebugViewMode.TerrainHeightmap and <= DebugViewMode.TerrainErosionFlow;

        TerrainData? activeTerrain = null;

        foreach (var entity in scene.Entities)
        {
            if (entity.Kind != EntityKind.Terrain || entity.Terrain is null) continue;
            var data = EnsureTerrainData(entity, projectDirectory);
            activeTerrain ??= (entity.Id == _activeTerrainId ? data : null);

            float lodScale = Math.Clamp(entity.Terrain.LodScreenErrorScale, 0.25f, 4.0f);
            var updates = data.CollectChunkUpdates(cameraPos, forceAllChunks, lodScale);
            foreach (var mesh in updates)
            {
                renderer.UploadOrUpdateMesh(mesh.Id, mesh);
            }

            if (entity.Visible)
            {
                var matBase = entity.Terrain.ToMaterialParams();
                var worldMatrix = Engine.Mathematics.CoordinateSystem.CreateTransformMatrix(
                    entity.Transform.Position,
                    entity.Transform.Rotation,
                    entity.Transform.Scale);

                foreach (var ch in data.EnumerateChunks())
                {
                    if (!ch.IntersectsFrustum(frustumPlanes))
                        continue;

                    outputRenderables.Add(new SceneRenderable
                    {
                        EntityId = entity.Id,
                        MeshId = ch.MeshId,
                        Visible = true,
                        WorldMatrix = worldMatrix,
                        BoundsMin = ch.BoundsMin,
                        BoundsMax = ch.BoundsMax,
                        Material = new TerrainMaterialParams
                        {
                            IsCheckerboard = matBase.IsCheckerboard,
                            BaseColor = matBase.BaseColor,
                            Metallic = matBase.Metallic,
                            Roughness = matBase.Roughness,
                            AoFactor = matBase.AoFactor,
                            EmissiveColor = matBase.EmissiveColor,
                            TileSizeMeters = matBase.TileSizeMeters,
                            PrimaryColor = matBase.PrimaryColor,
                            SecondaryColor = matBase.SecondaryColor,
                            LineIntensity = matBase.LineIntensity,
                            CastShadows = matBase.CastShadows,
                            IsStatic = matBase.IsStatic,
                            LightmapScaleOffset = matBase.LightmapScaleOffset,
                            IsTerrainChunk = true,
                            TerrainChunkX = ch.ChunkX,
                            TerrainChunkZ = ch.ChunkZ,
                            TerrainChunkLod = ch.CurrentLod,
                            TriplanarCheckerboard = matBase.TriplanarCheckerboard
                        }
                    });
                }
            }
        }

        activeTerrain ??= ResolveActiveTerrain(scene, projectDirectory);
        if (activeTerrain is not null)
        {
            var hm = activeTerrain.Heightmap;
            renderSettings.TerrainBrushHitValid = _hasHit && (_mode == LandscapeEditorMode.Sculpt || _mode == LandscapeEditorMode.Paint);
            renderSettings.TerrainBrushWorldPos = _hitWorldPos;
            renderSettings.TerrainBrushRadius = _brush.RadiusMeters;
            renderSettings.TerrainWorldRectXZ = new Vector4(
                hm.WorldOffset.X - hm.HalfWidth,
                hm.WorldOffset.Z - hm.HalfLength,
                hm.WorldOffset.X + hm.HalfWidth,
                hm.WorldOffset.Z + hm.HalfLength);
            renderSettings.TerrainHeightRange = new Vector2(hm.MinHeightMeters, hm.MaxHeightMeters);

            var dirtyR = activeTerrain.LastHighlightedDirtyRegion;
            if (dirtyR.IsDirty)
            {
                hm.GridToWorld(dirtyR.MinX, dirtyR.MinZ, out float dMinX, out float dMinZ);
                hm.GridToWorld(dirtyR.MaxX, dirtyR.MaxZ, out float dMaxX, out float dMaxZ);
                renderSettings.TerrainDirtyWorldRectXZ = new Vector4(dMinX, dMinZ, dMaxX, dMaxZ);
            }

            if (_heightfieldDirtyForFog)
            {
                var utcNow = DateTime.UtcNow;
                bool due = !_leftDown || (utcNow - _lastFogHeightfieldUploadUtc).TotalMilliseconds >= 150.0;
                if (due)
                {
                    _heightfieldDirtyForFog = false;
                    _lastFogHeightfieldUploadUtc = utcNow;
                    var grid128 = hm.BuildDownsampledGrid(128);
                    renderer.UploadTerrainHeightfield(
                        grid128,
                        hm.WorldOffset.X - hm.HalfWidth,
                        hm.WorldOffset.Z - hm.HalfLength,
                        hm.WidthMeters,
                        hm.LengthMeters);
                }
            }
        }

        SyncPaintToRenderer(renderer, activeTerrain, renderSettings);

        sw.Stop();
        if (debugChunks || activeTerrain?.LastChunkUpdateMs > 0)
        {
            _lastStatsUpdateMs = Math.Max(sw.Elapsed.TotalMilliseconds, activeTerrain?.LastChunkUpdateMs ?? 0);
        }
    }

    public void AppendOverlayLines(List<EditorOverlayLineVertex> lines, SceneDocument scene, DebugViewMode debugView)
    {
        var terrain = ResolveActiveTerrain(scene, null);
        if (terrain is null) return;
        var hm = terrain.Heightmap;

        // Debug Bounding Boxes for Chunks or Terrain Bounds
        if (debugView is DebugViewMode.TerrainBounds or DebugViewMode.TerrainChunks or DebugViewMode.TerrainDirtyRegions)
        {
            foreach (var ch in terrain.EnumerateChunks())
            {
                if (debugView == DebugViewMode.TerrainDirtyRegions && !ch.IsDirty) continue;
                var col = debugView == DebugViewMode.TerrainDirtyRegions
                    ? new Vector4(1.0f, 0.25f, 0.85f, 0.9f)
                    : new Vector4(0.35f, 0.80f, 1.0f, 0.45f);
                AddBox(lines, ch.BoundsMin, ch.BoundsMax, col);
            }
        }

        // Selection visual contour
        if (_sculpt.HasActiveSelection(hm))
        {
            int step = Math.Max(1, hm.Resolution / 64);
            var selCol = new Vector4(0.25f, 0.92f, 0.98f, 0.9f);
            for (int z = 0; z < hm.Resolution - step; z += step)
            {
                for (int x = 0; x < hm.Resolution - step; x += step)
                {
                    if (hm.SelectionMask[z * hm.Resolution + x] <= 0.2f) continue;
                    hm.GridToWorld(x, z, out float wx, out float wz);
                    float y = hm.WorldOffset.Y + hm.Heights[z * hm.Resolution + x] + 0.28f;
                    lines.Add(new EditorOverlayLineVertex { Position = new Vector3(wx - 0.6f, y, wz), Color = selCol });
                    lines.Add(new EditorOverlayLineVertex { Position = new Vector3(wx + 0.6f, y, wz), Color = selCol });
                    lines.Add(new EditorOverlayLineVertex { Position = new Vector3(wx, y, wz - 0.6f), Color = selCol });
                    lines.Add(new EditorOverlayLineVertex { Position = new Vector3(wx, y, wz + 0.6f), Color = selCol });
                }
            }
        }

        if (_mode != LandscapeEditorMode.Sculpt && _mode != LandscapeEditorMode.Paint) return;

        // Ramp preview line
        var ramp = _sculpt.GetRampState(_brush);
        if (ramp.HasStart)
        {
            var rampCol = new Vector4(1.0f, 0.58f, 0.14f, 0.95f);
            var startUp = ramp.StartWorld + Vector3.UnitY * 6f;
            lines.Add(new EditorOverlayLineVertex { Position = ramp.StartWorld, Color = rampCol });
            lines.Add(new EditorOverlayLineVertex { Position = startUp, Color = rampCol });

            if (_hasHit)
            {
                var pB = ramp.HasEnd ? ramp.EndWorld : _hitWorldPos;
                lines.Add(new EditorOverlayLineVertex { Position = ramp.StartWorld + Vector3.UnitY * 0.4f, Color = rampCol });
                lines.Add(new EditorOverlayLineVertex { Position = pB + Vector3.UnitY * 0.4f, Color = rampCol });
            }
        }

        if (!_hasHit) return;

        var eff = GetEffectiveTool(_shiftDown);
        Vector4 brushCol = eff switch
        {
            TerrainSculptTool.Lower => new Vector4(1.0f, 0.28f, 0.28f, 0.98f),      // Red
            TerrainSculptTool.Smooth => new Vector4(0.24f, 0.95f, 0.46f, 0.98f),     // Green
            TerrainSculptTool.Flatten or TerrainSculptTool.Terrace => new Vector4(1.0f, 0.86f, 0.20f, 0.98f), // Yellow
            TerrainSculptTool.ThermalErosion or TerrainSculptTool.HydraulicErosion or TerrainSculptTool.Noise or TerrainSculptTool.Stamp => new Vector4(0.78f, 0.36f, 1.0f, 0.98f), // Purple
            TerrainSculptTool.Ramp or TerrainSculptTool.Select => new Vector4(1.0f, 0.58f, 0.16f, 0.98f), // Orange
            TerrainSculptTool.Restore => new Vector4(0.42f, 0.88f, 1.0f, 0.98f),
            _ => new Vector4(0.28f, 0.64f, 1.0f, 0.98f)                              // Blue (Sculpt/Raise)
        };

        float radius = Math.Max(_brush.RadiusMeters, 0.5f);
        float innerR = radius * Math.Clamp(1f - _brush.Falloff, 0.04f, 0.96f);
        float midR = (radius + innerR) * 0.5f;

        if (_brush.Shape == TerrainBrushShape.Square)
        {
            DrawConformingSquare(lines, hm, _hitWorldPos, radius, _brush.RotationDegrees, brushCol);
            DrawConformingSquare(lines, hm, _hitWorldPos, innerR, _brush.RotationDegrees, brushCol with { W = 0.6f });
        }
        else
        {
            float sx = _brush.HorizontalScale * (_brush.Shape == TerrainBrushShape.Ellipse ? 1.28f : 1.0f);
            float sz = _brush.VerticalScale * (_brush.Shape == TerrainBrushShape.Ellipse ? 0.78f : 1.0f);
            DrawConformingRing(lines, hm, _hitWorldPos, radius, sx, sz, _brush.RotationDegrees, 52, brushCol);
            DrawConformingRing(lines, hm, _hitWorldPos, midR, sx, sz, _brush.RotationDegrees, 36, brushCol with { W = 0.38f });
            DrawConformingRing(lines, hm, _hitWorldPos, innerR, sx, sz, _brush.RotationDegrees, 36, brushCol with { W = 0.78f });
        }

        // Center dot/cross & normal direction indicator
        float crossSize = Math.Clamp(radius * 0.09f, 0.5f, 3.0f);
        Vector3 c = _hitWorldPos;
        lines.Add(new EditorOverlayLineVertex { Position = new Vector3(c.X - crossSize, hm.SampleHeight(c.X - crossSize, c.Z) + 0.25f, c.Z), Color = brushCol });
        lines.Add(new EditorOverlayLineVertex { Position = new Vector3(c.X + crossSize, hm.SampleHeight(c.X + crossSize, c.Z) + 0.25f, c.Z), Color = brushCol });
        lines.Add(new EditorOverlayLineVertex { Position = new Vector3(c.X, hm.SampleHeight(c.X, c.Z - crossSize) + 0.25f, c.Z - crossSize), Color = brushCol });
        lines.Add(new EditorOverlayLineVertex { Position = new Vector3(c.X, hm.SampleHeight(c.X, c.Z + crossSize) + 0.25f, c.Z + crossSize), Color = brushCol });

        if (_brush.ShowRaycastDebug || debugView == DebugViewMode.TerrainRaycastHit)
        {
            var rayCol = new Vector4(1.0f, 0.92f, 0.15f, 0.98f);
            lines.Add(new EditorOverlayLineVertex { Position = _lastRayOrigin + _lastRayDir * 1.5f, Color = rayCol });
            lines.Add(new EditorOverlayLineVertex { Position = c, Color = rayCol });
            var hitMarkerCol = new Vector4(0.15f, 1.0f, 0.35f, 1.0f);
            lines.Add(new EditorOverlayLineVertex { Position = c, Color = hitMarkerCol });
            lines.Add(new EditorOverlayLineVertex { Position = c + Vector3.UnitY * 8.0f, Color = hitMarkerCol });
        }

        float arrowLen = Math.Clamp(radius * 0.35f, 2.5f, 16f);
        Vector3 dirVec = eff == TerrainSculptTool.Lower ? -_hitNormal : _hitNormal;
        Vector3 arrowTip = c + dirVec * (eff == TerrainSculptTool.Lower ? -arrowLen : arrowLen);
        if (eff == TerrainSculptTool.Lower) arrowTip = c + Vector3.UnitY * arrowLen;
        lines.Add(new EditorOverlayLineVertex { Position = c + Vector3.UnitY * 0.2f, Color = brushCol });
        lines.Add(new EditorOverlayLineVertex { Position = arrowTip, Color = brushCol });
    }

    private static void DrawConformingRing(
        List<EditorOverlayLineVertex> lines,
        TerrainHeightmap hm,
        Vector3 center,
        float radius,
        float scaleX,
        float scaleZ,
        float rotDeg,
        int segs,
        Vector4 color)
    {
        float rad = rotDeg * (MathF.PI / 180f);
        float cR = MathF.Cos(rad);
        float sR = MathF.Sin(rad);

        Vector3 PointAt(int i)
        {
            float a = (float)i / segs * MathF.PI * 2f;
            float lx = MathF.Cos(a) * radius * scaleX;
            float lz = MathF.Sin(a) * radius * scaleZ;
            float wx = center.X + lx * cR - lz * sR;
            float wz = center.Z + lx * sR + lz * cR;
            float wy = hm.SampleHeight(wx, wz) + 0.22f;
            return new Vector3(wx, wy, wz);
        }

        Vector3 prev = PointAt(0);
        for (int i = 1; i <= segs; i++)
        {
            Vector3 next = PointAt(i);
            lines.Add(new EditorOverlayLineVertex { Position = prev, Color = color });
            lines.Add(new EditorOverlayLineVertex { Position = next, Color = color });
            prev = next;
        }
    }

    private static void DrawConformingSquare(
        List<EditorOverlayLineVertex> lines,
        TerrainHeightmap hm,
        Vector3 center,
        float halfSize,
        float rotDeg,
        Vector4 color)
    {
        float rad = rotDeg * (MathF.PI / 180f);
        float cR = MathF.Cos(rad);
        float sR = MathF.Sin(rad);
        Vector2[] corners = { new(-1, -1), new(1, -1), new(1, 1), new(-1, 1) };
        const int subDiv = 10;

        for (int e = 0; e < 4; e++)
        {
            var a = corners[e] * halfSize;
            var b = corners[(e + 1) % 4] * halfSize;
            for (int k = 0; k < subDiv; k++)
            {
                float t0 = (float)k / subDiv;
                float t1 = (float)(k + 1) / subDiv;
                var p0 = Vector2.Lerp(a, b, t0);
                var p1 = Vector2.Lerp(a, b, t1);
                float wx0 = center.X + p0.X * cR - p0.Y * sR;
                float wz0 = center.Z + p0.X * sR + p0.Y * cR;
                float wx1 = center.X + p1.X * cR - p1.Y * sR;
                float wz1 = center.Z + p1.X * sR + p1.Y * cR;
                lines.Add(new EditorOverlayLineVertex { Position = new Vector3(wx0, hm.SampleHeight(wx0, wz0) + 0.22f, wz0), Color = color });
                lines.Add(new EditorOverlayLineVertex { Position = new Vector3(wx1, hm.SampleHeight(wx1, wz1) + 0.22f, wz1), Color = color });
            }
        }
    }

    private static void AddBox(List<EditorOverlayLineVertex> lines, Vector3 min, Vector3 max, Vector4 col)
    {
        Vector3[] c =
        {
            new(min.X, min.Y, min.Z), new(max.X, min.Y, min.Z),
            new(max.X, min.Y, max.Z), new(min.X, min.Y, max.Z),
            new(min.X, max.Y, min.Z), new(max.X, max.Y, min.Z),
            new(max.X, max.Y, max.Z), new(min.X, max.Y, max.Z)
        };
        int[] e = { 0, 1, 1, 2, 2, 3, 3, 0, 4, 5, 5, 6, 6, 7, 7, 4, 0, 4, 1, 5, 2, 6, 3, 7 };
        for (int i = 0; i < e.Length; i += 2)
        {
            lines.Add(new EditorOverlayLineVertex { Position = c[e[i]], Color = col });
            lines.Add(new EditorOverlayLineVertex { Position = c[e[i + 1]], Color = col });
        }
    }

    public void StartAsyncHydraulicErosion(
        SceneDocument scene,
        bool onlySelected,
        Action<float> onProgress,
        Action<bool, string?> onCompleted)
    {
        var terrain = ResolveActiveTerrain(scene, null);
        if (terrain is null)
        {
            onCompleted(false, "Nenhum terreno ativo encontrado.");
            return;
        }
        if (_erosionRunning)
        {
            onCompleted(false, "Simulação de erosão já está em execução.");
            return;
        }

        _erosionCts?.Cancel();
        _erosionCts?.Dispose();
        _erosionCts = new CancellationTokenSource();
        _erosionRunning = true;
        _erosionProgress = 0f;
        var ct = _erosionCts.Token;
        var hist = GetOrCreateHistory(terrain.EntityId);
        var settingsCopy = _brush.Clone();

        var prog = new Progress<float>(p =>
        {
            _erosionProgress = p;
            onProgress(p);
        });

        _ = Task.Run(async () =>
        {
            try
            {
                await _sculpt.RunHydraulicErosionAsync(terrain, settingsCopy, hist, onlySelected, prog, ct);
                _heightfieldDirtyForFog = true;
                _erosionRunning = false;
                _erosionProgress = 1f;
                onCompleted(!ct.IsCancellationRequested, ct.IsCancellationRequested ? "Cancelado" : null);
            }
            catch (Exception ex)
            {
                _erosionRunning = false;
                onCompleted(false, ex.Message);
            }
        });
    }

    public void CancelErosion()
    {
        if (_erosionRunning)
        {
            _erosionCts?.Cancel();
            _erosionRunning = false;
        }
    }

    public TerrainSculptSystem SculptSystem => _sculpt;

    public void NotifyHeightmapEdited()
    {
        _heightfieldDirtyForFog = true;
    }

    public void LoadAlphaMaskFromFile(string pngPath)
    {
        _sculpt.ActiveAlphaMask = TerrainAlphaMask.LoadFromPng(pngPath);
        _brush.ActiveAlphaMaskName = Path.GetFileName(pngPath);
        _brush.Shape = TerrainBrushShape.AlphaBrush;
    }

    public LandscapeStateDto BuildStateDto(SceneDocument? scene, Matrix4x4 viewProj, Vector3 cameraPos = default)
    {
        var terrain = ResolveActiveTerrain(scene, null);
        TerrainStats? stats = null;
        IReadOnlyList<TerrainHistoryEntryDto> histEntries = Array.Empty<TerrainHistoryEntryDto>();
        bool canUndo = false, canRedo = false;

        string? resWarning = null;
        if (terrain is not null)
        {
            var planes = TerrainData.ExtractFrustumPlanes(viewProj);
            stats = terrain.ComputeStats(cameraPos, planes, hasFrustum: viewProj != Matrix4x4.Identity);
            var hist = GetOrCreateHistory(terrain.EntityId);
            canUndo = hist.CanUndo;
            canRedo = hist.CanRedo;
            histEntries = hist.GetEntriesSummary();

            float cellSpacing = MathF.Max(terrain.Heightmap.StepX, terrain.Heightmap.StepZ);
            if (_brush.RadiusMeters < cellSpacing * 1.5f)
            {
                resWarning = $"Raio ({_brush.RadiusMeters:0.0} m) menor que 1,5× o espaçamento da grade ({cellSpacing:0.0} m/vértice); use um raio ≥ {(cellSpacing * 2f):0.0} m para relevo suave.";
            }
        }

        return new LandscapeStateDto(
            Mode: _mode.ToString(),
            ActiveTool: _activeTool.ToString(),
            EffectiveTool: GetEffectiveTool(_shiftDown).ToString(),
            ActiveTerrainId: terrain?.EntityId,
            HasRaycastHit: _hasHit,
            HitWorldPos: _hitWorldPos,
            HitNormal: _hitNormal,
            HitSlopeDegrees: MathF.Round(_hitSlopeDeg, 1),
            LastHit: _lastHit,
            IsSculpting: IsSculptingActive,
            IsTwoButtonLowering: _twoButtonLowerActive,
            Brush: _brush.Clone(),
            Presets: GetAllPresets(),
            ResolutionWarning: resWarning,
            Stats: stats,
            Ramp: _sculpt.GetRampState(_brush),
            CanUndo: canUndo,
            CanRedo: canRedo,
            History: histEntries,
            ErosionRunning: _erosionRunning,
            ErosionProgress: _erosionProgress
        );
    }

    public TerrainPaintMask GetOrCreatePaintMask(TerrainData terrain, string? projectDirectory)
    {
        if (_paintMasks.TryGetValue(terrain.EntityId, out var existing))
            return existing;

        bool hasLayerMetadata=false;
        TerrainPaintMask? mask = null;
        if (!string.IsNullOrWhiteSpace(projectDirectory))
        {
            var fullW = Path.Combine(projectDirectory, "WeightMaps", $"{terrain.EntityId}.weights");
            if (File.Exists(fullW))
            {
                try { mask = TerrainPaintMask.LoadBinary(fullW); } catch { mask = null; }
                if (mask is not null && mask.Resolution != terrain.Heightmap.Resolution) mask = null;
                if (mask is not null)
                {
                    try
                    {
                        var layerStack = TerrainPaintMask.LoadStackSidecar(fullW);
                        if (layerStack is not null) { mask.ApplyLayerStackMetadata(layerStack); hasLayerMetadata=true; }
                    }
                    catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
                    {
                        EngineLogger.Warn("Terrain", $"Não foi possível carregar as configurações das camadas: {ex.Message}");
                    }
                    try { mask.AutoLandscape = TerrainPaintMask.LoadAutoLandscapeSidecar(fullW) ?? mask.AutoLandscape; }
                    catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
                    {
                        mask.AutoLandscape = new TerrainAutoLandscapeSettings();
                    }
                }
            }
        }
        mask ??= new TerrainPaintMask(terrain.Heightmap.Resolution);
        if(!hasLayerMetadata) foreach (var materialLayer in mask.Layers.Skip(1))
        {
            if (string.IsNullOrWhiteSpace(materialLayer.MaterialPath) || materialLayer.CategoryKey is "soil" or "ground")
            {
                var detected = PbrMaterialClassifier.Classify(materialLayer.Name, categoryKey: materialLayer.AssetId);
                if (detected != PbrMaterialCategory.Custom)
                {
                    materialLayer.ApplyRecommendedDefaults(detected.ToString().ToLowerInvariant());
                }
            }
        }
        _paintMasks[terrain.EntityId] = mask;
        _paintWeightDirty = true;
        if (mask.LayerCount > 1 && !string.IsNullOrWhiteSpace(mask.Layers[1].MaterialPath))
        {
            // Existing project materials receive the same idempotent analysis and
            // derived-map generation as newly installed Asset Store materials.
            try { PbrMaterialProcessing.EnsureInstalledMaterialProcessed(mask.Layers[1].MaterialPath!); }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or ArgumentException)
            {
                EngineLogger.Warn("Material", $"Não foi possível processar mapas derivados de '{mask.Layers[1].Name}': {ex.Message}");
            }
            string tex = Path.Combine(mask.Layers[1].MaterialPath!, "Textures");
            string? Opt(string f) { var full = Path.Combine(tex, f); return File.Exists(full) ? full : null; }
            _layer1AlbedoPath = Opt("BaseColor.png");
            _layer1NormalPath = Opt("Normal.png");
            _layer1RoughnessPath = Opt("Roughness.png");
            _layer1AoPath = Opt("AmbientOcclusion.png");
            _layer1DisplacementPath = Opt("Height.png");
            _layer1MetallicPath = Opt("Metallic.png");
            _layer1EmissivePath = Opt("Emissive.png");
            _layer1ClearCoatPath = Opt("ClearCoat.png");
            _layer1ClearCoatRoughnessPath = Opt("ClearCoatRoughness.png");
            string derived = Path.Combine(tex, "Derived");
            string? OptDerived(string f) { var full = Path.Combine(derived, f); return File.Exists(full) ? full : null; }
            _layer1MesoModulationPath = OptDerived("MesoModulation.png");
            _layer1RegionalModulationPath = OptDerived("RegionalModulation.png");
            _layer1MacroModulationPath = OptDerived("MacroModulation.png");
            _layer1MesoNormalPath = OptDerived("MesoNormal.png");
            var matPath = Path.Combine(mask.Layers[1].MaterialPath!, $"{mask.Layers[1].Name}.material.json");
            if (File.Exists(matPath))
            {
                _layer1MaterialDocumentPath = matPath;
                try
                {
                    var doc = JsonSerializer.Deserialize<PbrMaterialAssetDocument>(File.ReadAllText(matPath), new JsonSerializerOptions(JsonSerializerDefaults.Web));
                    if (doc is not null)
                    {
                        _layer1Statistics = doc.Statistics ?? new PbrMaterialStatistics();
                        _layer1Tuning = PbrMaterialDocumentMigration.Upgrade(doc).Tuning;
                    }
                }
                catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
                {
                    EngineLogger.Warn("Material", $"Não foi possível carregar estatísticas PBR de '{mask.Layers[1].Name}': {ex.Message}");
                }
            }
            if (_layer1AlbedoPath is not null) _paintTexturesDirty = true;
        }
        return mask;
    }

    public TerrainPaintHistory GetOrCreatePaintHistory(string entityId)
    {
        if (!_paintHistories.TryGetValue(entityId, out var hist))
        {
            hist = new TerrainPaintHistory();
            _paintHistories[entityId] = hist;
        }
        return hist;
    }

    public void SetPaintTool(TerrainPaintTool tool) => _activePaintTool = tool;

    public IReadOnlyList<TerrainMaterialLayer> GetPaintLayers(TerrainData? terrain, string? projectDirectory)
        => terrain is null ? Array.Empty<TerrainMaterialLayer>() : GetOrCreatePaintMask(terrain, projectDirectory).Layers;

    /// <summary>Adds (or updates) a PBR material layer installed in the project and uploads its textures.</summary>
    public string AddMaterialLayer(TerrainData terrain, string? projectDirectory, string assetId, string name, string materialDirectory, string? categoryKeyOverride = null)
    {
        try { PbrMaterialProcessing.EnsureInstalledMaterialProcessed(materialDirectory); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or ArgumentException)
        {
            EngineLogger.Warn("Material", $"Não foi possível processar mapas derivados de '{name}': {ex.Message}");
        }
        var mask = GetOrCreatePaintMask(terrain, projectDirectory);
        string layerId = assetId.Replace("material.", "");
        int idx = mask.IndexOfLayer(layerId);
        bool newLayer=idx<0;
        if (idx < 0)
        {
            var layer = new TerrainMaterialLayer { Id = layerId, Name = name, AssetId = assetId, MaterialPath = materialDirectory };
            string categoryKey = string.IsNullOrWhiteSpace(categoryKeyOverride)
                ? PbrMaterialClassifier.Classify(name, categoryKey: assetId).ToString().ToLowerInvariant()
                : categoryKeyOverride.Trim().ToLowerInvariant();
            layer.ApplyRecommendedDefaults(categoryKey);
            if(mask.LayerCount>=5) throw new InvalidOperationException("O terreno já usa os quatro canais de pintura. Remova uma camada para adicionar outra.");
            layer.ManualPaintChannel = mask.LayerCount - 1;
            idx = mask.AddLayer(layer);
        }
        else
            mask.Layers[idx].MaterialPath = materialDirectory;

        if (idx == 1)
        {
            string tex = Path.Combine(materialDirectory, "Textures");
            string? Opt(string f) { var full = Path.Combine(tex, f); return File.Exists(full) ? full : null; }
            _layer1AlbedoPath = Opt("BaseColor.png");
            _layer1NormalPath = Opt("Normal.png");
            _layer1RoughnessPath = Opt("Roughness.png");
            _layer1AoPath = Opt("AmbientOcclusion.png");
            _layer1DisplacementPath = Opt("Height.png");
            _layer1MetallicPath = Opt("Metallic.png");
            _layer1EmissivePath = Opt("Emissive.png");
            _layer1ClearCoatPath = Opt("ClearCoat.png");
            _layer1ClearCoatRoughnessPath = Opt("ClearCoatRoughness.png");
            string derivedDirectory = Path.Combine(tex, "Derived");
            string? OptDerived(string f) { var full = Path.Combine(derivedDirectory, f); return File.Exists(full) ? full : null; }
            _layer1MesoModulationPath = OptDerived("MesoModulation.png");
            _layer1RegionalModulationPath = OptDerived("RegionalModulation.png");
            _layer1MacroModulationPath = OptDerived("MacroModulation.png");
            _layer1MesoNormalPath = OptDerived("MesoNormal.png");
            var materialDocumentPath = Path.Combine(materialDirectory, $"{name}.material.json");
            if (File.Exists(materialDocumentPath))
            {
                _layer1MaterialDocumentPath = materialDocumentPath;
                try
                {
                    var materialDocument = JsonSerializer.Deserialize<PbrMaterialAssetDocument>(
                        File.ReadAllText(materialDocumentPath), new JsonSerializerOptions(JsonSerializerDefaults.Web));
                    if (materialDocument is not null)
                    {
                        _layer1Tuning = PbrMaterialDocumentMigration.Upgrade(materialDocument).Tuning;
                        _layer1Statistics = materialDocument.Statistics ?? new PbrMaterialStatistics();
                    }
                }
                catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
                {
                    EngineLogger.Warn("Material", $"Não foi possível carregar as configurações PBR de '{name}': {ex.Message}");
                }
            }
            _paintTexturesDirty = true;
        }
        if(idx==1){
            if(newLayer) mask.Layers[1].PhysicalScaleMeters=_layer1Tuning.PhysicalSizeMeters;
            else _layer1Tuning.PhysicalSizeMeters=mask.Layers[1].PhysicalScaleMeters;
        }
        _paintSettings.ActiveLayerId = layerId;
        _paintWeightDirty = true;
        return layerId;
    }

    public bool RemoveMaterialLayer(TerrainData terrain, string? projectDirectory, string layerId)
    {
        var mask = GetOrCreatePaintMask(terrain, projectDirectory);
        if (!mask.RemoveLayer(layerId)) return false;
        if (_paintSettings.ActiveLayerId == layerId) _paintSettings.ActiveLayerId = "default";
        if (mask.LayerCount <= 1)
        {
            _layer1AlbedoPath = _layer1NormalPath = _layer1RoughnessPath = _layer1AoPath = _layer1DisplacementPath = null;
            _layer1MesoModulationPath = _layer1RegionalModulationPath = _layer1MacroModulationPath = _layer1MesoNormalPath = null;
            _layer1Statistics = new PbrMaterialStatistics();
            _paintTexturesDirty = true;
        }
        _paintWeightDirty = true;
        return true;
    }

    public bool MoveMaterialLayer(TerrainData terrain, string? projectDirectory, string layerId, int delta)
    {
        var mask = GetOrCreatePaintMask(terrain, projectDirectory);
        if (!mask.MoveLayer(layerId, delta)) return false;
        _paintTexturesDirty = true;
        _paintWeightDirty = true;
        return true;
    }

    public bool UpdateMaterialLayer(TerrainData terrain, string? projectDirectory, string layerId, Action<TerrainMaterialLayer> update)
    {
        var mask = GetOrCreatePaintMask(terrain, projectDirectory);
        var layer = mask.Layers.FirstOrDefault(l => string.Equals(l.Id, layerId, StringComparison.OrdinalIgnoreCase));
        if (layer is null) return false;
        update(layer);
        if(mask.Layers.Count>1 && layer==mask.Layers[1])
            _layer1Tuning.PhysicalSizeMeters=layer.PhysicalScaleMeters;
        return true;
    }

    public void ResetLayerStackDefaults(TerrainData terrain, string? projectDirectory)
    {
        var mask = GetOrCreatePaintMask(terrain, projectDirectory);
        foreach (var layer in mask.Layers)
            layer.ApplyRecommendedDefaults(layer.CategoryKey);
        if(mask.LayerCount>1)_layer1Tuning.PhysicalSizeMeters=mask.Layers[1].PhysicalScaleMeters;
        _paintWeightDirty = true;
    }

    public void FillActiveLayer(TerrainData terrain, string? projectDirectory)
    {
        var mask = GetOrCreatePaintMask(terrain, projectDirectory);
        _paintSystem.FillLayer(mask, _paintSettings.ActiveLayerId, GetOrCreatePaintHistory(terrain.EntityId));
        _paintWeightDirty = true;
    }

    public bool UndoPaint(TerrainData terrain, string? projectDirectory)
    {
        var mask = GetOrCreatePaintMask(terrain, projectDirectory);
        if (!GetOrCreatePaintHistory(terrain.EntityId).Undo(mask)) return false;
        _paintWeightDirty = true;
        return true;
    }

    public bool RedoPaint(TerrainData terrain, string? projectDirectory)
    {
        var mask = GetOrCreatePaintMask(terrain, projectDirectory);
        if (!GetOrCreatePaintHistory(terrain.EntityId).Redo(mask)) return false;
        _paintWeightDirty = true;
        return true;
    }

    public void MarkPaintWeightsDirty() { _paintWeightDirty = true; _terrainCurvatureDirty = true; }

    public void ApplyMaterialTuning(PbrMaterialTuning tuning)
    {
        _layer1Tuning = tuning;
        if(_activeTerrainId!=null && _paintMasks.TryGetValue(_activeTerrainId,out var mask) && mask.LayerCount>1) mask.Layers[1].PhysicalScaleMeters=tuning.PhysicalSizeMeters;
        PersistLayer1Tuning(tuning);
    }

    public void SetMaterialOriginalMode(bool enabled) => _materialOriginalMode = enabled;

    private void PersistLayer1Tuning(PbrMaterialTuning tuning)
    {
        if (string.IsNullOrWhiteSpace(_layer1MaterialDocumentPath) || !File.Exists(_layer1MaterialDocumentPath))
            return;
        try
        {
            var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
            var doc = JsonSerializer.Deserialize<PbrMaterialAssetDocument>(
                File.ReadAllText(_layer1MaterialDocumentPath), opts);
            if (doc is null) return;
            doc.SchemaVersion = PbrMaterialDocumentMigration.CurrentSchemaVersion;
            doc.Tuning = tuning;
            var tmp = _layer1MaterialDocumentPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(doc, opts));
            File.Move(tmp, _layer1MaterialDocumentPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            EngineLogger.Warn("Material", $"Falha ao persistir tuning PBR em '{_layer1MaterialDocumentPath}': {ex.Message}");
        }
    }

    private bool _paintStrokeActive;

    /// <summary>LMB = active tool, LMB+RMB = Erase, Shift+LMB = Smooth.</summary>
    public bool TickPaint(TerrainData terrain, string? projectDirectory, float deltaSeconds)
    {
        if (_mode != LandscapeEditorMode.Paint) return false;
        var mask = GetOrCreatePaintMask(terrain, projectDirectory);
        var hist = GetOrCreatePaintHistory(terrain.EntityId);

        if (!_leftDown || !_lastHit.IsValid)
        {
            if (_paintStrokeActive)
            {
                _paintSystem.EndStroke(mask, hist);
                _paintStrokeActive = false;
            }
            return false;
        }

        var tool = _rightDown ? TerrainPaintTool.Erase : (_shiftDown ? TerrainPaintTool.Smooth : _activePaintTool);
        if (!_paintStrokeActive)
        {
            _paintSystem.BeginStroke(terrain, mask, tool, _lastHit.WorldPosition, _brush, _paintSettings, hist);
            _paintStrokeActive = tool != TerrainPaintTool.Eyedropper;
        }
        else
        {
            _paintSystem.ContinueStroke(terrain, mask, tool, _lastHit.WorldPosition, deltaSeconds, _brush, _paintSettings, hist);
        }
        _paintWeightDirty = true;
        return true;
    }

    public void SyncPaintToRenderer(IViewportRenderer renderer, TerrainData? terrain, RenderSettings renderSettings)
    {
        if (_paintTexturesDirty)
        {
            _paintTexturesDirty = false;
            renderer.UploadTerrainLayerPbrTextures(
                _layer1AlbedoPath,
                _layer1NormalPath,
                _layer1RoughnessPath,
                _layer1AoPath,
                _layer1DisplacementPath,
                _layer1MetallicPath,
                _layer1EmissivePath,
                _layer1ClearCoatPath,
                _layer1ClearCoatRoughnessPath,
                _layer1MesoModulationPath,
                _layer1RegionalModulationPath,
                _layer1MacroModulationPath,
                _layer1MesoNormalPath);
        }

        if (_paintWeightDirty && terrain is not null && _paintMasks.TryGetValue(terrain.EntityId, out var mask))
        {
            _paintWeightDirty = false;
            int gpuSize = 512;
            var rgba = mask.BuildGpuRgbaWeightTexture(gpuSize, preserveBase: !mask.AutoLandscape.Enabled);
            renderer.UploadTerrainWeightMap(rgba, gpuSize);

            // Upload independent secondary layers (Layers[2..5] -> slots 1..4)
            for (int slot = 1; slot <= 4; slot++)
            {
                int layerIdx = slot + 1;
                ObjectPbrTextureSet? texSet = null;
                if (layerIdx < mask.Layers.Count && !string.IsNullOrWhiteSpace(mask.Layers[layerIdx].MaterialPath))
                {
                    texSet = PbrMaterialProcessing.ResolveObjectTextureSet(mask.Layers[layerIdx].MaterialPath!, mask.Layers[layerIdx].AssetId);
                }
                renderer.UploadTerrainSecondaryLayerTextures(slot, texSet);
            }
        }

        if (_terrainCurvatureDirty && terrain is not null)
        {
            _terrainCurvatureDirty = false;
            var curvRgba = TerrainMaterialDistribution.BuildGpuCurvatureTexture(terrain.Heightmap, 256);
            renderer.UploadTerrainCurvatureMap(curvRgba, 256);
        }

        if (terrain is not null && _paintMasks.TryGetValue(terrain.EntityId, out var distributionMask))
        {
            renderSettings.Layer1MaterialCategory = !_materialOriginalMode && !distributionMask.AutoLandscape.Enabled && distributionMask.LayerCount>1 && distributionMask.Layers[1].CategoryKey=="grass" ? 1 : 0;
            renderSettings.TerrainAutoTransitionWidthDegrees = distributionMask.AutoLandscape.TransitionWidthDegrees;
            renderSettings.TerrainAutoNoiseScale = distributionMask.AutoLandscape.NoiseScale;
        }

        renderSettings.HasPaintedPbrLayer = terrain is not null && _paintMasks.TryGetValue(terrain.EntityId, out var lm) && lm.LayerCount > 1 && !string.IsNullOrWhiteSpace(_layer1AlbedoPath);
        if (terrain is not null && _paintMasks.TryGetValue(terrain.EntityId, out var activeMask) && activeMask.LayerCount > 2)
        {
            var secList = new List<TerrainLayerGpuDescriptor>(4);
            for (int i = 2; i < activeMask.Layers.Count && secList.Count < 4; i++)
            {
                var l = activeMask.Layers[i];
                secList.Add(new TerrainLayerGpuDescriptor
                {
                    Enabled = l.Visible,
                    PhysicalScaleMeters = l.PhysicalScaleMeters,
                    NormalStrength = l.NormalStrength,
                    RoughnessScale = l.RoughnessScale,
                    HeightInfluence = l.HeightInfluence,
                    HeightBlendContrast = l.HeightBlendContrast,
                    AutoDistribution = !_materialOriginalMode && l.AutoDistribution,
                    SlopeMinDeg = l.SlopeMinDegrees,
                    SlopeMaxDeg = l.SlopeMaxDegrees,
                    AltitudeMinM = l.AltitudeMinMeters,
                    AltitudeMaxM = l.AltitudeMaxMeters,
                    CurvatureInfluence = l.CurvatureInfluence,
                    RegionalVariationStrength = l.RegionalVariationStrength,
                    AntiTilingEnabled = !_materialOriginalMode && l.AntiTilingEnabled,
                    AntiTilingQuality = l.AntiTilingQuality,
                    TriplanarEnabled = l.TriplanarEnabled,
                    PreserveUvDirection = l.PreserveUvDirection,
                    BlendPriority = l.BlendPriority,
                    DistributionSeed = l.DistributionSeed,
                    ManualPaintChannel = l.ManualPaintChannel,
                    ManualPaintPriority = l.ManualPaintPriority,
                    Intensity = l.Intensity
                });
            }
            renderSettings.TerrainLayers = secList.ToArray();
        }
        else
        {
            renderSettings.TerrainLayers = Array.Empty<TerrainLayerGpuDescriptor>();
        }
        var tu = _layer1Tuning;
        if (_materialOriginalMode)
        {
            // Runtime-only view: keep the asset document and its authored values
            // untouched while disabling procedural color/detail synthesis.
            tu = JsonSerializer.Deserialize<PbrMaterialTuning>(JsonSerializer.Serialize(_layer1Tuning)) ?? new PbrMaterialTuning();
            tu.TintHex = "#FFFFFF";
            tu.BaseColorStrength = 1f;
            tu.Saturation = 1f;
            tu.Contrast = 1f;
            tu.Roughness = 0.85f; // neutral multiplier; sampled source roughness remains intact
            tu.AntiTilingEnabled = false;
            tu.AntiTilingQuality = 0;
            tu.StochasticBlend = 0f;
            tu.RandomRotation = false;
            tu.RandomOffset = false;
            tu.MacroVariationEnabled = false;
            tu.MacroVariationStrength = 0f;
            tu.MacroMaterialStrength = 0f;
            tu.MacroNormalStrength = 0f;
            tu.MediumDetailStrength = 0f;
            tu.MicroVariationEnabled = false;
            tu.MicroVariationStrength = 0f;
            tu.DetailNormalStrength = 0f;
            tu.MesoAlbedoAmplitude = 0f;
            tu.RegionalAlbedoAmplitude = 0f;
            tu.MultiLayerStrength = 0f;
            tu.SlopeDistributionStrength = 0f;
            tu.AltitudeDistributionStrength = 0f;
            tu.SedimentVariation = 0f;
            tu.ErosionVariation = 0f;
            tu.DomainWarpStrength = 0f;
            tu.SlopeVariationStrength = 0f;
        }
        renderSettings.Layer1Tint = ParseTint(tu.TintHex);
        renderSettings.Layer1BaseColorStrength = tu.BaseColorStrength;
        renderSettings.Layer1RoughnessScale = tu.Roughness / 0.85f;
        renderSettings.Layer1Metallic = tu.Metallic;
        renderSettings.Layer1AoStrength = tu.AoStrength;
        renderSettings.Layer1NormalStrength = tu.NormalStrength;
        renderSettings.Layer1HeightStrength = tu.HeightStrength;
        renderSettings.Layer1ParallaxStrength = tu.ParallaxStrength;
        renderSettings.Layer1PhysicalSizeMeters = tu.PhysicalSizeMeters;
        renderSettings.Layer1ScaleX = tu.ScaleX;
        renderSettings.Layer1ScaleY = tu.ScaleY;
        renderSettings.Layer1RotationDeg = tu.RotationDegrees;
        renderSettings.Layer1OffsetX = tu.OffsetX;
        renderSettings.Layer1OffsetY = tu.OffsetY;
        renderSettings.Layer1TriplanarEnabled = tu.TriplanarEnabled;
        renderSettings.Layer1TriplanarSharpness = tu.TriplanarSharpness;
        renderSettings.Layer1AntiTilingEnabled = tu.AntiTilingEnabled;
        renderSettings.Layer1AntiTilingIntensity = tu.AntiTilingIntensity;
        renderSettings.Layer1StochasticBlend = tu.StochasticBlend;
        renderSettings.Layer1RandomRotation = tu.RandomRotation;
        renderSettings.Layer1MacroEnabled = tu.MacroVariationEnabled;
        renderSettings.Layer1MacroStrength = tu.MacroVariationStrength;
        renderSettings.Layer1MacroScaleMeters = tu.MacroScaleMeters;
        renderSettings.Layer1MicroStrength = tu.MicroVariationEnabled ? tu.MicroVariationStrength : 0f;
        renderSettings.Layer1PomSamples = tu.PomSamples;
        renderSettings.Layer1PomMaxDistMeters = tu.PomMaxDistanceMeters;
        renderSettings.Layer1Saturation = tu.Saturation;
        renderSettings.Layer1Contrast = tu.Contrast;
        renderSettings.Layer1MicroScaleMeters = tu.MicroScaleMeters;
        renderSettings.Layer1MediumScaleMeters = tu.MediumScaleMeters;
        renderSettings.Layer1MicroMaxDistMeters = tu.MicroMaxDistanceMeters;
        renderSettings.Layer1NearFadeEndMeters = tu.NearFadeEndMeters;
        renderSettings.Layer1MediumFadeEndMeters = tu.MediumFadeEndMeters;
        renderSettings.Layer1DetailNormalStrength = tu.DetailNormalStrength;
        renderSettings.Layer1ContrastPreservation = tu.ContrastPreservation;
        renderSettings.Layer1DomainWarpStrength = tu.DomainWarpStrength;
        renderSettings.Layer1SlopeVariation = tu.SlopeVariationStrength;
        renderSettings.Layer1MipBias = tu.MipBias;
        renderSettings.Layer1AnisotropicLevel = tu.AnisotropicLevel;
        renderSettings.Layer1PomSelfShadow = tu.PomSelfShadow;
        renderSettings.Layer1MacroMaterialStrength = tu.MacroMaterialStrength;
        renderSettings.Layer1MacroColorContrast = tu.MacroColorContrast;
        renderSettings.Layer1MacroNormalStrength = tu.MacroNormalStrength;
        renderSettings.Layer1SedimentVariation = tu.SedimentVariation;
        renderSettings.Layer1ErosionVariation = tu.ErosionVariation;
        renderSettings.Layer1MediumDetailStrength = tu.MediumDetailStrength;
        renderSettings.Layer1DistContrastPreservation = tu.DistanceContrastPreservation;
        renderSettings.Layer1RoughnessMin = tu.RoughnessMin;
        renderSettings.Layer1RoughnessMax = MathF.Max(tu.RoughnessMax, tu.RoughnessMin + 0.02f);
        renderSettings.Layer1SpecularStrength = tu.SpecularStrength;
        renderSettings.Layer1NormalVariance = tu.NormalVarianceStrength;
        renderSettings.Layer1MaterialLodBias = tu.MaterialLodBias;
        renderSettings.Layer1MesoNormalMaxDist = tu.MesoNormalMaxDistanceMeters;
        renderSettings.Layer1MesoAlbedoAmplitude = tu.MesoAlbedoAmplitude;
        renderSettings.Layer1RegionalAlbedoAmplitude = tu.RegionalAlbedoAmplitude;
        renderSettings.Layer1HeightBlendStrength = tu.HeightBlendStrength;
        renderSettings.Layer1MultiLayerStrength = tu.MultiLayerStrength;
        renderSettings.Layer1SlopeDistributionStrength = tu.SlopeDistributionStrength;
        renderSettings.Layer1AltitudeDistributionStrength = tu.AltitudeDistributionStrength;
        renderSettings.Layer1AntiTilingQuality = tu.AntiTilingQuality;
        renderSettings.Layer1PomQuality = tu.PomQuality;
        if (_layer1Statistics.MeanBaseColorLinear.Length >= 3)
            renderSettings.Layer1MaterialMeanBaseColor = new Vector3(_layer1Statistics.MeanBaseColorLinear[0], _layer1Statistics.MeanBaseColorLinear[1], _layer1Statistics.MeanBaseColorLinear[2]);
        if (_layer1Statistics.BaseColorStdDevLinear.Length >= 3)
            renderSettings.Layer1MaterialBaseColorStdDev = new Vector3(_layer1Statistics.BaseColorStdDevLinear[0], _layer1Statistics.BaseColorStdDevLinear[1], _layer1Statistics.BaseColorStdDevLinear[2]);
        renderSettings.Layer1MaterialTextureResolution = new Vector2(
            Math.Max(1, _layer1Statistics.BaseColorWidth), Math.Max(1, _layer1Statistics.BaseColorHeight));
        renderSettings.Layer1MaterialSeed = tu.MacroSeed;
        renderSettings.Layer1RandomOffset = tu.RandomOffset;
        renderSettings.Layer1HasMetallicMap = !string.IsNullOrWhiteSpace(_layer1MetallicPath);
    }

    public static PbrMaterialTuning BuildPresetTuning(string preset)
    {
        var t = new PbrMaterialTuning { QualityPreset = preset };
        switch (preset)
        {
            case "Baixo":
            case "Low":
                t.AnisotropicLevel = 4;
                t.MipBias = 0f;
                t.AntiTilingEnabled = true;
                t.AntiTilingQuality = 1;
                t.StochasticBlend = 0.40f;
                t.RandomRotation = false;
                t.MacroVariationEnabled = true;
                t.MacroVariationStrength = 0.25f;
                t.MacroMaterialStrength = 0.45f;
                t.MacroNormalStrength = 0.0f;
                t.MediumDetailStrength = 0.35f;
                t.MesoAlbedoAmplitude = 0.10f;
                t.RegionalAlbedoAmplitude = 0.08f;
                t.MultiLayerStrength = 0.25f;
                t.HeightBlendStrength = 0.45f;
                t.MicroVariationEnabled = false;
                t.DetailNormalStrength = 0f;
                t.ParallaxStrength = 0f;
                t.PomSamples = 0;
                t.PomQuality = 0;
                t.PomSelfShadow = false;
                t.TriplanarEnabled = false;
                break;
            case "Médio":
            case "Medium":
                t.AnisotropicLevel = 8;
                t.MipBias = 0f;
                t.AntiTilingEnabled = true;
                t.AntiTilingQuality = 1;
                t.StochasticBlend = 0.72f;
                t.ContrastPreservation = 0.76f;
                t.MacroVariationEnabled = true;
                t.MacroVariationStrength = 0.34f;
                t.MacroMaterialStrength = 0.62f;
                t.MacroNormalStrength = 0.42f;
                t.MediumDetailStrength = 0.62f;
                t.MesoAlbedoAmplitude = 0.14f;
                t.RegionalAlbedoAmplitude = 0.12f;
                t.MultiLayerStrength = 0.48f;
                t.HeightBlendStrength = 0.58f;
                t.SlopeDistributionStrength = 0.44f;
                t.AltitudeDistributionStrength = 0.32f;
                t.MediumScaleMeters = 14.0f;
                t.DomainWarpStrength = 0.42f;
                t.SlopeVariationStrength = 0.35f;
                t.MicroVariationEnabled = true;
                t.MicroVariationStrength = 0.18f;
                t.DetailNormalStrength = 0.48f;
                t.ParallaxStrength = 0.015f;
                t.PomSamples = 12;
                t.PomQuality = 1;
                t.PomSelfShadow = false;
                t.TriplanarEnabled = true;
                break;
            case "Alto":
            case "High":
                t.AnisotropicLevel = 16;
                t.MipBias = -0.10f;
                t.AntiTilingEnabled = true;
                t.AntiTilingQuality = 2;
                t.StochasticBlend = 0.88f;
                t.ContrastPreservation = 0.84f;
                t.MacroVariationEnabled = true;
                t.MacroVariationStrength = 0.42f;
                t.MacroMaterialStrength = 0.78f;
                t.MacroNormalStrength = 0.62f;
                t.MediumDetailStrength = 0.78f;
                t.MesoAlbedoAmplitude = 0.17f;
                t.RegionalAlbedoAmplitude = 0.15f;
                t.MultiLayerStrength = 0.65f;
                t.HeightBlendStrength = 0.70f;
                t.SlopeDistributionStrength = 0.58f;
                t.AltitudeDistributionStrength = 0.44f;
                t.MicroVariationEnabled = true;
                t.MicroVariationStrength = 0.24f;
                t.DetailNormalStrength = 0.65f;
                t.ParallaxStrength = 0.032f;
                t.PomSamples = 24;
                t.PomQuality = 2;
                t.PomMaxDistanceMeters = 36f;
                t.PomSelfShadow = true;
                t.TriplanarEnabled = true;
                break;
            case "Realistic":
            case "Realista":
                t.AnisotropicLevel = 16;
                t.MipBias = -0.12f;
                t.AntiTilingEnabled = true;
                t.AntiTilingQuality = 3;
                t.StochasticBlend = 0.92f;
                t.ContrastPreservation = 0.88f;
                t.MacroVariationEnabled = true;
                t.MacroVariationStrength = 0.44f;
                t.MacroMaterialStrength = 0.84f;
                t.MacroNormalStrength = 0.68f;
                t.SedimentVariation = 0.56f;
                t.ErosionVariation = 0.52f;
                t.MediumDetailStrength = 0.82f;
                t.MesoAlbedoAmplitude = 0.18f;
                t.RegionalAlbedoAmplitude = 0.16f;
                t.MultiLayerStrength = 0.72f;
                t.HeightBlendStrength = 0.76f;
                t.SlopeDistributionStrength = 0.65f;
                t.AltitudeDistributionStrength = 0.48f;
                t.MesoNormalMaxDistanceMeters = 185f;
                t.MicroVariationEnabled = true;
                t.MicroVariationStrength = 0.25f;
                t.DetailNormalStrength = 0.70f;
                t.ParallaxStrength = 0.036f;
                t.PomSamples = 28;
                t.PomQuality = 2;
                t.PomMaxDistanceMeters = 38f;
                t.PomSelfShadow = true;
                t.TriplanarEnabled = true;
                break;
            case "Ultra":
                t.AnisotropicLevel = 16;
                t.MipBias = -0.20f;
                t.AntiTilingEnabled = true;
                t.AntiTilingQuality = 3;
                t.StochasticBlend = 0.96f;
                t.ContrastPreservation = 0.90f;
                t.MacroVariationEnabled = true;
                t.MacroVariationStrength = 0.50f;
                t.MacroMaterialStrength = 0.92f;
                t.MacroNormalStrength = 0.76f;
                t.SedimentVariation = 0.62f;
                t.ErosionVariation = 0.58f;
                t.MediumDetailStrength = 0.88f;
                t.MesoAlbedoAmplitude = 0.20f;
                t.RegionalAlbedoAmplitude = 0.18f;
                t.MultiLayerStrength = 0.78f;
                t.HeightBlendStrength = 0.80f;
                t.SlopeDistributionStrength = 0.68f;
                t.AltitudeDistributionStrength = 0.52f;
                t.MesoNormalMaxDistanceMeters = 220f;
                t.MediumScaleMeters = 14.0f;
                t.DomainWarpStrength = 0.50f;
                t.SlopeVariationStrength = 0.45f;
                t.MicroVariationEnabled = true;
                t.MicroVariationStrength = 0.28f;
                t.DetailNormalStrength = 0.75f;
                t.ParallaxStrength = 0.042f;
                t.PomSamples = 48;
                t.PomQuality = 3;
                t.PomMaxDistanceMeters = 48f;
                t.PomSelfShadow = true;
                t.NearFadeEndMeters = 60f;
                t.MediumFadeEndMeters = 280f;
                t.TriplanarEnabled = true;
                break;
            case "Cinematic":
                t.AnisotropicLevel = 16;
                t.MipBias = -0.25f;
                t.AntiTilingEnabled = true;
                t.AntiTilingQuality = 3;
                t.StochasticBlend = 0.98f;
                t.ContrastPreservation = 0.92f;
                t.MacroVariationEnabled = true;
                t.MacroVariationStrength = 0.52f;
                t.MacroMaterialStrength = 0.95f;
                t.MacroNormalStrength = 0.80f;
                t.SedimentVariation = 0.65f;
                t.ErosionVariation = 0.60f;
                t.MediumDetailStrength = 0.92f;
                t.MesoAlbedoAmplitude = 0.20f;
                t.RegionalAlbedoAmplitude = 0.18f;
                t.MultiLayerStrength = 0.82f;
                t.HeightBlendStrength = 0.85f;
                t.SlopeDistributionStrength = 0.72f;
                t.AltitudeDistributionStrength = 0.55f;
                t.MesoNormalMaxDistanceMeters = 260f;
                t.MediumScaleMeters = 14.0f;
                t.DomainWarpStrength = 0.52f;
                t.SlopeVariationStrength = 0.48f;
                t.MicroVariationEnabled = true;
                t.MicroVariationStrength = 0.30f;
                t.DetailNormalStrength = 0.78f;
                t.ParallaxStrength = 0.045f;
                t.PomSamples = 64;
                t.PomQuality = 3;
                t.PomMaxDistanceMeters = 60f;
                t.PomSelfShadow = true;
                t.NearFadeEndMeters = 65f;
                t.MediumFadeEndMeters = 320f;
                t.TriplanarEnabled = true;
                break;
            case "Custom":
                break;
            default: // "GTX 1650 Otimizado" / "GTX 1650 Optimized"
                t.QualityPreset = preset == "GTX 1650 Optimized" ? "GTX 1650 Optimized" : "GTX 1650 Otimizado";
                t.AnisotropicLevel = 8;
                t.MipBias = 0.0f;
                t.AntiTilingEnabled = true;
                t.AntiTilingQuality = 2;
                t.StochasticBlend = 0.78f;
                t.ContrastPreservation = 0.84f;
                t.MacroVariationEnabled = true;
                t.MacroVariationStrength = 0.36f;
                t.MacroMaterialStrength = 0.68f;
                t.MacroNormalStrength = 0.48f;
                t.SedimentVariation = 0.46f;
                t.ErosionVariation = 0.42f;
                t.MediumDetailStrength = 0.72f;
                t.MesoAlbedoAmplitude = 0.16f;
                t.RegionalAlbedoAmplitude = 0.14f;
                t.MultiLayerStrength = 0.58f;
                t.HeightBlendStrength = 0.65f;
                t.SlopeDistributionStrength = 0.52f;
                t.AltitudeDistributionStrength = 0.38f;
                t.MesoNormalMaxDistanceMeters = 160f;
                t.MediumScaleMeters = 14.0f;
                t.DomainWarpStrength = 0.35f;
                t.SlopeVariationStrength = 0.32f;
                t.MicroVariationEnabled = true;
                t.MicroVariationStrength = 0.18f;
                t.DetailNormalStrength = 0.55f;
                t.ParallaxStrength = 0.024f;
                t.PomSamples = 16;
                t.PomQuality = 1;
                t.PomMaxDistanceMeters = 20f;
                t.PomSelfShadow = false;
                t.TriplanarEnabled = true;
                break;
        }
        return t;
    }

    private static Vector3 ParseTint(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return Vector3.One;
        var h = hex.TrimStart('#');
        if (h.Length != 6 || !int.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out int v)) return Vector3.One;
        return new Vector3(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);
    }
}
