using System.Numerics;
using System.Text.Json;
using Engine.Assets;
using Engine.Core;
using Engine.Graphics;
using Engine.Input;
using Engine.Lighting;
using Engine.ProjectSystem;
using Engine.Scene;
using Engine.Serialization;
using Engine.Terrain;

namespace Engine.Editor.Bridge;

public sealed partial class EditorEngineController : IDisposable
{
    private const int MaxUndoSteps = 40;

    private readonly IViewportRenderer _renderer;
    private readonly ProjectManager _projectManager;
    private readonly ContentBrowserService _contentBrowser;
    private readonly IHostPlatformServices _host;
    private readonly EditorCameraController _camera;
    private readonly InputState _inputState;

    private readonly System.Threading.Timer _autosaveDebounceTimer;
    private readonly System.Threading.Timer _periodicAutosaveTimer;
    private readonly object _sceneLock = new();

    private readonly List<string> _undoStack = new();
    private readonly List<string> _redoStack = new();
    private DateTime _lastUndoPushUtc = DateTime.MinValue;

    private LoadedProject? _activeProject;
    private SceneDocument? _validationScene;
    private Dictionary<string, Vector4> _lightmapRects = new();
    private bool _hasUnsavedChanges;
    private string _saveState = "idle"; // idle | dirty | saving | saved | error
    private string? _lastSaveError;
    private DateTime _lastSavedUtc;
    private long _meshRevisionCounter = 1;
    private bool _isDisposed;
    private readonly ViewportGizmoController _gizmos = new();
    private readonly TerrainEditorController _terrainEditor = new();
    private readonly AssetStoreService _assetStore = new(AppDomain.CurrentDomain.BaseDirectory);
    private readonly TerrainLibraryService _terrainLibrary = new(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "TerrainLibrary"));
    private CancellationTokenSource? _terrainLibraryDownloadCts;
    private readonly Dictionary<string, PbrMaterialTuning> _customMaterialPresets = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _lastLandscapeEmitUtc = DateTime.MinValue;
    private FogVolumeComponentData? _copiedFogClipboard;
    private volatile bool _overlaysDirty = true;
    private int _lastViewportW = 1280;
    private int _lastViewportH = 720;

    private CancellationTokenSource? _bakeCts;
    private bool _isBaking;

    public event Action<BridgeEventMessage>? OnEvent;

    public bool HasActiveProject => _activeProject is not null || _validationScene is not null;
    public EditorCameraController Camera => _camera;
    public InputState Input => _inputState;
    public bool IsLandscapeSculptMode => _terrainEditor.IsSculptModeActive || _terrainEditor.IsPaintModeActive;
    public bool IsLandscapeSculpting => _terrainEditor.IsSculptingActive;
    public bool ShouldSuspendCameraLook => _terrainEditor.ShouldSuspendCameraLook;

    public EditorEngineController(
        IViewportRenderer renderer,
        IHostPlatformServices host,
        InputState inputState,
        EditorCameraController camera,
        ProjectManager? projectManager = null,
        ContentBrowserService? contentBrowser = null)
    {
        _renderer = renderer;
        _host = host;
        _inputState = inputState;
        _camera = camera;
        _projectManager = projectManager ?? new ProjectManager();
        _contentBrowser = contentBrowser ?? new ContentBrowserService();

        _contentBrowser.AssetsChanged += () => EmitEvent("assets.changed", new { });

        _autosaveDebounceTimer = new System.Threading.Timer(_ => ExecuteAutosave("debounce"), null, Timeout.Infinite, Timeout.Infinite);
        _periodicAutosaveTimer = new System.Threading.Timer(_ => ExecuteAutosave("periodic"), null, TimeSpan.FromSeconds(45), TimeSpan.FromSeconds(45));
    }

    private SceneDocument? CurrentSceneLocked => _activeProject?.Scene ?? _validationScene;

    public async Task<BridgeResponseMessage> HandleRequestJsonAsync(string rawJson)
    {
        BridgeRequestMessage? req;
        try
        {
            req = JsonSerializer.Deserialize<BridgeRequestMessage>(rawJson, EngineJsonOptions.Default);
            if (req is null || string.IsNullOrWhiteSpace(req.Type))
            {
                return ErrorResponse(string.Empty, "unknown", "Mensagem de requisição inválida.");
            }
        }
        catch (Exception ex)
        {
            return ErrorResponse(string.Empty, "unknown", $"JSON inválido: {ex.Message}");
        }

        try
        {
            object? result = req.Type switch
            {
                "car.place" => PlaceCar(req.Payload!.Value),
                "car.toggle" => ToggleDrive(),
                "car.status" => DriveStatus(),
                "flora" => Flora(req.Payload??default),
                "app.getInfo" => GetAppInfo(),
                "window.minimize" => RunVoid(() => _host.MinimizeWindow()),
                "window.toggleMaximize" => new { maximized = ToggleMax() },
                "window.close" => RunVoid(() => { SaveNow(captureThumbnail: true); _host.CloseWindow(); }),

                "projects.list" => new { projects = _projectManager.ListRecentProjects(), defaultLocation = EnginePaths.ProjectsDirectory },
                "projects.pickFolder" => PickFolder(req.Payload),
                "projects.validate" => ValidateProject(req.Payload),
                "projects.create" => CreateProject(req.Payload),
                "projects.open" => OpenProject(req.Payload),
                "projects.openFolder" => OpenProjectFolder(req.Payload),
                "projects.removeRecent" => RemoveRecentProject(req.Payload),
                "projects.returnToBrowser" => ReturnToBrowser(),

                "viewport.setRect" => SetViewportRect(req.Payload),
                "viewport.setUiBlocking" => SetUiBlocking(req.Payload),
                "viewport.capture" => CaptureViewport(req.Payload),
                "input.setTextActive" => SetTextActive(req.Payload),

                "scene.getState" => GetSceneState(),
                "scene.selectEntity" => SelectEntity(req.Payload),
                "scene.updateEntity" => UpdateEntity(req.Payload),
                "scene.updateEntitiesBatch" => UpdateEntitiesBatch(req.Payload),
                "scene.deleteEntity" => DeleteEntity(req.Payload),
                "scene.save" => SaveNow(captureThumbnail: true),
                "scene.undo" => Undo(),
                "scene.redo" => Redo(),
                "scene.openValidationScene" => OpenValidationScene(),

                "fog.create" => CreateFogVolume(req.Payload),
                "fog.duplicate" => DuplicateFogVolume(req.Payload),
                "fog.applyPreset" => ApplyFogPreset(req.Payload),
                "fog.coverTerrain" => CoverTerrainWithFog(req.Payload),
                "fog.copyProperties" => CopyFogProperties(req.Payload),
                "fog.pasteProperties" => PasteFogProperties(req.Payload),
                "fog.resetDefaults" => ResetFogDefaults(req.Payload),
                "fog.setPlacementMode" => SetFogPlacementMode(req.Payload),
                "editor.setGizmo" => SetEditorGizmo(req.Payload),
                "editor.getGizmoState" => _gizmos.State,

                "terrain.estimate" => EstimateTerrain(req.Payload),
                "terrain.create" => CreateTerrain(req.Payload),
                "terrain.importCreate" => ImportCreateTerrain(req.Payload),
                "terrain.pickHeightmap" => PickTerrainHeightmap(),
                "terrainLibrary.list" => _terrainLibrary.List(),
                "terrainLibrary.download" => await DownloadTerrainLibraryAsync(req.Payload).ConfigureAwait(false),
                "terrainLibrary.preview" => await PreviewTerrainLibraryAsync(req.Payload).ConfigureAwait(false),
                "terrainLibrary.cancel" => CancelTerrainLibraryDownload(),
                "primitive.create" => CreatePrimitive(req.Payload),

                "landscape.getState" => GetLandscapeState(),
                "landscape.setMode" => SetLandscapeMode(req.Payload),
                "landscape.setTool" => SetLandscapeTool(req.Payload),
                "landscape.updateBrush" => UpdateLandscapeBrush(req.Payload),
                "landscape.applyPreset" => ApplyLandscapePreset(req.Payload),
                "landscape.savePreset" => SaveLandscapePreset(req.Payload),
                "landscape.importAlphaMask" => ImportLandscapeAlphaMask(req.Payload),
                "landscape.generateRelief" => GenerateLandscapeRelief(req.Payload),
                "landscape.undo" => LandscapeUndo(),
                "landscape.redo" => LandscapeRedo(),
                "landscape.jumpHistory" => LandscapeJumpHistory(req.Payload),
                "landscape.erosionStart" => StartLandscapeErosion(req.Payload),
                "landscape.erosionCancel" => CancelLandscapeErosion(),
                "landscape.selectionAction" => LandscapeSelectionAction(req.Payload),
                "landscape.importHeightmap" => ImportLandscapeHeightmap(req.Payload),
                "landscape.exportHeightmap" => ExportLandscapeHeightmap(req.Payload),
                "landscape.clearRamp" => RunVoid(() => { _terrainEditor.SculptSystem.ClearRamp(); EmitLandscapeState(); }),
                "assetStore.getCatalog" => GetAssetStoreCatalog(),
                "assetStore.getDetails" => GetAssetStoreDetails(req.Payload ?? default),
                "assetStore.toggleFavorite" => ToggleAssetStoreFavorite(req.Payload ?? default),
                "assetStore.install" => await InstallAssetStoreItemAsync(req.Payload ?? default).ConfigureAwait(false),
                "assetStore.uninstall" => UninstallAssetStoreItem(req.Payload ?? default),
                "paint.getState" => GetPaintState(),
                "material.setOriginalMode" => SetMaterialOriginalModeCmd(req.Payload ?? default),
                "paint.applyAutoLandscape" => ApplyAutoLandscapeCmd(req.Payload ?? default),
                "paint.setTool" => SetPaintToolCmd(req.Payload ?? default),
                "paint.updateBrush" => UpdatePaintBrushCmd(req.Payload ?? default),
                "paint.addLayer" => AddPaintLayerCmd(req.Payload ?? default),
                "paint.removeLayer" => RemovePaintLayerCmd(req.Payload ?? default),
                "paint.moveLayer" => MovePaintLayerCmd(req.Payload ?? default),
                "paint.updateLayer" => UpdatePaintLayerCmd(req.Payload ?? default),
                "paint.resetLayerDefaults" => ResetPaintLayerDefaultsCmd(),
                "paint.setDebugMask" => SetPaintDebugMaskCmd(req.Payload ?? default),
                "paint.selectLayer" => SelectPaintLayerCmd(req.Payload ?? default),
                "paint.fillLayer" => FillPaintLayerCmd(),
                "paint.undo" => UndoPaintCmd(),
                "paint.redo" => RedoPaintCmd(),
                "material.updateTuning" => UpdateMaterialTuningCmd(req.Payload ?? default),
                "material.applyAntiTilingPreset" => ApplyAntiTilingPresetCmd(req.Payload ?? default),
                "material.applyQualityPreset" => ApplyQualityPresetCmd(req.Payload ?? default),
                "material.resetDefaults" => ResetMaterialDefaultsCmd(),
                "material.saveCustomPreset" => SaveCustomMaterialPresetCmd(req.Payload ?? default),
                "material.applyCustomPreset" => ApplyCustomMaterialPresetCmd(req.Payload ?? default),
                "material.getDiagnostics" => _renderer.GetTerrainMaterialDiagnostics(),
                "entity.assignAssetMaterial" => AssignAssetMaterialToEntityCmd(req.Payload ?? default),
                "terrain.openMaterialValidation" => OpenMaterialValidationScene(),
                "editor.maximizeForBenchmark" => RunVoid(() => { if (!_host.IsWindowMaximized) _host.ToggleMaximizeWindow(); }),
                "landscape.pointer" => HandleLandscapePointerCommand(req.Payload),

                "environment.update" => UpdateEnvironment(req.Payload),
                "environment.resetEarthDefaults" => ResetEarthDefaults(),
                "environment.applyPreset" => ApplyPreset(req.Payload),
                "environment.applyWeatherPreset" => ApplyWeatherPreset(req.Payload),
                "environment.applyCloudQualityPreset" => ApplyCloudQualityPreset(req.Payload),
                "environment.resetClouds" => ResetCloudsDefaults(),
                "environment.applyVolumetricPreset" => ApplyVolumetricPreset(req.Payload),
                "environment.applyVolumetricQualityPreset" => ApplyVolumetricQualityPreset(req.Payload),
                "environment.resetVolumetricLighting" => ResetVolumetricLightingDefaults(),
                "environment.setDebugView" => SetDebugView(req.Payload),

                "lighting.bakeStart" => StartBake(req.Payload),
                "lighting.bakeCancel" => CancelBake(),

                "camera.focusSelected" => FocusSelectedEntity(),
                "camera.reset" => ResetCamera(),
                "camera.setPose" => SetCameraPose(req.Payload),
                "render.updateSettings" => UpdateRenderSettings(req.Payload),
                "editor.updateLayout" => UpdateEditorLayout(req.Payload),

                "assets.list" => ListAssets(req.Payload),
                "assets.openFolder" => OpenAssetsFolder(),

                _ => throw new NotSupportedException($"Comando desconhecido: {req.Type}")
            };

            return new BridgeResponseMessage
            {
                Id = req.Id,
                Type = req.Type,
                Ok = true,
                Data = result
            };
        }
        catch (Exception ex)
        {
            EngineLogger.Error("Bridge", $"Command '{req.Type}' failed", ex);
            return ErrorResponse(req.Id, req.Type, ex.Message);
        }
    }

    private bool ToggleMax()
    {
        _host.ToggleMaximizeWindow();
        return _host.IsWindowMaximized;
    }

    private static object RunVoid(Action action)
    {
        action();
        return new { success = true };
    }

    private object GetAppInfo()
    {
        return new
        {
            name = EngineVersion.Name,
            version = EngineVersion.Version,
            defaultProjectsDir = EnginePaths.ProjectsDirectory,
            gpuName = _renderer.GpuName,
            dedicatedVramMb = _renderer.DedicatedVramMb,
            graphicsApi = "DirectX 12",
            maximized = _host.IsWindowMaximized
        };
    }

    private object PickFolder(JsonElement? payload)
    {
        string initial = EnginePaths.ProjectsDirectory;
        if (payload.HasValue && payload.Value.TryGetProperty("initialPath", out var p) && p.ValueKind == JsonValueKind.String)
        {
            var candidate = p.GetString();
            if (!string.IsNullOrWhiteSpace(candidate) && Directory.Exists(candidate)) initial = candidate;
        }
        var selected = _host.PickFolder(initial, "Selecionar pasta de destino do projeto");
        return new { path = selected };
    }

    private object ValidateProject(JsonElement? payload)
    {
        return _projectManager.ValidateNewProject(GetStringProp(payload, "name"), GetStringProp(payload, "location"));
    }

    private object CreateProject(JsonElement? payload)
    {
        var loaded = _projectManager.CreateProject(GetStringProp(payload, "name"), GetStringProp(payload, "location"));
        ActivateProject(loaded);
        return BuildProjectLoadedState(loaded);
    }

    private object OpenProject(JsonElement? payload)
    {
        var loaded = _projectManager.OpenProject(GetStringProp(payload, "projectFilePath"));
        ActivateProject(loaded);
        return BuildProjectLoadedState(loaded);
    }

    private object OpenProjectFolder(JsonElement? payload)
    {
        _projectManager.OpenInExplorer(GetStringProp(payload, "projectDirectory"));
        return new { success = true };
    }

    private object RemoveRecentProject(JsonElement? payload)
    {
        _projectManager.RemoveFromRecent(GetStringProp(payload, "id"));
        return new { projects = _projectManager.ListRecentProjects() };
    }

    private object ReturnToBrowser()
    {
        CancelBake();
        if (_activeProject is not null)
        {
            SaveNow(captureThumbnail: true);
        }

        lock (_sceneLock)
        {
            _activeProject = null;
            _validationScene = null;
            _hasUnsavedChanges = false;
            _saveState = "idle";
            _undoStack.Clear();
            _redoStack.Clear();
            _lightmapRects.Clear();
        }
        _contentBrowser.StopWatching();
        StopCar(); _serra=null; _floraMeshes.Clear(); _renderer.ClearMeshes();
        _renderer.SetSceneRenderables(Array.Empty<SceneRenderable>());
        _renderer.UploadLightmapAtlas(null);
        _renderer.UploadBakedProbes(Array.Empty<GpuProbeData>());
        _host.SetViewportRect(0, 0, 0, 0, false);

        return new { projects = _projectManager.ListRecentProjects() };
    }

    private void ActivateProject(LoadedProject loaded)
    {
        SceneEnvironmentHelper.EnsureEnvironmentEntities(loaded.Scene);
        var (probes, lightmap) = LightingPersistence.LoadBakedLighting(loaded.ProjectDirectory);

        lock (_sceneLock)
        {
            _terrainEditor.Clear();
            _activeProject = loaded;
            _validationScene = null;
            _hasUnsavedChanges = false;
            _saveState = "saved";
            _lastSavedUtc = DateTime.UtcNow;
            _undoStack.Clear();
            _redoStack.Clear();
            _lightmapRects.Clear();

            ApplyCameraFromSceneLocked(loaded.Scene);
            SyncRendererSettingsLocked(loaded.Scene, loaded.EditorLayout);

            StopCar(); _serra=null; _floraMeshes.Clear(); _renderer.ClearMeshes();
            RebuildAllMeshesAndRenderablesLocked();
            _renderer.UploadBakedProbes(probes);
            _renderer.UploadLightmapAtlas(lightmap);
        }

        _contentBrowser.WatchProjectAssets(loaded.ProjectDirectory);
    }

    public object OpenValidationScene()
    {
        CancelBake();
        var valScene = ValidationSceneBuilder.CreateValidationScene();

        lock (_sceneLock)
        {
            if (_activeProject is not null)
            {
                _terrainEditor.SaveAllTerrains(_activeProject.Scene, _activeProject.ProjectDirectory);
                _projectManager.SaveProject(_activeProject);
            }

            _terrainEditor.Clear();
            // Validation scenes are not regular projects, but terrain paint weights and
            // installed validation materials still need a stable project/cache directory.
            var validationProjectDir = Path.Combine(_assetStore.CacheDirectory, "ValidationProject");
            Directory.CreateDirectory(validationProjectDir);
            foreach (var terrainEntity in valScene.Entities.Where(e => e.Kind == EntityKind.Terrain && e.Terrain is not null))
            {
                var terrainData = _terrainEditor.EnsureTerrainData(terrainEntity, validationProjectDir);
                // EnsureTerrainData runs before the new validation scene becomes current.
                // Register again afterwards so scene-generation changes such as sculpted
                // heights cannot be replaced by stale cached terrain on the first sync.
                _terrainEditor.RegisterPrebuiltTerrain(terrainEntity.Id, terrainData, validationProjectDir);
            }
            _activeProject = null;
            _validationScene = valScene;
            _hasUnsavedChanges = false;
            _saveState = "saved";
            _undoStack.Clear();
            _redoStack.Clear();
            _lightmapRects.Clear();

            var valTerrain = valScene.Entities.FirstOrDefault(e => e.Kind == EntityKind.Terrain && e.Terrain is not null);
            if (valTerrain is not null)
            {
                var prebuilt = ValidationSceneBuilder.CreateSculptedValidationTerrainData(valTerrain);
                _terrainEditor.RegisterPrebuiltTerrain(valTerrain.Id, prebuilt);
                _terrainEditor.SetMode(LandscapeEditorMode.Sculpt, valScene, validationProjectDir);
            }

            ApplyCameraFromSceneLocked(valScene);
            SyncRendererSettingsLocked(valScene, new EditorLayoutSettings());

            StopCar(); _serra=null; _floraMeshes.Clear(); _renderer.ClearMeshes();
            RebuildAllMeshesAndRenderablesLocked();
            _renderer.UploadBakedProbes(Array.Empty<GpuProbeData>());
            _renderer.UploadLightmapAtlas(null);
        }

        _contentBrowser.StopWatching();
        EngineLogger.Info("Scene", "Opened dedicated Lighting Validation Scene.");

        return new
        {
            loaded = true,
            recoveredFromBackup = false,
            isValidationScene = true,
            project = new
            {
                id = "validation-scene",
                name = "Cena de Validação (Iluminação)",
                directory = string.Empty,
                projectFilePath = string.Empty,
                lastModifiedUtc = DateTime.UtcNow
            },
            layout = new EditorLayoutSettings(),
            scene = BuildSceneDto(valScene),
            landscape = _terrainEditor.BuildStateDto(valScene, GetCurrentViewProj())
        };
    }

    private object SetViewportRect(JsonElement? payload)
    {
        _host.SetViewportRect(
            GetDoubleProp(payload, "x"),
            GetDoubleProp(payload, "y"),
            GetDoubleProp(payload, "width"),
            GetDoubleProp(payload, "height"),
            GetBoolProp(payload, "visible", true),
            GetDoubleProp(payload, "dpr"));
        return new { success = true };
    }

    private object CaptureViewport(JsonElement? payload)
    {
        int width = (int)GetDoubleProp(payload, "width", 1920);
        int height = (int)GetDoubleProp(payload, "height", 1080);
        string? path = _host.SaveFile("PNG sem perdas (*.png)|*.png", "Capturar imagem do viewport", "Viewport.png");
        if (string.IsNullOrWhiteSpace(path)) return new { canceled = true };

        _renderer.RequestNativeCapture(path, width, height, (ok, output) =>
            EmitEvent("viewport.captureCompleted", new { success = ok, path = output, width, height,
                error = ok ? null : "A captura nativa do DirectX 12 falhou." }));
        return new { accepted = true, path, width, height, format = "PNG" };
    }

    public void UpdateViewportDimensions(int pixelWidth, int pixelHeight)
    {
        _lastViewportW = Math.Max(pixelWidth, 64);
        _lastViewportH = Math.Max(pixelHeight, 64);
    }

    private object SetUiBlocking(JsonElement? payload)
    {
        bool blocking = GetBoolProp(payload, "blocking", false);
        _host.SetUiBlockingViewport(blocking);
        return new { blocking };
    }

    private object SetTextActive(JsonElement? payload)
    {
        bool active = GetBoolProp(payload, "active", false);
        _host.SetTextInputActive(active);
        return new { active };
    }

    private object GetSceneState()
    {
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked;
            if (scene is null) return new { loaded = false };
            if (_activeProject is not null) return BuildProjectLoadedState(_activeProject);
            return new
            {
                loaded = true,
                isValidationScene = true,
                layout = new EditorLayoutSettings(),
                scene = BuildSceneDto(scene)
            };
        }
    }

    private object SelectEntity(JsonElement? payload)
    {
        var entityId = GetOptionalStringProp(payload, "entityId");
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            scene.SelectedEntityId = entityId;
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object UpdateEntity(JsonElement? payload)
    {
        if (!payload.HasValue) throw new ArgumentException("Payload ausente.");
        var entityId = GetStringProp(payload, "entityId");

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            var entity = scene.Entities.FirstOrDefault(e => e.Id == entityId)
                ?? throw new InvalidOperationException("Entidade não encontrada.");

            PushUndoSnapshotLocked(coalesce: true);
            bool rebuildMesh = false;

            if (payload.Value.TryGetProperty("name", out var nameProp) && nameProp.ValueKind == JsonValueKind.String)
            {
                var nextName = nameProp.GetString()?.Trim();
                if (!string.IsNullOrEmpty(nextName)) entity.Name = nextName;
            }

            if (payload.Value.TryGetProperty("visible", out var visProp) && (visProp.ValueKind == JsonValueKind.True || visProp.ValueKind == JsonValueKind.False))
            {
                entity.Visible = visProp.GetBoolean();
            }

            if (payload.Value.TryGetProperty("transform", out var trProp) && trProp.ValueKind == JsonValueKind.Object)
            {
                if (TryReadVector3(trProp, "position", out var pos)) entity.Transform.Position = pos;
                if (TryReadVector3(trProp, "rotation", out var rot)) entity.Transform.Rotation = rot;
                if (TryReadVector3(trProp, "scale", out var scl))
                {
                    entity.Transform.Scale = new Vector3(
                        Math.Clamp(scl.X, 0.01f, 100f),
                        Math.Clamp(scl.Y, 0.01f, 100f),
                        Math.Clamp(scl.Z, 0.01f, 100f));
                }
            }

            if (entity.Terrain is not null && payload.Value.TryGetProperty("terrain", out var terProp) && terProp.ValueKind == JsonValueKind.Object)
            {
                if (terProp.TryGetProperty("widthMeters", out var w) && w.TryGetSingle(out var wf))
                {
                    var clamped = Math.Clamp(wf, TerrainGenerator.MinDimensionMeters, TerrainGenerator.MaxDimensionMeters);
                    if (MathF.Abs(clamped - entity.Terrain.WidthMeters) > 0.001f) { entity.Terrain.WidthMeters = clamped; rebuildMesh = true; }
                }
                if (terProp.TryGetProperty("lengthMeters", out var l) && l.TryGetSingle(out var lf))
                {
                    var clamped = Math.Clamp(lf, TerrainGenerator.MinDimensionMeters, TerrainGenerator.MaxDimensionMeters);
                    if (MathF.Abs(clamped - entity.Terrain.LengthMeters) > 0.001f) { entity.Terrain.LengthMeters = clamped; rebuildMesh = true; }
                }
                if (terProp.TryGetProperty("resolution", out var r) && r.TryGetInt32(out var ri))
                {
                    var clamped = Math.Clamp(ri, TerrainGenerator.MinResolution, TerrainGenerator.MaxChunkedResolution);
                    if (clamped != entity.Terrain.Resolution) { entity.Terrain.Resolution = clamped; rebuildMesh = true; }
                }
                if (terProp.TryGetProperty("minHeightMeters", out var minh) && minh.TryGetSingle(out var minhf))
                {
                    entity.Terrain.MinHeightMeters = Math.Clamp(minhf, -2000f, 0f);
                    var td = _terrainEditor.TryGetTerrainData(entity.Id);
                    if (td is not null) td.Heightmap.MinHeightMeters = entity.Terrain.MinHeightMeters;
                }
                if (terProp.TryGetProperty("maxHeightMeters", out var h) && h.TryGetSingle(out var hf))
                {
                    entity.Terrain.MaxHeightMeters = Math.Clamp(hf, 1f, TerrainGenerator.MaxAllowedHeightMeters);
                    var td = _terrainEditor.TryGetTerrainData(entity.Id);
                    if (td is not null) td.Heightmap.MaxHeightMeters = entity.Terrain.MaxHeightMeters;
                }
                if (terProp.TryGetProperty("lodScreenErrorScale", out var lods) && lods.TryGetSingle(out var lodsf))
                    entity.Terrain.LodScreenErrorScale = Math.Clamp(lodsf, 0.25f, 4f);
                if (terProp.TryGetProperty("tileSizeMeters", out var ts) && ts.TryGetSingle(out var tsf))
                    entity.Terrain.TileSizeMeters = Math.Clamp(tsf, 0.25f, 256f);
                if (terProp.TryGetProperty("triplanarCheckerboard", out var tri) && (tri.ValueKind == JsonValueKind.True || tri.ValueKind == JsonValueKind.False))
                    entity.Terrain.TriplanarCheckerboard = tri.GetBoolean();
                if (terProp.TryGetProperty("primaryColorHex", out var pc) && pc.ValueKind == JsonValueKind.String)
                    entity.Terrain.PrimaryColorHex = pc.GetString() ?? entity.Terrain.PrimaryColorHex;
                if (terProp.TryGetProperty("secondaryColorHex", out var sc) && sc.ValueKind == JsonValueKind.String)
                    entity.Terrain.SecondaryColorHex = sc.GetString() ?? entity.Terrain.SecondaryColorHex;
                if (terProp.TryGetProperty("lineIntensity", out var li) && li.TryGetSingle(out var lif))
                    entity.Terrain.LineIntensity = Math.Clamp(lif, 0f, 1f);
                if (terProp.TryGetProperty("roughness", out var rg) && rg.TryGetSingle(out var rgf))
                    entity.Terrain.Roughness = Math.Clamp(rgf, 0.04f, 1f);
                if (terProp.TryGetProperty("metallic", out var mt) && mt.TryGetSingle(out var mtf))
                    entity.Terrain.Metallic = Math.Clamp(mtf, 0f, 1f);
            }

            if (entity.Primitive is not null && payload.Value.TryGetProperty("primitive", out var primProp) && primProp.ValueKind == JsonValueKind.Object)
            {
                if (primProp.TryGetProperty("material", out var matProp) && matProp.ValueKind == JsonValueKind.Object)
                {
                    var m = entity.Primitive.Material;
                    if (matProp.TryGetProperty("baseColorHex", out var bc) && bc.ValueKind == JsonValueKind.String)
                        m.BaseColorHex = bc.GetString() ?? m.BaseColorHex;
                    if (matProp.TryGetProperty("metallic", out var mt) && mt.TryGetSingle(out var mtf))
                        m.Metallic = Math.Clamp(mtf, 0f, 1f);
                    if (matProp.TryGetProperty("roughness", out var rg) && rg.TryGetSingle(out var rgf))
                        m.Roughness = Math.Clamp(rgf, 0.04f, 1f);
                    if (matProp.TryGetProperty("aoFactor", out var ao) && ao.TryGetSingle(out var aof))
                        m.AoFactor = Math.Clamp(aof, 0f, 1f);
                    if (matProp.TryGetProperty("emissiveHex", out var eh) && eh.ValueKind == JsonValueKind.String)
                        m.EmissiveHex = eh.GetString() ?? m.EmissiveHex;
                    if (matProp.TryGetProperty("emissiveIntensity", out var ei) && ei.TryGetSingle(out var eif))
                        m.EmissiveIntensity = Math.Clamp(eif, 0f, 50f);
                    if (matProp.TryGetProperty("isStatic", out var st) && (st.ValueKind == JsonValueKind.True || st.ValueKind == JsonValueKind.False))
                        m.IsStatic = st.GetBoolean();
                    if (matProp.TryGetProperty("castShadows", out var cs) && (cs.ValueKind == JsonValueKind.True || cs.ValueKind == JsonValueKind.False))
                        m.CastShadows = cs.GetBoolean();
                }
            }

            if (entity.FogVolume is not null && payload.Value.TryGetProperty("fogVolume", out var fogProp) && fogProp.ValueKind == JsonValueKind.Object)
            {
                var updatedFog = JsonSerializer.Deserialize<FogVolumeComponentData>(fogProp.GetRawText(), EngineJsonOptions.Default);
                if (updatedFog is not null)
                {
                    entity.FogVolume = updatedFog;
                }
            }

            if (rebuildMesh && entity.Terrain is not null)
            {
                _terrainEditor.EnsureTerrainData(entity, _activeProject?.ProjectDirectory);
            }

            if (scene.Environment.BakedLighting.HasBakedData)
            {
                scene.Environment.BakedLighting.IsDirty = true;
            }

            SyncRenderablesLocked();
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object DeleteEntity(JsonElement? payload)
    {
        var entityId = GetStringProp(payload, "entityId");
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            var target = scene.Entities.FirstOrDefault(e => e.Id == entityId);
            if (target is null) return BuildSceneDto(scene);

            // Protect core environment folder/entities from accidental deletion
            if (target.Kind is EntityKind.Folder or EntityKind.Atmosphere or EntityKind.Sun or EntityKind.SkyLight or EntityKind.PostProcessing)
            {
                throw new InvalidOperationException("Entidades essenciais do Ambiente não podem ser excluídas (use a opção Visível/Ativo).");
            }

            if (target.Kind == EntityKind.Terrain && _terrainEditor.IsSculptModeActive)
            {
                _terrainEditor.HandleDeleteInSculpt(scene);
                SyncRenderablesLocked();
                MarkDirtyLocked();
                EmitLandscapeState();
                return BuildSceneDto(scene);
            }

            PushUndoSnapshotLocked(coalesce: false);
            scene.Entities.Remove(target);
            if (scene.SelectedEntityId == entityId)
            {
                scene.SelectedEntityId = scene.Entities.FirstOrDefault()?.Id;
            }
            if (target.Kind == EntityKind.Terrain)
            {
                _terrainEditor.RemoveTerrain(entityId, _renderer);
            }
            else
            {
                _renderer.RemoveMesh(entityId);
            }
            SyncRenderablesLocked();
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object EstimateTerrain(JsonElement? payload) => TerrainGenerator.ValidateAndEstimate(ParseTerrainRequest(payload));

    private object CreateTerrain(JsonElement? payload)
    {
        var req = ParseTerrainRequest(payload);
        var estimate = TerrainGenerator.ValidateAndEstimate(req);
        if (!estimate.IsValid) throw new InvalidOperationException(estimate.ValidationError ?? "Parâmetros de terreno inválidos.");

        SceneDocument scene;
        lock (_sceneLock)
        {
            scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            PushUndoSnapshotLocked(coalesce: false);

            var terrainData = new TerrainComponentData
            {
                WidthMeters = req.WidthMeters,
                LengthMeters = req.LengthMeters,
                Resolution = req.Resolution,
                MinHeightMeters = -500f,
                MaxHeightMeters = req.MaxHeightMeters,
                ChunkSizeQuads = 64,
                MaterialName = req.MaterialName,
                TileSizeMeters = Math.Clamp(req.TileSizeMeters, 0.25f, 256f)
            };

            var entity = new SceneEntity
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = req.Name.Trim(),
                Kind = EntityKind.Terrain,
                Visible = true,
                Transform = new TransformData(),
                Terrain = terrainData
            };

            scene.Entities.Add(entity);
            scene.SelectedEntityId = entity.Id;
            _terrainEditor.EnsureTerrainData(entity, _activeProject?.ProjectDirectory);

            float radius = MathF.Sqrt(req.WidthMeters * req.WidthMeters + req.LengthMeters * req.LengthMeters) * 0.32f;
            _camera.FrameTarget(entity.Transform.Position, Math.Clamp(radius, 40f, 1200f));
            SyncCameraToSceneLocked();
            SyncRenderablesLocked();
            EmitLandscapeState();
        }

        if (_activeProject is not null) SaveNow(captureThumbnail: true);
        return BuildSceneDto(scene);
    }

    private object ImportCreateTerrain(JsonElement? payload)
    {
        string? path = GetOptionalStringProp(payload, "path");
        string format = GetStringProp(payload, "format", "auto").ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(path))
        {
            const string filter = "Heightmaps suportados (*.png;*.raw;*.r16;*.tif;*.tiff;*.exr)|*.png;*.raw;*.r16;*.tif;*.tiff;*.exr|Todos os suportados|*.png;*.raw;*.r16;*.tif;*.tiff;*.exr";
            path = _host.PickFile(filter, "Importar heightmap", _activeProject?.ProjectDirectory);
        }
        if (string.IsNullOrWhiteSpace(path)) return new { cancelled = true };
        if (!File.Exists(path)) throw new FileNotFoundException("Heightmap não encontrado.", path);

        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (format == "auto") format = extension.TrimStart('.');
        if (format is not ("png" or "raw" or "r16" or "tif" or "tiff" or "exr"))
            throw new NotSupportedException("Formatos de heightmap não suportados.");
        if ((extension == ".png" && format != "png") || ((extension is ".raw" or ".r16") && format is not ("raw" or "r16")) || ((extension is ".tif" or ".tiff") && format is not ("tif" or "tiff")) || (extension == ".exr" && format != "exr"))
            throw new InvalidDataException("O formato escolhido não corresponde à extensão do arquivo.");

        int sourceWidth = GetIntProp(payload, "sourceWidth", 0);
        int sourceHeight = GetIntProp(payload, "sourceHeight", 0);
        int resolution = GetIntProp(payload, "resolution", 1025);
        float width = GetFloatProp(payload, "widthMeters", 2000f);
        float length = GetFloatProp(payload, "lengthMeters", 2000f);
        float minHeight = GetFloatProp(payload, "minHeightMeters", -100f);
        float maxHeight = GetFloatProp(payload, "maxHeightMeters", 400f);
        bool flipY = GetBoolProp(payload, "flipY", false);
        bool invert = GetBoolProp(payload, "invert", false);
        bool bigEndian = GetStringProp(payload, "byteOrder", "little").Equals("big", StringComparison.OrdinalIgnoreCase);
        if (!float.IsFinite(minHeight) || !float.IsFinite(maxHeight) || maxHeight <= minHeight || minHeight < -500f || maxHeight > TerrainGenerator.MaxAllowedHeightMeters)
            throw new InvalidDataException($"A faixa de altura deve ser finita, crescente e estar entre -500 m e {TerrainGenerator.MaxAllowedHeightMeters} m.");
        if (format is "raw" or "r16" && (sourceWidth < 2 || sourceHeight < 2))
            throw new InvalidDataException("Para RAW/R16 informe largura e altura em amostras; o arquivo não possui cabeçalho.");

        var req = new TerrainCreationRequest(
            GetStringProp(payload, "name", Path.GetFileNameWithoutExtension(path)), width, length,
            resolution, Math.Clamp(maxHeight, 1f, TerrainGenerator.MaxAllowedHeightMeters),
            GetStringProp(payload, "materialName", "Quadriculado Procedural"),
            GetFloatProp(payload, "tileSizeMeters", 8f), AllowChunkedHighResolution: true);
        var estimate = TerrainGenerator.ValidateAndEstimate(req);
        if (!estimate.IsValid) throw new InvalidOperationException(estimate.ValidationError ?? "Parâmetros de terreno inválidos.");

        var heightmap = new TerrainHeightmap(resolution, width, length, minHeight, maxHeight);
        if (format == "png") heightmap.ImportPng(path, minHeight, maxHeight, flipY, invert);
        else if (format is "raw" or "r16") heightmap.ImportRaw16(path, sourceWidth, sourceHeight, minHeight, maxHeight, flipY, invert, bigEndian);
        else if (format is "tif" or "tiff") heightmap.ImportTiff(path, minHeight, maxHeight, flipY, invert, GetBoolProp(payload, "normalize", true));
        else heightmap.ImportExr(path, minHeight, maxHeight, GetStringProp(payload, "exrChannel", "R"), flipY, invert, GetBoolProp(payload, "normalize", true));
        heightmap.CaptureAsOriginal();

        SceneDocument scene;
        lock (_sceneLock)
        {
            scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            PushUndoSnapshotLocked(coalesce: false);
            var terrain = new TerrainComponentData
            {
                WidthMeters = width, LengthMeters = length, Resolution = resolution,
                MinHeightMeters = minHeight, MaxHeightMeters = maxHeight, ChunkSizeQuads = 64,
                MaterialName = req.MaterialName, TileSizeMeters = Math.Clamp(req.TileSizeMeters, 0.25f, 256f)
            };
            terrain.HeightmapRelativePath = Path.Combine("Heightmaps", $"{Guid.NewGuid():N}.heightmap").Replace('\\', '/');
            terrain.OriginalHeightmapRelativePath = terrain.HeightmapRelativePath;
            var entity = new SceneEntity
            {
                Id = Guid.NewGuid().ToString("N"), Name = req.Name, Kind = EntityKind.Terrain,
                Visible = true, Transform = new TransformData(), Terrain = terrain
            };
            scene.Entities.Add(entity);
            scene.SelectedEntityId = entity.Id;
            var data = _terrainEditor.EnsureTerrainData(entity, _activeProject?.ProjectDirectory);
            _terrainEditor.ReplaceTerrainHeightmap(entity.Id, heightmap);
            data.MarkAllDirty();
            _terrainEditor.NotifyHeightmapEdited();
            float radius = MathF.Sqrt(width * width + length * length) * 0.32f;
            _camera.FrameTarget(entity.Transform.Position, Math.Clamp(radius, 40f, 1200f));
            SyncCameraToSceneLocked();
            SyncRenderablesLocked();
            EmitLandscapeState();
        }
        if (_activeProject is not null) SaveNow(captureThumbnail: true);
        return BuildSceneDto(scene);
    }

    private object PickTerrainHeightmap()
    {
        var path = _host.PickFile(
            "Heightmaps suportados (*.png;*.raw;*.r16;*.tif;*.tiff;*.exr)|*.png;*.raw;*.r16;*.tif;*.tiff;*.exr|Todos os suportados|*.png;*.raw;*.r16;*.tif;*.tiff;*.exr",
            "Selecionar heightmap", _activeProject?.ProjectDirectory);
        return new { path };
    }

    private async Task<object> DownloadTerrainLibraryAsync(JsonElement? payload)
    {
        string id = GetStringProp(payload, "assetId");
        if (string.IsNullOrWhiteSpace(id)) throw new InvalidDataException("Selecione um terreno do catálogo.");
        _terrainLibraryDownloadCts?.Cancel();
        _terrainLibraryDownloadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _terrainLibraryDownloadCts = cts;
        var progress = new Progress<TerrainDownloadProgress>(p => EmitEvent("terrainLibrary.downloadProgress", p));
        try
        {
            var result = await _terrainLibrary.DownloadAsync(id, progress, cts.Token).ConfigureAwait(false);
            EmitEvent("terrainLibrary.downloadFinished", result);
            return result;
        }
        finally
        {
            if (ReferenceEquals(_terrainLibraryDownloadCts, cts)) _terrainLibraryDownloadCts = null;
            cts.Dispose();
        }
    }

    private async Task<object> PreviewTerrainLibraryAsync(JsonElement? payload)
    {
        string id = GetStringProp(payload, "assetId");
        var entry = _terrainLibrary.List().FirstOrDefault(x => x.Id == id && x.IsInstalled)
            ?? throw new InvalidOperationException("Baixe o heightmap antes de pedir a prévia 3D.");
        string install = Path.Combine(_terrainLibrary.RootDirectory, "Installed", entry.Id);
        string manifestPath = Path.Combine(install, "terrain.json");
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(manifestPath).ConfigureAwait(false));
        var root = manifest.RootElement;
        var raster = root.GetProperty("raster");
        int sourceWidth = raster.GetProperty("width").GetInt32();
        int sourceHeight = raster.GetProperty("height").GetInt32();
        if (sourceWidth < 2 || sourceHeight < 2 || (long)sourceWidth * sourceHeight > 268_435_456)
            throw new NotSupportedException($"A prévia aceita até 268 megapixels; este mapa tem {sourceWidth}×{sourceHeight} amostras.");
        string relative = root.GetProperty("heightmap").GetString() ?? throw new InvalidDataException("Manifest sem heightmap.");
        string source = Path.GetFullPath(Path.Combine(install, relative));
        (float width, float maxHeight) = entry.Id switch
        {
            "mountain-range-8k" => (8000f, 1400f), "rocky-peaks-4k" => (4000f, 900f), "rugged-rivers-4k" => (4000f, 650f),
            "grand-mountain-4k" => (4000f, 800f), "canyon-river-4k" => (4000f, 500f), "rocky-land-rivers-2k" => (3000f, 400f),
            "dark-alien-2k" => (3000f, 600f), "great-lakes-2k" => (4000f, 200f), "ridge-1025" => (2000f, 250f),
            "rolling-hills-1025" => (2000f, 150f), _ => (2000f, 400f)
        };
        var heightmap = new TerrainHeightmap(513, width, width, 0f, maxHeight);
        switch (Path.GetExtension(source).ToLowerInvariant())
        {
            case ".png": heightmap.ImportPng(source, 0f, maxHeight, normalize: true); break;
            case ".exr": heightmap.ImportExr(source, 0f, maxHeight, "R", normalize: true); break;
            case ".tif": case ".tiff": heightmap.ImportTiff(source, 0f, maxHeight, normalize: true); break;
            default: throw new NotSupportedException("O heightmap instalado usa um formato não suportado para preview.");
        }
        var terrain = new TerrainData("terrain-preview-" + Guid.NewGuid().ToString("N"), heightmap, 64);
        var meshes = terrain.CollectChunkUpdates(Vector3.Zero, forceAll: true).ToArray();
        string capturePath = Path.Combine(Path.GetTempPath(), $"engine-terrain-preview-{Guid.NewGuid():N}.png");
        var captured = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Vector3 oldCameraPosition;
        float oldYaw, oldPitch;
        SceneDocument scene;
        lock (_sceneLock)
        {
            scene = CurrentSceneLocked ?? throw new InvalidOperationException("Abra um projeto ou cena antes de visualizar um terreno.");
            oldCameraPosition = _camera.Position; oldYaw = _camera.YawDegrees; oldPitch = _camera.PitchDegrees;
            foreach (var mesh in meshes) _renderer.UploadOrUpdateMesh(mesh.Id, mesh);
            _renderer.UploadTerrainCurvatureMap(TerrainMaterialDistribution.BuildGpuCurvatureTexture(heightmap, 128), 128);
            float extent = width * 0.5f;
            var cameraPosition = new Vector3(0f, maxHeight + Math.Max(100f, extent * 0.15f), extent * 0.25f);
            var target = new Vector3(0f, heightmap.SampleHeight(0f, 0f), 0f);
            var forward = Vector3.Normalize(target - cameraPosition);
            _camera.Position = cameraPosition;
            _camera.YawDegrees = Engine.Mathematics.CoordinateSystem.RadiansToDegrees(MathF.Atan2(forward.Z, forward.X));
            _camera.PitchDegrees = Engine.Mathematics.CoordinateSystem.RadiansToDegrees(MathF.Asin(Math.Clamp(forward.Y, -1f, 1f)));
            var view = Engine.Mathematics.CoordinateSystem.CreateLookAtRH(cameraPosition, target, Vector3.UnitY);
            var projection = _camera.GetProjectionMatrix(_lastViewportW / (float)Math.Max(_lastViewportH, 1));
            _renderer.SetCamera(view, projection, cameraPosition);
            var planes = TerrainData.ExtractFrustumPlanes(view * projection);
            var renderables = terrain.EnumerateChunks().Where(chunk => chunk.IntersectsFrustum(planes)).Select(chunk => new SceneRenderable
            {
                EntityId = terrain.EntityId, MeshId = chunk.MeshId, Visible = true, WorldMatrix = Matrix4x4.Identity,
                Material = new TerrainMaterialParams { IsCheckerboard = false, IsTerrainChunk = true, TerrainChunkX = chunk.ChunkX, TerrainChunkZ = chunk.ChunkZ, TerrainChunkLod = chunk.CurrentLod }
            }).ToArray();
            _renderer.SetSceneRenderables(renderables);
            _renderer.UpdateRenderSettings(new RenderSettings
            {
                Preset = scene.Environment.Preset, ShowGrid = false, ShowEditorOverlays = false, DebugView = DebugViewMode.Lit,
                Atmosphere = scene.Environment.Atmosphere, Sun = scene.Environment.Sun,
                GlobalIllumination = scene.Environment.GlobalIllumination, AmbientOcclusion = scene.Environment.AmbientOcclusion,
                PostProcessing = scene.Environment.PostProcessing, VolumetricClouds = scene.Environment.VolumetricClouds,
                VolumetricLighting = scene.Environment.VolumetricLighting,
                TerrainWorldRectXZ = new Vector4(-extent, -extent, extent, extent), TerrainHeightRange = new Vector2(0f, maxHeight),
                HasPaintedPbrLayer = true, Layer1PhysicalSizeMeters = 4f, Layer1AnisotropicLevel = 8,
                Layer1AntiTilingEnabled = true, Layer1AntiTilingQuality = 2, TerrainMultiLayerIndependentEnabled = true,
                TerrainHeightBlendWidth = 0.18f, TerrainHeightInfluence = 0.72f, TerrainManualPaintPriority = 0.85f,
                TerrainDistanceCullingMeters = width * 2f, TerrainCurvatureMapEnabled = true
            });
            Directory.CreateDirectory(Path.GetDirectoryName(capturePath)!);
            _renderer.RequestNativeCapture(capturePath, 640, 360, (success, _) => captured.TrySetResult(success));
        }

        try
        {
            bool success = await captured.Task.WaitAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            if (!success || !File.Exists(capturePath)) throw new IOException("O renderer DirectX 12 não concluiu a captura da prévia.");
            byte[] png = await File.ReadAllBytesAsync(capturePath).ConfigureAwait(false);
            return new { assetId = id, dataUrl = "data:image/png;base64," + Convert.ToBase64String(png), width = 640, height = 360, sourceWidth, sourceHeight, renderer = _renderer.GpuName };
        }
        finally
        {
            lock (_sceneLock)
            {
                foreach (var mesh in meshes) _renderer.RemoveMesh(mesh.Id);
                _camera.Position = oldCameraPosition; _camera.YawDegrees = oldYaw; _camera.PitchDegrees = oldPitch;
                if (CurrentSceneLocked is { } current)
                {
                    _renderer.SetCamera(_camera.GetViewMatrix(), _camera.GetProjectionMatrix(_lastViewportW / (float)Math.Max(_lastViewportH, 1)), _camera.Position);
                    SyncRendererSettingsLocked(current, _activeProject?.EditorLayout ?? new EditorLayoutSettings());
                    SyncRenderablesLocked();
                }
                _overlaysDirty = true;
            }
            if (File.Exists(capturePath)) File.Delete(capturePath);
        }
    }

    private object CancelTerrainLibraryDownload()
    {
        _terrainLibraryDownloadCts?.Cancel();
        return new { success = true };
    }

    private object CreatePrimitive(JsonElement? payload)
    {
        var shapeStr = GetStringProp(payload, "shape", "Cube");
        if (!Enum.TryParse<PrimitiveKind>(shapeStr, true, out var shape)) shape = PrimitiveKind.Cube;
        var name = GetStringProp(payload, "name", shape switch
        {
            PrimitiveKind.Cube => "Cubo",
            PrimitiveKind.Sphere => "Esfera",
            PrimitiveKind.Cylinder => "Cilindro",
            PrimitiveKind.Plane => "Plano",
            _ => "Objeto"
        });

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            PushUndoSnapshotLocked(coalesce: false);

            var spawnPos = _camera.Position + _camera.Forward * 8f;
            spawnPos.Y = MathF.Max(1.0f, spawnPos.Y);

            var entity = new SceneEntity
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name,
                Kind = EntityKind.Primitive,
                Visible = true,
                Transform = new TransformData { Position = spawnPos, Scale = Vector3.One },
                Primitive = new PrimitiveComponentData { Shape = shape, Material = new PbrMaterialData() }
            };

            var mesh = PrimitiveMeshGenerator.Generate(entity.Id, shape, ++_meshRevisionCounter);
            _renderer.UploadOrUpdateMesh(entity.Id, mesh);
            scene.Entities.Add(entity);
            scene.SelectedEntityId = entity.Id;
            SyncRenderablesLocked();
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object UpdateEnvironment(JsonElement? payload)
    {
        if (!payload.HasValue) throw new ArgumentException("Payload ausente.");

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            PushUndoSnapshotLocked(coalesce: true);

            var patchJson = payload.Value.GetRawText();
            var existingJson = JsonSerializer.Serialize(scene.Environment, EngineJsonOptions.Default);

            // Merge only provided top-level environment sections
            var env = scene.Environment;
            if (payload.Value.TryGetProperty("atmosphere", out var atmoEl))
                env.Atmosphere = JsonSerializer.Deserialize<AtmosphereSettings>(atmoEl.GetRawText(), EngineJsonOptions.Default) ?? env.Atmosphere;
            if (payload.Value.TryGetProperty("sun", out var sunEl))
            {
                var nextSun = JsonSerializer.Deserialize<SunSettings>(sunEl.GetRawText(), EngineJsonOptions.Default);
                if (nextSun is not null)
                {
                    if (env.BakedLighting.HasBakedData &&
                        (MathF.Abs(nextSun.ElevationDegrees - env.Sun.ElevationDegrees) > 0.5f ||
                         MathF.Abs(nextSun.AzimuthDegrees - env.Sun.AzimuthDegrees) > 0.5f))
                    {
                        env.BakedLighting.IsDirty = true;
                    }
                    env.Sun = nextSun;
                }
            }
            if (payload.Value.TryGetProperty("globalIllumination", out var giEl))
                env.GlobalIllumination = JsonSerializer.Deserialize<GlobalIlluminationSettings>(giEl.GetRawText(), EngineJsonOptions.Default) ?? env.GlobalIllumination;
            if (payload.Value.TryGetProperty("ambientOcclusion", out var aoEl))
                env.AmbientOcclusion = JsonSerializer.Deserialize<AmbientOcclusionSettings>(aoEl.GetRawText(), EngineJsonOptions.Default) ?? env.AmbientOcclusion;
            if (payload.Value.TryGetProperty("postProcessing", out var ppEl))
                env.PostProcessing = JsonSerializer.Deserialize<PostProcessingSettings>(ppEl.GetRawText(), EngineJsonOptions.Default) ?? env.PostProcessing;
            if (payload.Value.TryGetProperty("volumetricClouds", out var vcEl))
                env.VolumetricClouds = JsonSerializer.Deserialize<VolumetricCloudSettings>(vcEl.GetRawText(), EngineJsonOptions.Default) ?? env.VolumetricClouds;
            if (payload.Value.TryGetProperty("volumetricLighting", out var vlEl))
                env.VolumetricLighting = JsonSerializer.Deserialize<VolumetricLightingSettings>(vlEl.GetRawText(), EngineJsonOptions.Default) ?? env.VolumetricLighting;
            if (payload.Value.TryGetProperty("bakedLighting", out var bkEl))
                env.BakedLighting = JsonSerializer.Deserialize<BakedLightingMetadata>(bkEl.GetRawText(), EngineJsonOptions.Default) ?? env.BakedLighting;

            SyncRendererSettingsLocked(scene, _activeProject?.EditorLayout ?? new EditorLayoutSettings());
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object ResetEarthDefaults()
    {
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            PushUndoSnapshotLocked(coalesce: false);
            scene.Environment.Atmosphere = AtmosphereSettings.CreateEarthDefaults();
            SyncRendererSettingsLocked(scene, _activeProject?.EditorLayout ?? new EditorLayoutSettings());
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object ApplyPreset(JsonElement? payload)
    {
        var presetStr = GetStringProp(payload, "preset", "Gtx1650Optimized");
        if (!Enum.TryParse<GraphicsPreset>(presetStr, true, out var preset))
            preset = GraphicsPreset.Gtx1650Optimized;

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            PushUndoSnapshotLocked(coalesce: false);
            SceneEnvironmentHelper.ApplyGraphicsPreset(scene.Environment, preset);
            SyncRendererSettingsLocked(scene, _activeProject?.EditorLayout ?? new EditorLayoutSettings());
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object ApplyWeatherPreset(JsonElement? payload)
    {
        var weatherStr = GetStringProp(payload, "weatherPreset", "PartlyCloudy");
        if (!Enum.TryParse<WeatherPreset>(weatherStr, true, out var preset))
            preset = WeatherPreset.PartlyCloudy;

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            PushUndoSnapshotLocked(coalesce: false);
            VolumetricCloudSettings.ApplyWeatherPreset(scene.Environment.VolumetricClouds, preset);
            SyncRendererSettingsLocked(scene, _activeProject?.EditorLayout ?? new EditorLayoutSettings());
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object ApplyCloudQualityPreset(JsonElement? payload)
    {
        var qStr = GetStringProp(payload, "qualityPreset", "Gtx1650Optimized");
        if (!Enum.TryParse<CloudQualityPreset>(qStr, true, out var preset))
            preset = CloudQualityPreset.Gtx1650Optimized;

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            PushUndoSnapshotLocked(coalesce: false);
            VolumetricCloudSettings.ApplyQualityPreset(scene.Environment.VolumetricClouds, preset);
            SyncRendererSettingsLocked(scene, _activeProject?.EditorLayout ?? new EditorLayoutSettings());
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object ResetCloudsDefaults()
    {
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            PushUndoSnapshotLocked(coalesce: false);
            scene.Environment.VolumetricClouds = new VolumetricCloudSettings();
            SyncRendererSettingsLocked(scene, _activeProject?.EditorLayout ?? new EditorLayoutSettings());
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object ApplyVolumetricPreset(JsonElement? payload)
    {
        var presetStr = GetStringProp(payload, "volumetricPreset", "NaturalDaylight");
        if (!Enum.TryParse<VolumetricLightingPreset>(presetStr, true, out var preset))
            preset = VolumetricLightingPreset.NaturalDaylight;

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            PushUndoSnapshotLocked(coalesce: false);
            VolumetricLightingSettings.ApplyAtmosphericPreset(scene.Environment.VolumetricLighting, preset);
            SyncRendererSettingsLocked(scene, _activeProject?.EditorLayout ?? new EditorLayoutSettings());
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object ApplyVolumetricQualityPreset(JsonElement? payload)
    {
        var qStr = GetStringProp(payload, "qualityPreset", "Gtx1650Optimized");
        if (!Enum.TryParse<VolumetricQualityPreset>(qStr, true, out var preset))
            preset = VolumetricQualityPreset.Gtx1650Optimized;

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            PushUndoSnapshotLocked(coalesce: false);
            VolumetricLightingSettings.ApplyQualityPreset(scene.Environment.VolumetricLighting, preset);
            SyncRendererSettingsLocked(scene, _activeProject?.EditorLayout ?? new EditorLayoutSettings());
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object ResetVolumetricLightingDefaults()
    {
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            PushUndoSnapshotLocked(coalesce: false);
            scene.Environment.VolumetricLighting = new VolumetricLightingSettings();
            SyncRendererSettingsLocked(scene, _activeProject?.EditorLayout ?? new EditorLayoutSettings());
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object SetDebugView(JsonElement? payload)
    {
        var viewStr = GetStringProp(payload, "debugView", "Lit");
        if (!Enum.TryParse<DebugViewMode>(viewStr, true, out var mode)) mode = DebugViewMode.Lit;

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            scene.Environment.DebugView = mode;
            SyncRendererSettingsLocked(scene, _activeProject?.EditorLayout ?? new EditorLayoutSettings());
            SyncRenderablesLocked();
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object StartBake(JsonElement? payload)
    {
        if (_isBaking) throw new InvalidOperationException("Já existe um processo de baking em execução.");

        SceneDocument snapshotScene;
        string? projectDir;
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            if (payload.HasValue && payload.Value.ValueKind == JsonValueKind.Object)
            {
                var nextMeta = JsonSerializer.Deserialize<BakedLightingMetadata>(payload.Value.GetRawText(), EngineJsonOptions.Default);
                if (nextMeta is not null)
                {
                    nextMeta.HasBakedData = scene.Environment.BakedLighting.HasBakedData;
                    scene.Environment.BakedLighting = nextMeta;
                }
            }
            var cloneJson = JsonSerializer.Serialize(scene, EngineJsonOptions.Default);
            snapshotScene = JsonSerializer.Deserialize<SceneDocument>(cloneJson, EngineJsonOptions.Default)!;
            projectDir = _activeProject?.ProjectDirectory;
        }

        _bakeCts = new CancellationTokenSource();
        _isBaking = true;
        var ct = _bakeCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                var progress = new Progress<BakeProgress>(p =>
                {
                    EmitEvent("lighting.bakeProgress", new
                    {
                        running = true,
                        stage = p.Stage,
                        progress01 = p.Progress01,
                        elapsedSeconds = Math.Round(p.ElapsedSeconds, 1),
                        estimatedRemainingSeconds = p.EstimatedRemainingSeconds.HasValue ? Math.Round(p.EstimatedRemainingSeconds.Value, 1) : (double?)null
                    });
                });

                var result = await LightingBaker.BakeAsync(snapshotScene, progress, ct);

                lock (_sceneLock)
                {
                    var live = CurrentSceneLocked;
                    if (live is not null)
                    {
                        _lightmapRects = result.EntityLightmapRects;
                        live.Environment.BakedLighting.HasBakedData = true;
                        live.Environment.BakedLighting.IsDirty = false;
                        live.Environment.BakedLighting.LastBakedUtc = DateTime.UtcNow;
                        live.Environment.BakedLighting.BakedSunElevation = live.Environment.Sun.ElevationDegrees;
                        live.Environment.BakedLighting.BakedSunAzimuth = live.Environment.Sun.AzimuthDegrees;
                        live.Environment.BakedLighting.ProbeCount = result.Probes.Count;

                        if (!string.IsNullOrEmpty(projectDir))
                        {
                            LightingPersistence.SaveBakedLighting(projectDir, live.Environment.BakedLighting, result);
                        }

                        _renderer.UploadBakedProbes(result.Probes);
                        _renderer.UploadLightmapAtlas(result.Lightmap);
                        SyncRenderablesLocked();
                        MarkDirtyLocked();
                        EmitEvent("scene.updated", BuildSceneDto(live));
                    }
                }

                EmitEvent("lighting.bakeCompleted", new { ok = true, probeCount = result.Probes.Count });
            }
            catch (OperationCanceledException)
            {
                EmitEvent("lighting.bakeCompleted", new { ok = false, cancelled = true });
            }
            catch (Exception ex)
            {
                EngineLogger.Error("Lighting", "Bake failed", ex);
                EmitEvent("lighting.bakeCompleted", new { ok = false, error = ex.Message });
            }
            finally
            {
                _isBaking = false;
            }
        });

        return new { started = true };
    }

    private object CancelBake()
    {
        if (_isBaking && _bakeCts is not null)
        {
            _bakeCts.Cancel();
        }
        return new { cancelled = true };
    }

    public object Undo()
    {
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked;
            if (scene is null) return new { changed = false };

            if (_terrainEditor.IsSculptModeActive && _terrainEditor.TryUndoTerrain(scene))
            {
                SyncRenderablesLocked();
                MarkDirtyLocked();
                var lState = _terrainEditor.BuildStateDto(scene, GetCurrentViewProj());
                EmitEvent("landscape.stateUpdated", lState);
                return BuildSceneDto(scene);
            }
            if (_terrainEditor.IsPaintModeActive)
            {
                var pTerrain = ActivePaintTerrain();
                if (pTerrain is not null && _terrainEditor.UndoPaint(pTerrain, GetActiveOrValidationProjectDir()))
                {
                    SyncRenderablesLocked();
                    if (_activeProject is not null) MarkDirtyLocked();
                    return BuildSceneDto(scene);
                }
            }

            if (_undoStack.Count == 0) return new { changed = false };

            var currentJson = JsonSerializer.Serialize(scene, EngineJsonOptions.Default);
            _redoStack.Add(currentJson);

            var prevJson = _undoStack[^1];
            _undoStack.RemoveAt(_undoStack.Count - 1);

            var restored = JsonSerializer.Deserialize<SceneDocument>(prevJson, EngineJsonOptions.Default)!;
            ApplyRestoredSceneLocked(restored);

            var dto = BuildSceneDto(restored);
            EmitEvent("scene.updated", dto);
            return dto;
        }
    }

    public object Redo()
    {
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked;
            if (scene is null) return new { changed = false };

            if (_terrainEditor.IsSculptModeActive && _terrainEditor.TryRedoTerrain(scene))
            {
                SyncRenderablesLocked();
                MarkDirtyLocked();
                var lState = _terrainEditor.BuildStateDto(scene, GetCurrentViewProj());
                EmitEvent("landscape.stateUpdated", lState);
                return BuildSceneDto(scene);
            }
            if (_terrainEditor.IsPaintModeActive)
            {
                var pTerrain = ActivePaintTerrain();
                if (pTerrain is not null && _terrainEditor.RedoPaint(pTerrain, GetActiveOrValidationProjectDir()))
                {
                    SyncRenderablesLocked();
                    if (_activeProject is not null) MarkDirtyLocked();
                    return BuildSceneDto(scene);
                }
            }

            if (_redoStack.Count == 0) return new { changed = false };

            var currentJson = JsonSerializer.Serialize(scene, EngineJsonOptions.Default);
            _undoStack.Add(currentJson);

            var nextJson = _redoStack[^1];
            _redoStack.RemoveAt(_redoStack.Count - 1);

            var restored = JsonSerializer.Deserialize<SceneDocument>(nextJson, EngineJsonOptions.Default)!;
            ApplyRestoredSceneLocked(restored);

            var dto = BuildSceneDto(restored);
            EmitEvent("scene.updated", dto);
            return dto;
        }
    }

    private void ApplyRestoredSceneLocked(SceneDocument restored)
    {
        SceneEnvironmentHelper.EnsureEnvironmentEntities(restored);
        if (_activeProject is not null)
        {
            _activeProject = _activeProject with { Scene = restored };
        }
        else
        {
            _validationScene = restored;
        }

        StopCar(); _serra=null; _floraMeshes.Clear(); _renderer.ClearMeshes();
        RebuildAllMeshesAndRenderablesLocked();
        SyncRendererSettingsLocked(restored, _activeProject?.EditorLayout ?? new EditorLayoutSettings());
        MarkDirtyLocked();
    }

    private void PushUndoSnapshotLocked(bool coalesce)
    {
        var scene = CurrentSceneLocked;
        if (scene is null) return;

        var now = DateTime.UtcNow;
        if (coalesce && (now - _lastUndoPushUtc).TotalMilliseconds < 450 && _undoStack.Count > 0)
        {
            return;
        }

        _lastUndoPushUtc = now;
        var json = JsonSerializer.Serialize(scene, EngineJsonOptions.Default);
        _undoStack.Add(json);
        if (_undoStack.Count > MaxUndoSteps)
        {
            _undoStack.RemoveAt(0);
        }
        _redoStack.Clear();
    }

    private object FocusSelectedEntity()
    {
        lock (_sceneLock)
        {
            var (center, radius) = GetFocusBoundsLocked();
            if (center.HasValue)
            {
                _camera.FrameTarget(center.Value, radius);
                SyncCameraToSceneLocked();
                MarkDirtyLocked();
            }
            return new { position = _camera.Position, yaw = _camera.YawDegrees, pitch = _camera.PitchDegrees };
        }
    }

    private object ResetCamera()
    {
        lock (_sceneLock)
        {
            _camera.Position = new Vector3(0f, 18f, 38f);
            _camera.YawDegrees = -90f;
            _camera.PitchDegrees = -12f;
            _camera.MoveSpeed = 35f;
            SyncCameraToSceneLocked();
            MarkDirtyLocked();
            return new { position = _camera.Position, yaw = _camera.YawDegrees, pitch = _camera.PitchDegrees };
        }
    }

    private object SetCameraPose(JsonElement? payload)
    {
        lock (_sceneLock)
        {
            if (payload.HasValue && TryReadVector3(payload.Value, "position", out var pos))
                _camera.Position = pos;
            if (payload.HasValue && payload.Value.TryGetProperty("yaw", out var y) && y.TryGetSingle(out var yf))
                _camera.YawDegrees = yf;
            if (payload.HasValue && payload.Value.TryGetProperty("pitch", out var p) && p.TryGetSingle(out var pf))
                _camera.PitchDegrees = Math.Clamp(pf, -89f, 89f);
            if (payload.HasValue && payload.Value.TryGetProperty("nearPlane", out var np) && np.TryGetSingle(out var npf))
                _camera.NearPlane = Math.Clamp(npf, 0.01f, 10f);
            SyncCameraToSceneLocked();
            SyncRenderablesLocked();
            return new { position = _camera.Position, yaw = _camera.YawDegrees, pitch = _camera.PitchDegrees };
        }
    }

    private object UpdateRenderSettings(JsonElement? payload)
    {
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            var layout = _activeProject?.EditorLayout ?? new EditorLayoutSettings();

            if (payload.HasValue)
            {
                if (payload.Value.TryGetProperty("showGrid", out var g) && (g.ValueKind == JsonValueKind.True || g.ValueKind == JsonValueKind.False))
                    layout.ShowGrid = g.GetBoolean();
                if (payload.Value.TryGetProperty("vsync", out var v) && (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False))
                {
                    bool vsync = v.GetBoolean();
                    layout.VSync = vsync;
                    if (_activeProject is not null) _activeProject.Settings.VSync = vsync;
                }
                if (payload.Value.TryGetProperty("targetFps", out var f) && f.TryGetInt32(out var fps))
                {
                    int clamped = Math.Clamp(fps, 30, 300);
                    layout.TargetFps = clamped;
                    if (_activeProject is not null) _activeProject.Settings.TargetFps = clamped;
                }
            }

            SyncRendererSettingsLocked(scene, layout);
            MarkDirtyLocked();
            return layout;
        }
    }

    private object UpdateEditorLayout(JsonElement? payload)
    {
        lock (_sceneLock)
        {
            if (_activeProject is null) return new { success = false };
            if (payload.HasValue)
            {
                if (payload.Value.TryGetProperty("leftPanelWidth", out var l) && l.TryGetInt32(out var lw))
                    _activeProject.EditorLayout.LeftPanelWidth = Math.Clamp(lw, 180, 520);
                if (payload.Value.TryGetProperty("rightPanelWidth", out var r) && r.TryGetInt32(out var rw))
                    _activeProject.EditorLayout.RightPanelWidth = Math.Clamp(rw, 220, 560);
                if (payload.Value.TryGetProperty("bottomPanelHeight", out var b) && b.TryGetInt32(out var bh))
                    _activeProject.EditorLayout.BottomPanelHeight = Math.Clamp(bh, 130, 420);
            }
            MarkDirtyLocked();
            return _activeProject.EditorLayout;
        }
    }

    private object ListAssets(JsonElement? payload)
    {
        if (_activeProject is null) return new { items = Array.Empty<ContentItem>() };
        var subPath = GetOptionalStringProp(payload, "relativePath") ?? string.Empty;
        var query = GetOptionalStringProp(payload, "search");
        return new { items = _contentBrowser.ListDirectory(_activeProject.ProjectDirectory, subPath, query) };
    }

    private object OpenAssetsFolder()
    {
        if (_activeProject is not null) _projectManager.OpenInExplorer(Path.Combine(_activeProject.ProjectDirectory, "Assets"));
        return new { success = true };
    }

    public void UpdateCameraAndSync(float deltaTime, int viewportWidth, int viewportHeight)
    {
        _lastViewportW = Math.Max(viewportWidth, 64);
        _lastViewportH = Math.Max(viewportHeight, 64);
        Vector3? focusCenter = null;
        float focusRadius = 80f;

        lock (_sceneLock)
        {
            if (CurrentSceneLocked is null) return;
            (focusCenter, focusRadius) = GetFocusBoundsLocked();
        }

        var inputSnap = _inputState.ConsumeFrameSnapshot();
        lock(_sceneLock) if(DriveFrame(deltaTime,viewportWidth,viewportHeight))return;
        bool moved = _camera.Update(
            deltaTime,
            inputSnap,
            focusCenter,
            focusRadius,
            suppressMouseRotation: _terrainEditor.ShouldSuspendCameraLook,
            suppressWheelZoom: false);

        float aspect = viewportHeight > 0 ? (float)viewportWidth / viewportHeight : 16f / 9f;
        _renderer.SetCamera(_camera.GetViewMatrix(), _camera.GetProjectionMatrix(aspect), _camera.Position);

        bool terrainHeldModified = false;
        lock (_sceneLock)
        {
            _terrainEditor.MarkNewRenderFrame();
            var scene = CurrentSceneLocked;
            if (scene is not null)
            {
                _terrainEditor.TickContinuousHold(scene, deltaTime, out terrainHeldModified);
                if (terrainHeldModified)
                {
                    MarkDirtyLocked();
                }

                if (moved || _overlaysDirty || terrainHeldModified)
                {
                    if (moved)
                    {
                        SyncCameraToSceneLocked();
                        if (_activeProject is not null) MarkDirtyLocked();
                    }
                    SyncRenderablesLocked();
                    _overlaysDirty = false;
                }
            }
        }

        if ((_terrainEditor.IsSculptModeActive || _terrainEditor.IsPaintModeActive) && (DateTime.UtcNow - _lastLandscapeEmitUtc).TotalMilliseconds > 100)
        {
            _lastLandscapeEmitUtc = DateTime.UtcNow;
            EmitLandscapeState();
        }
    }

    public bool HandleViewportWheel(float wheelDelta, bool alt, bool ctrl)
    {
        lock (_sceneLock)
        {
            if (_terrainEditor.HandleWheelShortcut(wheelDelta, alt, ctrl))
            {
                _overlaysDirty = true;
                EmitLandscapeState();
                return true;
            }
            return false;
        }
    }

    public void HandleLandscapeKeyBracket(bool increase)
    {
        lock (_sceneLock)
        {
            if (_terrainEditor.HandleBracketKey(increase))
            {
                _overlaysDirty = true;
                EmitLandscapeState();
            }
        }
    }

    public void HandleLandscapeDeleteKey()
    {
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked;
            if (scene is not null && _terrainEditor.HandleDeleteInSculpt(scene))
            {
                SyncRenderablesLocked();
                MarkDirtyLocked();
                EmitLandscapeState();
            }
        }
    }

    public bool HandleViewportPointerDown(float localX, float localY, bool isLeftButton)
    {
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked;
            if (scene is null) return false;
            if(_floraOn) return isLeftButton && FloraPointer(localX,localY,true,true);

            float aspect = _lastViewportH > 0 ? (float)_lastViewportW / _lastViewportH : 16f / 9f;
            var view = _camera.GetViewMatrix();
            var proj = _camera.GetProjectionMatrix(aspect);
            ViewportGizmoController.BuildRayFromScreen(localX, localY, _lastViewportW, _lastViewportH, view, proj, _camera.Position, out var ro, out var rd);

            if (_terrainEditor.IsSculptModeActive || _terrainEditor.IsPaintModeActive)
            {
                if (_terrainEditor.HandlePointerDown(
                    scene, ro, rd,
                    isLeft: isLeftButton,
                    isRight: !isLeftButton,
                    shiftDown: _inputState.IsKeyDown(EngineKey.Shift),
                    out bool consumed,
                    out bool modified,
                    mouseLocalX: localX,
                    mouseLocalY: localY,
                    viewportW: _lastViewportW,
                    viewportH: _lastViewportH,
                    viewProj: view * proj))
                {
                    if (modified)
                    {
                        SyncRenderablesLocked();
                        MarkDirtyLocked();
                    }
                    _overlaysDirty = true;
                    EmitLandscapeState();
                    return consumed;
                }
                return false;
            }

            if (!isLeftButton) return false;

            if (_gizmos.State.PlacementMode == FogPlacementMode.ClickPlace)
            {
                ViewportGizmoController.IntersectHorizontalPlane(ro, rd, 0f, out var hit);
                CreateFogVolumeInternalLocked(scene, _gizmos.State.PendingFogKind, _gizmos.State.PendingFogShape, hit, _gizmos.State.PreviewWidthMeters, _gizmos.State.PreviewLengthMeters, _gizmos.State.PreviewHeightMeters);
                _gizmos.State.PlacementMode = FogPlacementMode.None;
                _gizmos.State.GizmoMode = GizmoMode.Translate;
                _overlaysDirty = true;
                EmitEvent("editor.gizmoStateChanged", _gizmos.State);
                EmitEvent("scene.stateUpdated", BuildSceneDto(scene));
                return true;
            }

            if (_gizmos.State.PlacementMode == FogPlacementMode.AreaDrag)
            {
                ViewportGizmoController.IntersectHorizontalPlane(ro, rd, 0f, out var hit);
                _gizmos.State.IsDraggingArea = true;
                _gizmos.State.DragStartWorld = hit;
                _gizmos.State.PreviewWorldPos = hit;
                _gizmos.State.PreviewWidthMeters = 4f;
                _gizmos.State.PreviewLengthMeters = 4f;
                _overlaysDirty = true;
                return true;
            }

            var selected = scene.Entities.FirstOrDefault(e => e.Id == scene.SelectedEntityId);
            if (selected is not null && _gizmos.BeginGizmoDrag(ro, rd, _camera.Position, _camera.Forward, selected))
            {
                PushUndoSnapshotLocked(coalesce: false);
                _overlaysDirty = true;
                return true;
            }

            var pickedId = ViewportGizmoController.PickEntityByRay(ro, rd, scene.Entities);
            if (!string.IsNullOrEmpty(pickedId) && pickedId != scene.SelectedEntityId)
            {
                scene.SelectedEntityId = pickedId;
                _overlaysDirty = true;
                EmitEvent("scene.stateUpdated", BuildSceneDto(scene));
                return true;
            }

            return !string.IsNullOrEmpty(pickedId);
        }
    }

    public bool HandleViewportPointerMove(float localX, float localY, bool leftButtonDown)
    {
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked;
            if (scene is null) return false;
            if(_floraOn) return FloraPointer(localX,localY,leftButtonDown,false);

            float aspect = _lastViewportH > 0 ? (float)_lastViewportW / _lastViewportH : 16f / 9f;
            var view = _camera.GetViewMatrix();
            var proj = _camera.GetProjectionMatrix(aspect);
            ViewportGizmoController.BuildRayFromScreen(localX, localY, _lastViewportW, _lastViewportH, view, proj, _camera.Position, out var ro, out var rd);

            if (_terrainEditor.IsSculptModeActive || _terrainEditor.IsPaintModeActive)
            {
                bool consumed = _terrainEditor.HandlePointerMove(
                    scene, ro, rd,
                    leftButtonDown,
                    _inputState.RightMouseDown,
                    _inputState.IsKeyDown(EngineKey.Shift),
                    deltaSeconds: 0f,
                    out bool modified,
                    mouseLocalX: localX,
                    mouseLocalY: localY,
                    viewportW: _lastViewportW,
                    viewportH: _lastViewportH,
                    viewProj: view * proj);

                if (modified)
                {
                    MarkDirtyLocked();
                }
                _overlaysDirty = true;
                if ((DateTime.UtcNow - _lastLandscapeEmitUtc).TotalMilliseconds > 100)
                {
                    _lastLandscapeEmitUtc = DateTime.UtcNow;
                    EmitLandscapeState();
                }
                return consumed;
            }

            if (_gizmos.State.PlacementMode == FogPlacementMode.ClickPlace)
            {
                ViewportGizmoController.IntersectHorizontalPlane(ro, rd, 0f, out var hit);
                _gizmos.State.PreviewWorldPos = hit;
                _overlaysDirty = true;
                return true;
            }

            if (_gizmos.State.PlacementMode == FogPlacementMode.AreaDrag && _gizmos.State.IsDraggingArea && leftButtonDown)
            {
                ViewportGizmoController.IntersectHorizontalPlane(ro, rd, 0f, out var hit);
                var start = _gizmos.State.DragStartWorld;
                _gizmos.State.PreviewWorldPos = (start + hit) * 0.5f;
                _gizmos.State.PreviewWidthMeters = MathF.Max(2f, MathF.Abs(hit.X - start.X));
                _gizmos.State.PreviewLengthMeters = MathF.Max(2f, MathF.Abs(hit.Z - start.Z));
                _overlaysDirty = true;
                EmitEvent("editor.placementPreview", new
                {
                    width = MathF.Round(_gizmos.State.PreviewWidthMeters, 1),
                    length = MathF.Round(_gizmos.State.PreviewLengthMeters, 1),
                    height = MathF.Round(_gizmos.State.PreviewHeightMeters, 1)
                });
                return true;
            }

            var selected = scene.Entities.FirstOrDefault(e => e.Id == scene.SelectedEntityId);
            if (_gizmos.IsInteracting && leftButtonDown && selected is not null)
            {
                if (_gizmos.UpdateGizmoDrag(ro, rd, selected))
                {
                    SyncRenderablesLocked();
                    _overlaysDirty = true;
                    return true;
                }
            }

            if (_gizmos.UpdateHover(ro, rd, _camera.Position, selected))
            {
                _overlaysDirty = true;
            }

            return false;
        }
    }

    public bool HandleViewportPointerUp(float localX, float localY, bool isLeftButton)
    {
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked;
            if (scene is null) return false;
            if(_floraOn) {_stroke=false;return isLeftButton;}

            if (_terrainEditor.IsSculptModeActive || _terrainEditor.IsPaintModeActive)
            {
                if (_terrainEditor.HandlePointerUp(scene, isLeftButton, !isLeftButton, out bool committed))
                {
                    if (committed)
                    {
                        SyncRenderablesLocked();
                        MarkDirtyLocked();
                    }
                    _overlaysDirty = true;
                    EmitLandscapeState();
                    return true;
                }
                return false;
            }

            if (!isLeftButton) return false;

            if (_gizmos.State.PlacementMode == FogPlacementMode.AreaDrag && _gizmos.State.IsDraggingArea)
            {
                _gizmos.State.IsDraggingArea = false;
                float w = MathF.Max(4f, _gizmos.State.PreviewWidthMeters);
                float l = MathF.Max(4f, _gizmos.State.PreviewLengthMeters);
                float h = MathF.Max(2f, _gizmos.State.PreviewHeightMeters);
                CreateFogVolumeInternalLocked(scene, _gizmos.State.PendingFogKind, _gizmos.State.PendingFogShape, _gizmos.State.PreviewWorldPos, w, l, h);
                _gizmos.State.PlacementMode = FogPlacementMode.None;
                _gizmos.State.GizmoMode = GizmoMode.Translate;
                _overlaysDirty = true;
                EmitEvent("editor.gizmoStateChanged", _gizmos.State);
                EmitEvent("scene.stateUpdated", BuildSceneDto(scene));
                return true;
            }

            if (_gizmos.IsInteracting)
            {
                _gizmos.EndGizmoDrag();
                SyncRenderablesLocked();
                MarkDirtyLocked();
                _overlaysDirty = true;
                EmitEvent("scene.stateUpdated", BuildSceneDto(scene));
                return true;
            }

            return false;
        }
    }

    public bool CancelPlacementOrDrag()
    {
        if (_terrainEditor.IsSculptModeActive || _terrainEditor.IsPaintModeActive)
        {
            lock (_sceneLock)
            {
                if (_terrainEditor.HandleEscape(CurrentSceneLocked))
                {
                    SyncRenderablesLocked();
                    EmitLandscapeState();
                    return true;
                }
            }
        }

        if (_gizmos.State.PlacementMode == FogPlacementMode.None && !_gizmos.IsInteracting) return false;
        _gizmos.State.PlacementMode = FogPlacementMode.None;
        _gizmos.State.IsDraggingArea = false;
        _gizmos.EndGizmoDrag();
        _overlaysDirty = true;
        EmitEvent("editor.gizmoStateChanged", _gizmos.State);
        return true;
    }

    public void SetGizmoModeFromShortcut(GizmoMode mode)
    {
        _gizmos.State.GizmoMode = mode;
        _overlaysDirty = true;
        EmitEvent("editor.gizmoStateChanged", _gizmos.State);
    }

    public void PublishTelemetry(RenderTelemetry telemetry)
    {
        EmitEvent("engine.telemetry", new
        {
            fps = telemetry.Fps,
            onePercentLowFps = telemetry.OnePercentLowFps,
            frameTimeMs = telemetry.FrameTimeMs,
            gpuFrameTimeMs = telemetry.GpuFrameTimeMs,
            cpuFrameTimeMs = telemetry.CpuFrameTimeMs,
            viewportWidth = telemetry.ViewportWidth,
            viewportHeight = telemetry.ViewportHeight,
            gpuName = telemetry.GpuName,
            graphicsApi = telemetry.GraphicsApi,
            dedicatedVramMb = telemetry.DedicatedVramMb,
            vramUsedMb = telemetry.VramUsedMb,
            processRamMb = telemetry.ProcessRamMb,
            drawCalls = telemetry.DrawCalls,
            triangleCount = telemetry.TriangleCount,
            activeFogVolumeCount = telemetry.ActiveFogVolumeCount,
            deviceHealthy = telemetry.DeviceHealthy,
            averageLuminance = telemetry.AverageLuminance,
            currentEv100 = telemetry.CurrentEv100,
            passTimings = telemetry.PassTimings,
            cameraPosition = new { x = MathF.Round(_camera.Position.X, 2), y = MathF.Round(_camera.Position.Y, 2), z = MathF.Round(_camera.Position.Z, 2) },
            cameraSpeed = MathF.Round(_camera.MoveSpeed, 1),
            saveState = _saveState,
            lastSavedUtc = _lastSavedUtc
        });
    }

    private readonly object _saveGate = new();
    public object SaveNow(bool captureThumbnail)
    {
        lock (_saveGate) return SaveProjectCore(captureThumbnail);
    }

    private object SaveProjectCore(bool captureThumbnail)
    {
        LoadedProject? project;
        lock (_sceneLock)
        {
            project = _activeProject;
            if (project is null) return new { saved = false };
            _autosaveDebounceTimer.Change(Timeout.Infinite, Timeout.Infinite);
            SyncCameraToSceneLocked();
            _saveState = "saving";
        }

        EmitSaveStatus();

        try
        {
            _terrainEditor.SaveAllTerrains(project.Scene, project.ProjectDirectory);
            _projectManager.SaveProject(project);
            if (captureThumbnail && _renderer.IsInitialized)
            {
                _renderer.RequestThumbnailCapture(project.ThumbnailFilePath, 640, 360, (ok, path) =>
                {
                    if (ok) EmitEvent("project.thumbnailUpdated", new { path });
                });
            }

            lock (_sceneLock)
            {
                _hasUnsavedChanges = false;
                _saveState = "saved";
                _lastSaveError = null;
                _lastSavedUtc = DateTime.UtcNow;
            }
            EmitSaveStatus();
            return new { saved = true, lastSavedUtc = _lastSavedUtc };
        }
        catch (Exception ex)
        {
            lock (_sceneLock)
            {
                _saveState = "error";
                _lastSaveError = ex.Message;
            }
            EmitSaveStatus();
            throw;
        }
    }

    private void ExecuteAutosave(string reason)
    {
        if (_isDisposed) return;
        bool shouldSave;
        lock (_sceneLock)
        {
            shouldSave = _activeProject is not null && (_hasUnsavedChanges || reason == "debounce");
        }
        if (!shouldSave) return;

        try { SaveNow(captureThumbnail: false); }
        catch (Exception ex) { EngineLogger.Error("Autosave", $"Autosave failed ({reason})", ex); }
    }

    private void MarkDirtyLocked()
    {
        if (_activeProject is null) return;
        _hasUnsavedChanges = true;
        _saveState = "dirty";
        _autosaveDebounceTimer.Change(TimeSpan.FromMilliseconds(900), Timeout.InfiniteTimeSpan);
        EmitSaveStatus();
    }

    private void EmitSaveStatus()
    {
        EmitEvent("project.saveStatus", new
        {
            state = _saveState,
            lastSavedUtc = _lastSavedUtc,
            error = _lastSaveError
        });
    }

    private void ApplyCameraFromSceneLocked(SceneDocument scene)
    {
        _camera.Position = scene.Camera.Position;
        _camera.YawDegrees = scene.Camera.YawDegrees;
        _camera.PitchDegrees = scene.Camera.PitchDegrees;
        _camera.MoveSpeed = scene.Camera.MoveSpeed;
        _camera.FovDegrees = scene.Camera.FovDegrees;
        _camera.NearPlane = scene.Camera.NearPlane;
        _camera.FarPlane = scene.Camera.FarPlane;
    }

    private Matrix4x4 GetCurrentViewProj()
    {
        float aspect = _lastViewportH > 0 ? (float)_lastViewportW / _lastViewportH : 16f / 9f;
        return _camera.GetViewMatrix() * _camera.GetProjectionMatrix(aspect);
    }

    private void SyncRendererSettingsLocked(SceneDocument scene, EditorLayoutSettings layout)
    {
        var rs = new RenderSettings
        {
            ShowGrid = layout.ShowGrid,
            ShowEditorOverlays = scene.Name != "Cena Exclusiva — Validação de Materiais PBR",
            VSync = layout.VSync,
            TargetFps = layout.TargetFps,
            Preset = scene.Environment.Preset,
            DebugView = scene.Environment.DebugView,
            Atmosphere = scene.Environment.Atmosphere,
            Sun = scene.Environment.Sun,
            GlobalIllumination = scene.Environment.GlobalIllumination,
            AmbientOcclusion = scene.Environment.AmbientOcclusion,
            PostProcessing = scene.Environment.PostProcessing,
            VolumetricClouds = scene.Environment.VolumetricClouds,
            VolumetricLighting = scene.Environment.VolumetricLighting
        };
        if (_terrainEditor.TryGetTerrainData(_terrainEditor.ActiveTerrainId ?? string.Empty) is { } td)
        {
            rs.TerrainBrushHitValid = _terrainEditor.HasHit && (_terrainEditor.IsSculptModeActive || _terrainEditor.IsPaintModeActive);
            rs.TerrainBrushWorldPos = _terrainEditor.HitWorldPos;
            rs.TerrainBrushRadius = _terrainEditor.Brush.RadiusMeters;
            rs.TerrainHeightRange = new Vector2(td.Heightmap.MinHeightMeters, td.Heightmap.MaxHeightMeters);
            _terrainEditor.SyncPaintToRenderer(_renderer, td, rs);
        }
        _renderer.UpdateRenderSettings(rs);
    }

    private void RebuildAllMeshesAndRenderablesLocked()
    {
        var scene = CurrentSceneLocked;
        if (scene is null) return;
        foreach (var entity in scene.Entities)
        {
            if (entity.Kind == EntityKind.Terrain && entity.Terrain is not null)
            {
                _terrainEditor.EnsureTerrainData(entity, _activeProject?.ProjectDirectory);
            }
            else if (entity.Kind == EntityKind.Primitive && entity.Primitive is not null)
            {
                MeshData mesh;
                if (!string.IsNullOrWhiteSpace(entity.Primitive.GltfAssetPath) && File.Exists(entity.Primitive.GltfAssetPath))
                {
                    mesh = GltfMeshImporter.Import(entity.Primitive.GltfAssetPath, entity.Id, null, ++_meshRevisionCounter);
                }
                else
                {
                    mesh = PrimitiveMeshGenerator.Generate(entity.Id, entity.Primitive.Shape, ++_meshRevisionCounter);
                }
                _renderer.UploadOrUpdateMesh(entity.Id, mesh);
            }
        }
        SyncRenderablesLocked(forceAllTerrainChunks: true);
    }

    Serra? _serra;
    private void SyncRenderablesLocked(bool forceAllTerrainChunks = false)
    {
        var scene = CurrentSceneLocked;
        if (scene is null) return;
        var list = new List<SceneRenderable>();
        var layout = _activeProject?.EditorLayout ?? new EditorLayoutSettings();
        var rs = new RenderSettings
        {
            ShowGrid = layout.ShowGrid,
            ShowEditorOverlays = scene.Name != "Cena Exclusiva — Validação de Materiais PBR",
            VSync = layout.VSync,
            TargetFps = layout.TargetFps,
            Preset = scene.Environment.Preset,
            DebugView = scene.Environment.DebugView,
            Atmosphere = scene.Environment.Atmosphere,
            Sun = scene.Environment.Sun,
            GlobalIllumination = scene.Environment.GlobalIllumination,
            AmbientOcclusion = scene.Environment.AmbientOcclusion,
            PostProcessing = scene.Environment.PostProcessing,
            VolumetricClouds = scene.Environment.VolumetricClouds,
            VolumetricLighting = scene.Environment.VolumetricLighting
        };

        _terrainEditor.SyncTerrainChunksToRenderer(
            _renderer, scene, _camera.Position, GetCurrentViewProj(),
            GetActiveOrValidationProjectDir(), list, ref rs, forceAllTerrainChunks);

        foreach (var entity in scene.Entities)
        {
            if (entity.Kind != EntityKind.Primitive || entity.Primitive is null) continue;
            var mat = entity.Primitive.Material.ToRenderMaterial();
            if (!string.IsNullOrWhiteSpace(entity.Primitive.Material.AssetMaterialDirectory))
            {
                var texSet = PbrMaterialProcessing.ResolveObjectTextureSet(
                    entity.Primitive.Material.AssetMaterialDirectory,
                    entity.Primitive.Material.AssetMaterialId);
                if (texSet is not null)
                {
                    mat.ObjectTextures = texSet;
                    mat.NormalIsOpenGL = texSet.NormalIsOpenGL;
                    mat.HasMetallicMap = !string.IsNullOrEmpty(texSet.MetallicPath);
                }
            }

            if (_lightmapRects.TryGetValue(entity.Id, out var lmRect))
            {
                mat.LightmapScaleOffset = lmRect;
            }

            Dictionary<int, TerrainMaterialParams>? submeshMats = null;
            if (entity.Primitive.SubmeshOverrides is { Count: > 0 } overrides)
            {
                submeshMats = new Dictionary<int, TerrainMaterialParams>();
                foreach (var kv in overrides)
                {
                    var sm = kv.Value.ToRenderMaterial();
                    if (!string.IsNullOrWhiteSpace(kv.Value.AssetMaterialDirectory))
                    {
                        var texSet = PbrMaterialProcessing.ResolveObjectTextureSet(
                            kv.Value.AssetMaterialDirectory,
                            kv.Value.AssetMaterialId);
                        if (texSet is not null)
                        {
                            sm.ObjectTextures = texSet;
                            sm.NormalIsOpenGL = texSet.NormalIsOpenGL;
                            sm.HasMetallicMap = !string.IsNullOrEmpty(texSet.MetallicPath);
                        }
                    }
                    submeshMats[kv.Key] = sm;
                }
            }

            list.Add(new SceneRenderable
            {
                EntityId = entity.Id,
                MeshId = entity.Id,
                Visible = entity.Visible,
                WorldMatrix = Engine.Mathematics.CoordinateSystem.CreateTransformMatrix(
                    entity.Transform.Position,
                    entity.Transform.Rotation,
                    entity.Transform.Scale),
                Material = mat,
                SubmeshMaterials = submeshMats
            });
        }
        if(scene.Grove.Items.Count>0) foreach(var id in scene.Grove.Items.Select(p=>p.Terrain).Distinct()) if(_terrainEditor.TryGetTerrainData(id) is {} land && scene.Entities.Any(e=>e.Id==id&&e.Visible))
            list.AddRange(Forest.Draw(scene.Grove,land,_camera.Position,_renderer,_floraMeshes,_camera.GetViewMatrix()*_camera.GetProjectionMatrix((float)_lastViewportW/Math.Max(1,_lastViewportH))));
        if(scene.SerraRoad && _activeProject!=null) (_serra??=new Serra(_activeProject.ProjectDirectory)).Draw(_renderer,list,_floraMeshes);
        RenderCar(scene,list,rs);
        _renderer.SetSceneRenderables(list);
        _renderer.SetFogVolumes(ViewportGizmoController.BuildGpuFogVolumes(scene, 0f));

        var overlayLines = (_terrainEditor.IsSculptModeActive || _terrainEditor.IsPaintModeActive)
            ? new List<EditorOverlayLineVertex>()
            : _gizmos.BuildOverlayLines(scene, _camera.Position);
        _terrainEditor.AppendOverlayLines(overlayLines, scene, scene.Environment.DebugView);
        DrawBrush(overlayLines);
        _renderer.SetEditorOverlayLines(overlayLines);
        _renderer.UpdateRenderSettings(rs);
        _overlaysDirty = true;
    }

    private object CreateFogVolume(JsonElement? payload)
    {
        var kindStr = GetStringProp(payload, "kind", "Local");
        var shapeStr = GetStringProp(payload, "shape", "Box");
        if (!Enum.TryParse<FogVolumeKind>(kindStr, true, out var kind)) kind = FogVolumeKind.Local;
        if (!Enum.TryParse<FogVolumeShape>(shapeStr, true, out var shape)) shape = FogVolumeShape.Box;
        bool coverTerrain = GetBoolProp(payload, "coverTerrain", false);

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            var spawn = _camera.Position + _camera.Forward * 24f;
            spawn.Y = MathF.Max(0f, spawn.Y);
            var data = FogVolumeComponentData.CreateForType(kind, shape);
            if (kind == FogVolumeKind.Local || kind == FogVolumeKind.Ground)
            {
                spawn.Y = MathF.Max(0f, data.HeightMeters * 0.5f);
            }

            var entity = CreateFogVolumeInternalLocked(scene, kind, shape, spawn, data.WidthMeters, data.LengthMeters, data.HeightMeters);
            if (coverTerrain && entity.FogVolume is not null)
            {
                var ter = scene.Entities.FirstOrDefault(t => t.Kind == EntityKind.Terrain && t.Terrain is not null);
                if (ter is not null) entity.FogVolume.CoverTerrain(ter, entity.FogVolume.CoverageMarginMeters);
                SyncRenderablesLocked();
                MarkDirtyLocked();
            }
            return BuildSceneDto(scene);
        }
    }

    private SceneEntity CreateFogVolumeInternalLocked(SceneDocument scene, FogVolumeKind kind, FogVolumeShape shape, Vector3 pos, float width, float length, float height)
    {
        SceneEnvironmentHelper.EnsureEnvironmentEntities(scene);
        PushUndoSnapshotLocked(coalesce: false);

        var data = FogVolumeComponentData.CreateForType(kind, shape);
        data.WidthMeters = MathF.Max(1f, width);
        data.LengthMeters = MathF.Max(1f, length);
        data.HeightMeters = MathF.Max(1f, height);

        int existingCount = scene.Entities.Count(e => e.Kind == EntityKind.FogVolume) + 1;
        string baseName = kind switch
        {
            FogVolumeKind.Global => "Névoa Global",
            FogVolumeKind.Ground => $"Névoa Rasteira {existingCount:00}",
            FogVolumeKind.Height => $"Névoa de Altitude {existingCount:00}",
            FogVolumeKind.Layered => $"Névoa em Camadas {existingCount:00}",
            _ => shape switch
            {
                FogVolumeShape.Sphere => $"Névoa Esfera {existingCount:00}",
                FogVolumeShape.Ellipsoid => $"Névoa Elipsoide {existingCount:00}",
                FogVolumeShape.Cylinder => $"Névoa Cilindro {existingCount:00}",
                FogVolumeShape.Capsule => $"Névoa Cápsula {existingCount:00}",
                _ => $"Névoa Caixa {existingCount:00}"
            }
        };

        if (kind == FogVolumeKind.Local || kind == FogVolumeKind.Ground)
        {
            pos.Y = MathF.Max(pos.Y, data.HeightMeters * 0.5f);
        }

        var entity = new SceneEntity
        {
            Id = Guid.NewGuid().ToString("N"),
            ParentId = SceneEnvironmentHelper.FogFolderId,
            Name = baseName,
            Kind = EntityKind.FogVolume,
            Visible = true,
            Transform = new TransformData { Position = pos, Scale = Vector3.One },
            FogVolume = data
        };

        scene.Entities.Add(entity);
        scene.SelectedEntityId = entity.Id;
        SyncRenderablesLocked();
        MarkDirtyLocked();
        _overlaysDirty = true;
        EmitEvent("scene.stateUpdated", BuildSceneDto(scene));
        return entity;
    }

    private object DuplicateFogVolume(JsonElement? payload)
    {
        var entityId = GetStringProp(payload, "entityId");
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            var src = scene.Entities.FirstOrDefault(e => e.Id == entityId && e.FogVolume is not null)
                ?? throw new InvalidOperationException("Volume de névoa não encontrado.");
            PushUndoSnapshotLocked(coalesce: false);

            var copy = new SceneEntity
            {
                Id = Guid.NewGuid().ToString("N"),
                ParentId = src.ParentId ?? SceneEnvironmentHelper.FogFolderId,
                Name = $"{src.Name} (Cópia)",
                Kind = EntityKind.FogVolume,
                Visible = src.Visible,
                Transform = new TransformData
                {
                    Position = src.Transform.Position + new Vector3(8f, 0f, 0f),
                    Rotation = src.Transform.Rotation,
                    Scale = src.Transform.Scale
                },
                FogVolume = src.FogVolume!.Clone()
            };
            scene.Entities.Add(copy);
            scene.SelectedEntityId = copy.Id;
            SyncRenderablesLocked();
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object ApplyFogPreset(JsonElement? payload)
    {
        var entityId = GetStringProp(payload, "entityId");
        var presetStr = GetStringProp(payload, "preset", "SoftGroundFog");
        if (!Enum.TryParse<FogPreset>(presetStr, true, out var preset)) preset = FogPreset.SoftGroundFog;

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            var target = scene.Entities.FirstOrDefault(e => e.Id == entityId && e.FogVolume is not null)
                ?? throw new InvalidOperationException("Volume de névoa não encontrado.");
            PushUndoSnapshotLocked(coalesce: false);
            FogVolumeComponentData.ApplyPreset(target.FogVolume!, preset);
            SyncRenderablesLocked();
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object CoverTerrainWithFog(JsonElement? payload)
    {
        var entityId = GetStringProp(payload, "entityId");
        var modeStr = GetStringProp(payload, "coverageMode", "SelectedTerrain");
        var terrainId = GetOptionalStringProp(payload, "terrainId");
        float margin = GetFloatProp(payload, "marginMeters", 20f);
        if (!Enum.TryParse<FogCoverageMode>(modeStr, true, out var mode)) mode = FogCoverageMode.SelectedTerrain;

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            var target = scene.Entities.FirstOrDefault(e => e.Id == entityId && e.FogVolume is not null)
                ?? throw new InvalidOperationException("Volume de névoa não encontrado.");
            PushUndoSnapshotLocked(coalesce: false);

            var f = target.FogVolume!;
            f.CoverageMode = mode;
            f.CoverageMarginMeters = Math.Clamp(margin, 0f, 1000f);
            if (mode == FogCoverageMode.WholeWorld)
            {
                f.WidthMeters = 4000f;
                f.LengthMeters = 4000f;
                target.Transform.Position = new Vector3(0f, target.Transform.Position.Y, 0f);
            }
            else if (mode == FogCoverageMode.SelectedTerrain)
            {
                var terrain = scene.Entities.FirstOrDefault(t => t.Kind == EntityKind.Terrain && t.Terrain is not null && (string.IsNullOrEmpty(terrainId) || t.Id == terrainId));
                if (terrain is not null)
                {
                    f.CoverTerrain(terrain, f.CoverageMarginMeters);
                    target.Transform.Position = new Vector3(terrain.Transform.Position.X, target.Transform.Position.Y, terrain.Transform.Position.Z);
                }
            }

            SyncRenderablesLocked();
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object CopyFogProperties(JsonElement? payload)
    {
        var entityId = GetStringProp(payload, "entityId");
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            var src = scene.Entities.FirstOrDefault(e => e.Id == entityId && e.FogVolume is not null)
                ?? throw new InvalidOperationException("Volume de névoa não encontrado.");
            _copiedFogClipboard = src.FogVolume!.Clone();
            return new { copied = true };
        }
    }

    private object PasteFogProperties(JsonElement? payload)
    {
        var entityId = GetStringProp(payload, "entityId");
        if (_copiedFogClipboard is null) throw new InvalidOperationException("Nenhuma propriedade de névoa copiada.");

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            var target = scene.Entities.FirstOrDefault(e => e.Id == entityId && e.FogVolume is not null)
                ?? throw new InvalidOperationException("Volume de névoa não encontrado.");
            PushUndoSnapshotLocked(coalesce: false);
            var preservedKind = target.FogVolume!.Kind;
            target.FogVolume = _copiedFogClipboard.Clone();
            target.FogVolume.Kind = preservedKind;
            SyncRenderablesLocked();
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object ResetFogDefaults(JsonElement? payload)
    {
        var entityId = GetStringProp(payload, "entityId");
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            var target = scene.Entities.FirstOrDefault(e => e.Id == entityId && e.FogVolume is not null)
                ?? throw new InvalidOperationException("Volume de névoa não encontrado.");
            PushUndoSnapshotLocked(coalesce: false);
            target.FogVolume = FogVolumeComponentData.CreateForType(target.FogVolume!.Kind, target.FogVolume.Shape);
            SyncRenderablesLocked();
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object UpdateEntitiesBatch(JsonElement? payload)
    {
        if (!payload.HasValue || !payload.Value.TryGetProperty("entityIds", out var idsEl) || !payload.Value.TryGetProperty("fogVolumePatch", out var patchEl))
            throw new ArgumentException("Payload inválido para edição múltipla.");

        var patchDict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(patchEl.GetRawText(), EngineJsonOptions.Default) ?? new();
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            PushUndoSnapshotLocked(coalesce: true);
            foreach (var idItem in idsEl.EnumerateArray())
            {
                var id = idItem.GetString();
                var ent = scene.Entities.FirstOrDefault(e => e.Id == id && e.FogVolume is not null);
                if (ent?.FogVolume is null) continue;
                var currentMap = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(ent.FogVolume, EngineJsonOptions.Default), EngineJsonOptions.Default)!;
                foreach (var kv in patchDict) currentMap[kv.Key] = kv.Value;
                ent.FogVolume = JsonSerializer.Deserialize<FogVolumeComponentData>(JsonSerializer.Serialize(currentMap, EngineJsonOptions.Default), EngineJsonOptions.Default) ?? ent.FogVolume;
            }
            SyncRenderablesLocked();
            MarkDirtyLocked();
            return BuildSceneDto(scene);
        }
    }

    private object SetFogPlacementMode(JsonElement? payload)
    {
        var modeStr = GetStringProp(payload, "mode", "None");
        var kindStr = GetStringProp(payload, "kind", "Local");
        var shapeStr = GetStringProp(payload, "shape", "Box");
        if (!Enum.TryParse<FogPlacementMode>(modeStr, true, out var mode)) mode = FogPlacementMode.None;
        if (!Enum.TryParse<FogVolumeKind>(kindStr, true, out var kind)) kind = FogVolumeKind.Local;
        if (!Enum.TryParse<FogVolumeShape>(shapeStr, true, out var shape)) shape = FogVolumeShape.Box;

        _gizmos.State.PlacementMode = mode;
        _gizmos.State.PendingFogKind = kind;
        _gizmos.State.PendingFogShape = shape;
        _gizmos.State.IsDraggingArea = false;
        var def = FogVolumeComponentData.CreateForType(kind, shape);
        _gizmos.State.PreviewWidthMeters = def.WidthMeters;
        _gizmos.State.PreviewLengthMeters = def.LengthMeters;
        _gizmos.State.PreviewHeightMeters = def.HeightMeters;
        var previewOrigin = _camera.Position + _camera.Forward * 24f;
        _gizmos.State.PreviewWorldPos = new Vector3(previewOrigin.X, 0f, previewOrigin.Z);
        _overlaysDirty = true;
        EmitEvent("editor.gizmoStateChanged", _gizmos.State);
        return _gizmos.State;
    }

    private object SetEditorGizmo(JsonElement? payload)
    {
        if (payload.HasValue)
        {
            if (payload.Value.TryGetProperty("gizmoMode", out var gm) && Enum.TryParse<GizmoMode>(gm.GetString(), true, out var parsedMode))
                _gizmos.State.GizmoMode = parsedMode;
            if (payload.Value.TryGetProperty("gizmoSpace", out var gs) && Enum.TryParse<GizmoSpace>(gs.GetString(), true, out var parsedSpace))
                _gizmos.State.GizmoSpace = parsedSpace;
            if (payload.Value.TryGetProperty("showFogBounds", out var sb) && (sb.ValueKind == JsonValueKind.True || sb.ValueKind == JsonValueKind.False))
                _gizmos.State.ShowFogBounds = sb.GetBoolean();
            if (payload.Value.TryGetProperty("snapEnabled", out var se) && (se.ValueKind == JsonValueKind.True || se.ValueKind == JsonValueKind.False))
                _gizmos.State.SnapEnabled = se.GetBoolean();
            if (payload.Value.TryGetProperty("positionSnapMeters", out var ps) && ps.TryGetSingle(out var psf))
                _gizmos.State.PositionSnapMeters = Math.Clamp(psf, 0.1f, 50f);
            if (payload.Value.TryGetProperty("rotationSnapDegrees", out var rs) && rs.TryGetSingle(out var rsf))
                _gizmos.State.RotationSnapDegrees = Math.Clamp(rsf, 1f, 90f);
            if (payload.Value.TryGetProperty("scaleSnap", out var ss) && ss.TryGetSingle(out var ssf))
                _gizmos.State.ScaleSnap = Math.Clamp(ssf, 0.05f, 5f);
        }
        _overlaysDirty = true;
        EmitEvent("editor.gizmoStateChanged", _gizmos.State);
        return _gizmos.State;
    }

    private void SyncCameraToSceneLocked()
    {
        var scene = CurrentSceneLocked;
        if (scene is null) return;
        scene.Camera.Position = _camera.Position;
        scene.Camera.YawDegrees = _camera.YawDegrees;
        scene.Camera.PitchDegrees = _camera.PitchDegrees;
        scene.Camera.MoveSpeed = _camera.MoveSpeed;
    }

    private (Vector3? Center, float Radius) GetFocusBoundsLocked()
    {
        var scene = CurrentSceneLocked;
        if (scene is null || scene.Entities.Count == 0) return (null, 80f);

        var entity = scene.Entities.FirstOrDefault(e => e.Id == scene.SelectedEntityId)
            ?? scene.Entities.FirstOrDefault(e => e.Kind is EntityKind.Terrain or EntityKind.Primitive);
        if (entity is null) return (Vector3.Zero, 40f);

        if (entity.Terrain is not null)
        {
            float w = entity.Terrain.WidthMeters * entity.Transform.Scale.X;
            float l = entity.Terrain.LengthMeters * entity.Transform.Scale.Z;
            return (entity.Transform.Position, Math.Clamp(MathF.Sqrt(w * w + l * l) * 0.32f, 35f, 1400f));
        }
        if (entity.FogVolume is not null)
        {
            var c = ViewportGizmoController.GetVolumeWorldCenter(entity);
            var he = ViewportGizmoController.GetVolumeHalfExtents(entity);
            float rad = MathF.Sqrt(he.X * he.X + he.Z * he.Z);
            return (c, Math.Clamp(rad * 1.4f, 12f, 220f));
        }
        return (entity.Transform.Position, 12f);
    }

    private object BuildProjectLoadedState(LoadedProject loaded)
    {
        return new
        {
            loaded = true,
            recoveredFromBackup = loaded.RecoveredFromBackup,
            isValidationScene = false,
            project = new
            {
                id = loaded.Metadata.Id,
                name = loaded.Metadata.Name,
                directory = loaded.ProjectDirectory,
                projectFilePath = loaded.ProjectFilePath,
                lastModifiedUtc = loaded.Metadata.LastModifiedUtc
            },
            layout = loaded.EditorLayout,
            scene = BuildSceneDto(loaded.Scene),
            landscape = _terrainEditor.BuildStateDto(loaded.Scene, GetCurrentViewProj())
        };
    }

    private object BuildSceneDto(SceneDocument scene)
    {
        return new
        {
            name = scene.Name,
            selectedEntityId = scene.SelectedEntityId,
            camera = scene.Camera,
            environment = scene.Environment,
            entities = scene.Entities,
            canUndo = _undoStack.Count > 0,
            canRedo = _redoStack.Count > 0
        };
    }

    private static TerrainCreationRequest ParseTerrainRequest(JsonElement? payload)
    {
        return new TerrainCreationRequest(
            Name: GetStringProp(payload, "name", "Terreno"),
            WidthMeters: GetFloatProp(payload, "widthMeters", 2000f),
            LengthMeters: GetFloatProp(payload, "lengthMeters", 2000f),
            Resolution: GetIntProp(payload, "resolution", 257),
            MaxHeightMeters: GetFloatProp(payload, "maxHeightMeters", 400f),
            MaterialName: GetStringProp(payload, "materialName", "Quadriculado Procedural"),
            TileSizeMeters: GetFloatProp(payload, "tileSizeMeters", 8f),
            AllowChunkedHighResolution: true
        );
    }

    private void EmitLandscapeState()
    {
        lock (_sceneLock)
        {
            EmitEvent("landscape.stateUpdated", _terrainEditor.BuildStateDto(CurrentSceneLocked, GetCurrentViewProj()));
        }
    }

    private object HandleLandscapePointerCommand(JsonElement? payload)
    {
        var action = GetStringProp(payload, "action", "move").ToLowerInvariant();
        float nx = Math.Clamp(GetFloatProp(payload, "normX", 0.5f), 0f, 1f);
        float ny = Math.Clamp(GetFloatProp(payload, "normY", 0.5f), 0f, 1f);
        bool left = GetBoolProp(payload, "left", false);
        bool right = GetBoolProp(payload, "right", false);
        bool isLeftBtn = GetBoolProp(payload, "isLeftButton", true);

        float lx = nx * Math.Max(_lastViewportW, 64);
        float ly = ny * Math.Max(_lastViewportH, 64);

        _inputState.SetViewportFocused(true);
        _inputState.SetMouseButton(0, left);
        _inputState.SetMouseButton(1, right);

        switch (action)
        {
            case "down":
                HandleViewportPointerDown(lx, ly, isLeftBtn);
                break;
            case "up":
                HandleViewportPointerUp(lx, ly, isLeftBtn);
                break;
            default:
                HandleViewportPointerMove(lx, ly, left);
                break;
        }
        return GetLandscapeState();
    }

    private object GetLandscapeState()
    {
        lock (_sceneLock)
        {
            return _terrainEditor.BuildStateDto(CurrentSceneLocked, GetCurrentViewProj());
        }
    }

    private object SetLandscapeMode(JsonElement? payload)
    {
        var modeStr = GetStringProp(payload, "mode", "Select");
        if (!Enum.TryParse<LandscapeEditorMode>(modeStr, true, out var mode)) mode = LandscapeEditorMode.Select;
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked;
            _terrainEditor.SetMode(mode, scene, GetActiveOrValidationProjectDir());
            if (scene is not null)
            {
                SyncRenderablesLocked();
                EmitEvent("scene.stateUpdated", BuildSceneDto(scene));
            }
            var dto = _terrainEditor.BuildStateDto(scene, GetCurrentViewProj());
            EmitEvent("landscape.stateUpdated", dto);
            return dto;
        }
    }

    private object SetLandscapeTool(JsonElement? payload)
    {
        var toolStr = GetStringProp(payload, "tool", "Sculpt");
        if (!Enum.TryParse<TerrainSculptTool>(toolStr, true, out var tool)) tool = TerrainSculptTool.Sculpt;
        lock (_sceneLock)
        {
            _terrainEditor.SetActiveTool(tool);
            _overlaysDirty = true;
            var dto = _terrainEditor.BuildStateDto(CurrentSceneLocked, GetCurrentViewProj());
            EmitEvent("landscape.stateUpdated", dto);
            return dto;
        }
    }

    private object UpdateLandscapeBrush(JsonElement? payload)
    {
        if (!payload.HasValue) return GetLandscapeState();
        lock (_sceneLock)
        {
            var b = _terrainEditor.Brush;
            var p = payload.Value;
            if (p.TryGetProperty("radiusMeters", out var rm) && rm.TryGetSingle(out var rmf)) b.RadiusMeters = Math.Clamp(rmf, 0.5f, 350f);
            if (p.TryGetProperty("strength", out var st) && st.TryGetSingle(out var stf)) b.Strength = Math.Clamp(stf, 0.01f, 2f);
            if (p.TryGetProperty("raiseSpeedMps", out var rs) && rs.TryGetSingle(out var rsf)) b.RaiseSpeedMps = Math.Clamp(rsf, 0.5f, 150f);
            if (p.TryGetProperty("falloff", out var fo) && fo.TryGetSingle(out var fof)) b.Falloff = Math.Clamp(fof, 0.01f, 1f);
            if (p.TryGetProperty("smoothness", out var sm) && sm.TryGetSingle(out var smf)) b.Smoothness = Math.Clamp(smf, 0f, 1f);
            if (p.TryGetProperty("spacing", out var sp) && sp.TryGetSingle(out var spf)) b.Spacing = Math.Clamp(spf, 0.05f, 1.5f);
            if (p.TryGetProperty("rotationDegrees", out var rt) && rt.TryGetSingle(out var rtf)) b.RotationDegrees = rtf % 360f;
            if (p.TryGetProperty("horizontalScale", out var hs) && hs.TryGetSingle(out var hsf)) b.HorizontalScale = Math.Clamp(hsf, 0.1f, 5f);
            if (p.TryGetProperty("verticalScale", out var vs) && vs.TryGetSingle(out var vsf)) b.VerticalScale = Math.Clamp(vsf, 0.1f, 5f);
            if (p.TryGetProperty("previewOpacity", out var po) && po.TryGetSingle(out var pof)) b.PreviewOpacity = Math.Clamp(pof, 0.1f, 1f);
            if (p.TryGetProperty("invertMask", out var im) && (im.ValueKind == JsonValueKind.True || im.ValueKind == JsonValueKind.False)) b.InvertMask = im.GetBoolean();
            if (p.TryGetProperty("shape", out var sh) && Enum.TryParse<TerrainBrushShape>(sh.GetString(), true, out var shEnum)) b.Shape = shEnum;
            if (p.TryGetProperty("falloffProfile", out var fp) && Enum.TryParse<TerrainBrushFalloffProfile>(fp.GetString(), true, out var fpEnum)) b.FalloffProfile = fpEnum;
            if (p.TryGetProperty("stampType", out var stp) && Enum.TryParse<TerrainStampType>(stp.GetString(), true, out var stpEnum)) b.StampType = stpEnum;
            if (p.TryGetProperty("smoothIterations", out var si) && si.TryGetInt32(out var sii)) b.SmoothIterations = Math.Clamp(sii, 1, 5);
            if (p.TryGetProperty("smoothKernelSize", out var sk) && sk.TryGetInt32(out var ski)) b.SmoothKernelSize = ski >= 7 ? 7 : (ski >= 5 ? 5 : 3);
            if (p.TryGetProperty("smoothDetailPreservation", out var sdp) && sdp.TryGetSingle(out var sdpf)) b.SmoothDetailPreservation = Math.Clamp(sdpf, 0f, 0.9f);
            if (p.TryGetProperty("smoothEdgePreservation", out var sep) && sep.TryGetSingle(out var sepf)) b.SmoothEdgePreservation = Math.Clamp(sepf, 0f, 1f);
            if (p.TryGetProperty("flattenMode", out var fm) && Enum.TryParse<TerrainFlattenMode>(fm.GetString(), true, out var fmEnum)) b.FlattenMode = fmEnum;
            if (p.TryGetProperty("flattenTarget", out var ft) && Enum.TryParse<TerrainFlattenTarget>(ft.GetString(), true, out var ftEnum)) b.FlattenTarget = ftEnum;
            if (p.TryGetProperty("flattenHeightMeters", out var fh) && fh.TryGetSingle(out var fhf)) b.FlattenHeightMeters = Math.Clamp(fhf, -1000f, 3000f);
            if (p.TryGetProperty("flattenSoftness", out var fs) && fs.TryGetSingle(out var fsf)) b.FlattenSoftness = Math.Clamp(fsf, 0f, 1f);
            if (p.TryGetProperty("rampWidthMeters", out var rw) && rw.TryGetSingle(out var rwf)) b.RampWidthMeters = Math.Clamp(rwf, 2f, 200f);
            if (p.TryGetProperty("rampSoftness", out var rso) && rso.TryGetSingle(out var rsof)) b.RampSoftness = Math.Clamp(rsof, 0.05f, 1f);
            if (p.TryGetProperty("noiseKind", out var nk) && Enum.TryParse<TerrainNoiseKind>(nk.GetString(), true, out var nkEnum)) b.NoiseKind = nkEnum;
            if (p.TryGetProperty("noiseSeed", out var ns) && ns.TryGetInt32(out var nsi)) b.NoiseSeed = nsi;
            if (p.TryGetProperty("noiseFrequency", out var nf) && nf.TryGetSingle(out var nff)) b.NoiseFrequency = Math.Clamp(nff, 0.0005f, 0.25f);
            if (p.TryGetProperty("noiseAmplitude", out var na) && na.TryGetSingle(out var naf)) b.NoiseAmplitude = Math.Clamp(naf, 0.5f, 500f);
            if (p.TryGetProperty("noiseOctaves", out var no) && no.TryGetInt32(out var noi)) b.NoiseOctaves = Math.Clamp(noi, 1, 8);
            if (p.TryGetProperty("noiseLacunarity", out var nl) && nl.TryGetSingle(out var nlf)) b.NoiseLacunarity = Math.Clamp(nlf, 1.2f, 3.5f);
            if (p.TryGetProperty("noiseGain", out var ng) && ng.TryGetSingle(out var ngf)) b.NoiseGain = Math.Clamp(ngf, 0.1f, 0.9f);
            if (p.TryGetProperty("noiseWarpStrength", out var nw) && nw.TryGetSingle(out var nwf)) b.NoiseWarpStrength = Math.Clamp(nwf, 0f, 2f);
            if (p.TryGetProperty("noiseDirectionAngle", out var nd) && nd.TryGetSingle(out var ndf)) b.NoiseDirectionAngle = ndf % 360f;
            if (p.TryGetProperty("erosionIterations", out var ei) && ei.TryGetInt32(out var eii)) b.ErosionIterations = Math.Clamp(eii, 500, 120000);
            if (p.TryGetProperty("erosionRain", out var er) && er.TryGetSingle(out var erf)) b.ErosionRain = Math.Clamp(erf, 0.1f, 3f);
            if (p.TryGetProperty("erosionEvaporation", out var ee) && ee.TryGetSingle(out var eef)) b.ErosionEvaporation = Math.Clamp(eef, 0.002f, 0.25f);
            if (p.TryGetProperty("erosionSedimentCapacity", out var esc) && esc.TryGetSingle(out var escf)) b.ErosionSedimentCapacity = Math.Clamp(escf, 0.5f, 16f);
            if (p.TryGetProperty("erosionDeposition", out var ed) && ed.TryGetSingle(out var edf)) b.ErosionDeposition = Math.Clamp(edf, 0.02f, 0.9f);
            if (p.TryGetProperty("erosionCriticalSlopeDeg", out var ecs) && ecs.TryGetSingle(out var ecsf)) b.ErosionCriticalSlopeDeg = Math.Clamp(ecsf, 10f, 75f);
            if (p.TryGetProperty("erosionHardness", out var eh) && eh.TryGetSingle(out var ehf)) b.ErosionHardness = Math.Clamp(ehf, 0f, 1f);
            if (p.TryGetProperty("erosionScale", out var es) && es.TryGetSingle(out var esf)) b.ErosionScale = Math.Clamp(esf, 0.1f, 5f);
            if (p.TryGetProperty("terraceStepHeightMeters", out var tsh) && tsh.TryGetSingle(out var tshf)) b.TerraceStepHeightMeters = Math.Clamp(tshf, 0.5f, 100f);
            if (p.TryGetProperty("terraceLevels", out var tl) && tl.TryGetInt32(out var tli)) b.TerraceLevels = Math.Clamp(tli, 2, 48);
            if (p.TryGetProperty("terraceSoftness", out var tso) && tso.TryGetSingle(out var tsof)) b.TerraceSoftness = Math.Clamp(tsof, 0f, 1f);
            if (p.TryGetProperty("terraceSlope", out var tsl) && tsl.TryGetSingle(out var tslf)) b.TerraceSlope = Math.Clamp(tslf, 0f, 1f);
            if (p.TryGetProperty("restoreMode", out var rmo) && Enum.TryParse<TerrainRestoreMode>(rmo.GetString(), true, out var rmoEnum)) b.RestoreMode = rmoEnum;
            if (p.TryGetProperty("restoreCustomHeightMeters", out var rch) && rch.TryGetSingle(out var rchf)) b.RestoreCustomHeightMeters = Math.Clamp(rchf, -1000f, 3000f);
            if (p.TryGetProperty("selectionMode", out var slm) && Enum.TryParse<TerrainSelectionMode>(slm.GetString(), true, out var slmEnum)) b.SelectionMode = slmEnum;
            if (p.TryGetProperty("autoSmoothEnabled", out var ase) && (ase.ValueKind == JsonValueKind.True || ase.ValueKind == JsonValueKind.False)) b.AutoSmoothEnabled = ase.GetBoolean();
            if (p.TryGetProperty("autoSmoothStrength", out var ass) && ass.TryGetSingle(out var assf)) b.AutoSmoothStrength = Math.Clamp(assf, 0.02f, 0.85f);
            if (p.TryGetProperty("autoSmoothRadiusScale", out var asr) && asr.TryGetSingle(out var asrf)) b.AutoSmoothRadiusScale = Math.Clamp(asrf, 0.8f, 2.0f);
            if (p.TryGetProperty("autoSmoothIterations", out var asi) && asi.TryGetInt32(out var asii)) b.AutoSmoothIterations = Math.Clamp(asii, 1, 4);
            if (p.TryGetProperty("autoSmoothDetailPreservation", out var asd) && asd.TryGetSingle(out var asdf)) b.AutoSmoothDetailPreservation = Math.Clamp(asdf, 0f, 0.9f);
            if (p.TryGetProperty("autoSmoothHeightPreservation", out var ash) && ash.TryGetSingle(out var ashf)) b.AutoSmoothHeightPreservation = Math.Clamp(ashf, 0f, 1f);
            if (p.TryGetProperty("showRaycastDebug", out var srd) && (srd.ValueKind == JsonValueKind.True || srd.ValueKind == JsonValueKind.False)) b.ShowRaycastDebug = srd.GetBoolean();
            if (p.TryGetProperty("customCurvePoints", out var ccp) && ccp.ValueKind == JsonValueKind.Array)
            {
                var pts = new List<float>();
                foreach (var item in ccp.EnumerateArray())
                    if (item.TryGetSingle(out var pv)) pts.Add(Math.Clamp(pv, 0f, 1f));
                if (pts.Count >= 2) b.CustomCurvePoints = pts.ToArray();
            }

            _overlaysDirty = true;
            var dto = _terrainEditor.BuildStateDto(CurrentSceneLocked, GetCurrentViewProj());
            EmitEvent("landscape.stateUpdated", dto);
            return dto;
        }
    }

    private object ApplyLandscapePreset(JsonElement? payload)
    {
        var presetId = GetStringProp(payload, "presetId", "colina_natural");
        lock (_sceneLock)
        {
            _terrainEditor.ApplyPreset(presetId);
            _overlaysDirty = true;
            var dto = _terrainEditor.BuildStateDto(CurrentSceneLocked, GetCurrentViewProj());
            EmitEvent("landscape.stateUpdated", dto);
            return dto;
        }
    }

    private object SaveLandscapePreset(JsonElement? payload)
    {
        var name = GetStringProp(payload, "name", "Meu Pincel");
        lock (_sceneLock)
        {
            _terrainEditor.SaveCustomPreset(name);
            var dto = _terrainEditor.BuildStateDto(CurrentSceneLocked, GetCurrentViewProj());
            EmitEvent("landscape.stateUpdated", dto);
            return dto;
        }
    }

    private object ImportLandscapeAlphaMask(JsonElement? payload)
    {
        var path = GetOptionalStringProp(payload, "path");
        if (string.IsNullOrWhiteSpace(path))
        {
            path = _host.PickFile("Imagens PNG (*.png)|*.png", "Selecionar Máscara Alpha PNG");
        }
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return GetLandscapeState();

        lock (_sceneLock)
        {
            _terrainEditor.LoadAlphaMaskFromFile(path);
            var dto = _terrainEditor.BuildStateDto(CurrentSceneLocked, GetCurrentViewProj());
            EmitEvent("landscape.stateUpdated", dto);
            return dto;
        }
    }

    private object GenerateLandscapeRelief(JsonElement? payload)
    {
        var presetStr = GetStringProp(payload, "preset", "Mountains");
        if (!Enum.TryParse<TerrainProceduralPreset>(presetStr, true, out var preset)) preset = TerrainProceduralPreset.Mountains;
        float amplitude = GetFloatProp(payload, "amplitudeMeters", 160f);
        float frequency = GetFloatProp(payload, "frequency", 0.0028f);
        int seed = GetIntProp(payload, "seed", 1337);
        int octaves = GetIntProp(payload, "octaves", 5);
        float roughness = GetFloatProp(payload, "roughness", 0.5f);
        bool addToExisting = GetBoolProp(payload, "addToExisting", false);
        bool applyThermal = GetBoolProp(payload, "applyThermalPass", true);
        bool captureOriginal = GetBoolProp(payload, "captureAsOriginal", false);

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            var terrain = _terrainEditor.ResolveActiveTerrain(scene, _activeProject?.ProjectDirectory)
                ?? throw new InvalidOperationException("Nenhum terreno encontrado.");
            var hist = _terrainEditor.GetOrCreateHistory(terrain.EntityId);
            _terrainEditor.SculptSystem.GenerateProceduralRelief(
                terrain, preset, amplitude, frequency, seed, octaves, addToExisting, captureOriginal, hist, roughness, applyThermal);
            _terrainEditor.NotifyHeightmapEdited();
            SyncRenderablesLocked();
            MarkDirtyLocked();
            var dto = _terrainEditor.BuildStateDto(scene, GetCurrentViewProj());
            EmitEvent("landscape.stateUpdated", dto);
            return dto;
        }
    }

    private object LandscapeUndo()
    {
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            if (_terrainEditor.TryUndoTerrain(scene))
            {
                SyncRenderablesLocked();
                MarkDirtyLocked();
            }
            var dto = _terrainEditor.BuildStateDto(scene, GetCurrentViewProj());
            EmitEvent("landscape.stateUpdated", dto);
            return dto;
        }
    }

    private object LandscapeRedo()
    {
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            if (_terrainEditor.TryRedoTerrain(scene))
            {
                SyncRenderablesLocked();
                MarkDirtyLocked();
            }
            var dto = _terrainEditor.BuildStateDto(scene, GetCurrentViewProj());
            EmitEvent("landscape.stateUpdated", dto);
            return dto;
        }
    }

    private object LandscapeJumpHistory(JsonElement? payload)
    {
        var cmdId = GetStringProp(payload, "commandId");
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            if (_terrainEditor.JumpToHistoryEntry(scene, cmdId))
            {
                SyncRenderablesLocked();
                MarkDirtyLocked();
            }
            var dto = _terrainEditor.BuildStateDto(scene, GetCurrentViewProj());
            EmitEvent("landscape.stateUpdated", dto);
            return dto;
        }
    }

    private object StartLandscapeErosion(JsonElement? payload)
    {
        bool onlySelected = GetBoolProp(payload, "onlySelected", false);
        SceneDocument? scene;
        lock (_sceneLock)
        {
            scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
        }

        _terrainEditor.StartAsyncHydraulicErosion(
            scene,
            onlySelected,
            progress => EmitEvent("landscape.erosionProgress", new { progress }),
            (ok, error) =>
            {
                lock (_sceneLock)
                {
                    if (ok)
                    {
                        SyncRenderablesLocked();
                        MarkDirtyLocked();
                    }
                    var dto = _terrainEditor.BuildStateDto(CurrentSceneLocked, GetCurrentViewProj());
                    EmitEvent("landscape.stateUpdated", dto);
                    EmitEvent("landscape.erosionCompleted", new { ok, error });
                }
            });

        return new { started = true };
    }

    private object CancelLandscapeErosion()
    {
        _terrainEditor.CancelErosion();
        return GetLandscapeState();
    }

    private object LandscapeSelectionAction(JsonElement? payload)
    {
        var action = GetStringProp(payload, "action", "clear");
        float delta = GetFloatProp(payload, "deltaMeters", 10f);
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            var terrain = _terrainEditor.ResolveActiveTerrain(scene, _activeProject?.ProjectDirectory)
                ?? throw new InvalidOperationException("Nenhum terreno ativo.");
            var hist = _terrainEditor.GetOrCreateHistory(terrain.EntityId);

            switch (action.ToLowerInvariant())
            {
                case "invert":
                    _terrainEditor.SculptSystem.InvertSelection(terrain);
                    break;
                case "clear":
                    _terrainEditor.SculptSystem.ClearSelection(terrain);
                    break;
                case "copy":
                    _terrainEditor.SculptSystem.CopySelectedPatch(terrain);
                    break;
                case "paste":
                {
                    var target = _terrainEditor.HasHit ? _terrainEditor.HitWorldPos : Vector3.Zero;
                    _terrainEditor.SculptSystem.PasteSelectedPatch(terrain, target, hist);
                    _terrainEditor.NotifyHeightmapEdited();
                    break;
                }
                case "raise":
                    _terrainEditor.SculptSystem.ModifySelectedHeights(terrain, MathF.Abs(delta), hist);
                    _terrainEditor.NotifyHeightmapEdited();
                    break;
                case "lower":
                    _terrainEditor.SculptSystem.ModifySelectedHeights(terrain, -MathF.Abs(delta), hist);
                    _terrainEditor.NotifyHeightmapEdited();
                    break;
                case "restore":
                    _terrainEditor.SculptSystem.RestoreSelectedOrAll(terrain, TerrainRestoreMode.Original, 0f, onlySelected: true, hist);
                    _terrainEditor.NotifyHeightmapEdited();
                    break;
            }

            SyncRenderablesLocked();
            MarkDirtyLocked();
            var dto = _terrainEditor.BuildStateDto(scene, GetCurrentViewProj());
            EmitEvent("landscape.stateUpdated", dto);
            return dto;
        }
    }

    private object ImportLandscapeHeightmap(JsonElement? payload)
    {
        var path = GetOptionalStringProp(payload, "path");
        float minH = GetFloatProp(payload, "minHeightMeters", -100f);
        float maxH = GetFloatProp(payload, "maxHeightMeters", 400f);
        if (string.IsNullOrWhiteSpace(path))
        {
            path = _host.PickFile("Heightmaps (*.png;*.raw;*.r16)|*.png;*.raw;*.r16", "Importar Heightmap 16-bit");
        }
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return GetLandscapeState();

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            var terrain = _terrainEditor.ResolveActiveTerrain(scene, _activeProject?.ProjectDirectory)
                ?? throw new InvalidOperationException("Nenhum terreno ativo.");
            var hist = _terrainEditor.GetOrCreateHistory(terrain.EntityId);
            hist.BeginOperation("Importar Heightmap");
            var hm = terrain.Heightmap;
            for (int z = 0; z < hm.Resolution; z++)
                for (int x = 0; x < hm.Resolution; x++)
                    hist.RecordSampleBeforeWrite(hm, x, z);

            if (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                hm.ImportPng(path, minH, maxH);
            else
                hm.ImportRaw16(path, minH, maxH);

            terrain.MarkAllDirty();
            hist.CommitOperation(terrain);
            _terrainEditor.NotifyHeightmapEdited();
            SyncRenderablesLocked();
            MarkDirtyLocked();
            var dto = _terrainEditor.BuildStateDto(scene, GetCurrentViewProj());
            EmitEvent("landscape.stateUpdated", dto);
            return dto;
        }
    }

    private object ExportLandscapeHeightmap(JsonElement? payload)
    {
        var format = GetStringProp(payload, "format", "png");
        var path = GetOptionalStringProp(payload, "path");
        if (string.IsNullOrWhiteSpace(path))
        {
            string filter = format.Equals("raw", StringComparison.OrdinalIgnoreCase)
                ? "RAW 16-bit (*.raw;*.r16)|*.raw;*.r16"
                : "PNG 16-bit (*.png)|*.png";
            string defName = format.Equals("raw", StringComparison.OrdinalIgnoreCase) ? "heightmap_16bit.raw" : "heightmap_16bit.png";
            path = _host.SaveFile(filter, "Exportar Heightmap 16-bit", defName);
        }
        if (string.IsNullOrWhiteSpace(path)) return new { exported = false };

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena aberta.");
            var terrain = _terrainEditor.ResolveActiveTerrain(scene, _activeProject?.ProjectDirectory)
                ?? throw new InvalidOperationException("Nenhum terreno ativo.");
            if (path.EndsWith(".raw", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".r16", StringComparison.OrdinalIgnoreCase))
                terrain.Heightmap.ExportRaw16(path, terrain.Heightmap.MinHeightMeters, terrain.Heightmap.MaxHeightMeters);
            else
                terrain.Heightmap.ExportPng16(path, terrain.Heightmap.MinHeightMeters, terrain.Heightmap.MaxHeightMeters);
            return new { exported = true, path };
        }
    }

    private void EmitEvent(string eventName, object data) => OnEvent?.Invoke(new BridgeEventMessage { Event = eventName, Data = data });

    private static BridgeResponseMessage ErrorResponse(string id, string type, string error) => new() { Id = id, Type = type, Ok = false, Error = error };

    private static string GetStringProp(JsonElement? payload, string name, string fallback = "")
    {
        if (payload.HasValue && payload.Value.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String)
            return prop.GetString() ?? fallback;
        return fallback;
    }

    private static string? GetOptionalStringProp(JsonElement? payload, string name)
    {
        if (payload.HasValue && payload.Value.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String)
            return prop.GetString();
        return null;
    }

    private static double GetDoubleProp(JsonElement? payload, string name, double fallback = 0)
    {
        if (payload.HasValue && payload.Value.TryGetProperty(name, out var prop) && prop.TryGetDouble(out var v)) return v;
        return fallback;
    }

    private static float GetFloatProp(JsonElement? payload, string name, float fallback = 0)
    {
        if (payload.HasValue && payload.Value.TryGetProperty(name, out var prop) && prop.TryGetSingle(out var v)) return v;
        return fallback;
    }

    private static int GetIntProp(JsonElement? payload, string name, int fallback = 0)
    {
        if (payload.HasValue && payload.Value.TryGetProperty(name, out var prop) && prop.TryGetInt32(out var v)) return v;
        return fallback;
    }

    private static bool GetBoolProp(JsonElement? payload, string name, bool fallback = false)
    {
        if (payload.HasValue && payload.Value.TryGetProperty(name, out var prop) && (prop.ValueKind == JsonValueKind.True || prop.ValueKind == JsonValueKind.False))
            return prop.GetBoolean();
        return fallback;
    }

    private static bool TryReadVector3(JsonElement obj, string propName, out Vector3 vec)
    {
        vec = Vector3.Zero;
        if (!obj.TryGetProperty(propName, out var el) || el.ValueKind != JsonValueKind.Object) return false;
        float x = el.TryGetProperty("x", out var px) && px.TryGetSingle(out var vx) ? vx : 0f;
        float y = el.TryGetProperty("y", out var py) && py.TryGetSingle(out var vy) ? vy : 0f;
        float z = el.TryGetProperty("z", out var pz) && pz.TryGetSingle(out var vz) ? vz : 0f;
        vec = new Vector3(x, y, z);
        return true;
    }

    private string GetActiveOrValidationProjectDir()
    {
        var dir = _activeProject?.ProjectDirectory
            ?? Path.Combine(_assetStore.CacheDirectory, "ValidationProject");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private object GetAssetStoreCatalog()
    {
        return new { entries = _assetStore.GetCatalog(GetActiveOrValidationProjectDir()) };
    }

    private static string PayloadString(JsonElement payload, string name, string fallback)
        => payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String
            ? el.GetString() ?? fallback : fallback;

    private object GetAssetStoreDetails(JsonElement payload)
    {
        var assetId = PayloadString(payload, "assetId", "");
        return (object?)_assetStore.GetAssetDetails(assetId, GetActiveOrValidationProjectDir())
            ?? throw new InvalidOperationException("Recurso não encontrado na Loja de Assets.");
    }

    private object ToggleAssetStoreFavorite(JsonElement payload)
    {
        var assetId = PayloadString(payload, "assetId", "");
        return new { assetId, isFavorite = _assetStore.ToggleFavorite(assetId) };
    }

    private async Task<object> InstallAssetStoreItemAsync(JsonElement payload)
    {
        var targetProjectDir = _activeProject?.ProjectDirectory
            ?? Path.Combine(_assetStore.CacheDirectory, "ValidationProject");
        Directory.CreateDirectory(targetProjectDir);

        var assetId = PayloadString(payload, "assetId", AssetStoreService.Ground079sId);
        var res = PayloadString(payload, "resolution", "2K");
        bool applyToTerrain = payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("applyToTerrain", out var apEl) && apEl.ValueKind == JsonValueKind.True;

        // Asset installation can decode and resize several large 4K maps. Keep that
        // CPU and disk work off the UI/WebView thread so the bridge can remain responsive.
        var progress = await Task.Run(() => _assetStore.InstallToProjectAsync(
            assetId, targetProjectDir, res, _ => { }, CancellationToken.None)).ConfigureAwait(false);
        if (!progress.Completed || progress.InstalledDirectory is null)
            return new { success = false, message = progress.Error ?? "Falha ao instalar recurso." };

        bool brush=payload.TryGetProperty("paintWithBrush",out var brushFlag)&&brushFlag.ValueKind==JsonValueKind.True;
        if(assetId=="model.hercilio")return new {success=true,message="Ponte instalada em Models / Hercilio."};
        if ((applyToTerrain||brush)&&assetId.StartsWith("flora."))return new {success=false,message="Use a ferramenta Folhagem."};
        if (applyToTerrain||brush)
        {
            lock (_sceneLock)
            {
                var scene = _activeProject?.Scene ?? _validationScene;
                var terrain = scene is null ? null : _terrainEditor.ResolveActiveTerrain(scene, targetProjectDir);
                if (terrain is not null)
                {
                    var entry = _assetStore.GetAssetDetails(assetId, targetProjectDir);
                    var layerId = _terrainEditor.AddMaterialLayer(terrain, targetProjectDir, assetId, entry?.Name ?? "Material", progress.InstalledDirectory);
                    var mask = _terrainEditor.GetOrCreatePaintMask(terrain, targetProjectDir);
                    var layer = mask.Layers.FirstOrDefault(l => l.Id == layerId);
                    if (layer is not null && !string.IsNullOrWhiteSpace(entry?.ThumbnailDataUrl))
                        layer.ThumbnailDataUrl = entry.ThumbnailDataUrl;
                    if(brush){
                        FloraKey(true);
                        _terrainEditor.SetMode(LandscapeEditorMode.Paint,scene,targetProjectDir);
                        _terrainEditor.SetPaintTool(TerrainPaintTool.Paint);
                        scene!.SelectedEntityId=terrain.EntityId;
                    }else _terrainEditor.FillActiveLayer(terrain, targetProjectDir);
                    SyncRenderablesLocked();
                    if (_activeProject is not null) MarkDirtyLocked();
                    if(brush)return new {success=true,terrainId=terrain.EntityId};
                }else return new {success=false,message="Material instalado. Crie ou selecione um terreno para pintar."};
            }
        }
        return new { success = true, installedDirectory = progress.InstalledDirectory, resolution = res };
    }

    private object UninstallAssetStoreItem(JsonElement payload)
    {
        return new { success = _assetStore.UninstallFromProject(PayloadString(payload, "assetId", ""), GetActiveOrValidationProjectDir()) };
    }

    private TerrainData? ActivePaintTerrain()
    {
        var scene = _activeProject?.Scene ?? _validationScene;
        return scene is null ? null : _terrainEditor.ResolveActiveTerrain(scene, GetActiveOrValidationProjectDir());
    }

    private static string? GetInstalledMaterialResolution(string? materialDirectory)
    {
        if (string.IsNullOrWhiteSpace(materialDirectory) || !Directory.Exists(materialDirectory)) return null;
        try
        {
            string? path = Directory.EnumerateFiles(materialDirectory, "*.material.json", SearchOption.TopDirectoryOnly).FirstOrDefault();
            if (path is null) return null;
            var doc = JsonSerializer.Deserialize<PbrMaterialAssetDocument>(File.ReadAllText(path), EngineJsonOptions.Default);
            return string.IsNullOrWhiteSpace(doc?.Resolution) ? null : doc.Resolution;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private object GetPaintState()
    {
        var projectDir = GetActiveOrValidationProjectDir();
        var terrain = ActivePaintTerrain();
        var hist = terrain is null ? null : _terrainEditor.GetOrCreatePaintHistory(terrain.EntityId);
        var catalog = _assetStore.GetCatalog(projectDir, includeVegetation:false);
        var thumbMap = catalog.Where(c=>c.Type!="Vegetation").ToDictionary(c => c.Id, c => c.ThumbnailDataUrl, StringComparer.OrdinalIgnoreCase);

        var rawLayers = _terrainEditor.GetPaintLayers(terrain, projectDir);
        var materialDiagnostics = _renderer.GetTerrainMaterialDiagnostics();
        var layers = rawLayers.Select((l, index) => new
        {
            l.Id,
            l.Name,
            l.AssetId,
            l.MaterialPath,
            thumbnailDataUrl = !string.IsNullOrWhiteSpace(l.ThumbnailDataUrl)
                ? l.ThumbnailDataUrl
                : (thumbMap.TryGetValue(l.AssetId, out var td) ? td : null),
            l.Visible,
            l.Locked,
            l.Intensity,
            l.HeightBlendContrast,
            l.CategoryKey,
            resolutionLabel = GetInstalledMaterialResolution(l.MaterialPath) ?? l.ResolutionLabel,
            gpuResolution = index >= 2 && materialDiagnostics.SecondaryAlbedoWidths is { } widths &&
                index - 2 < widths.Length && widths[index - 2] > 0
                ? $"{widths[index - 2]}×{materialDiagnostics.SecondaryAlbedoHeights![index - 2]}"
                : null,
            l.PhysicalScaleMeters,
            l.NormalStrength,
            l.RoughnessScale,
            l.HeightInfluence,
            l.AutoDistribution,
            l.SlopeMinDegrees,
            l.SlopeMaxDegrees,
            l.AltitudeMinMeters,
            l.AltitudeMaxMeters,
            l.CurvatureInfluence,
            l.RegionalVariationStrength,
            l.AntiTilingEnabled,
            l.AntiTilingQuality,
            l.TriplanarEnabled,
            l.PreserveUvDirection,
            l.BlendPriority
        }).ToList();

        var installedMaterials = catalog
            .Where(c => c.IsInstalledInActiveProject && c.Type!="Vegetation")
            .Select(c => new
            {
                id = c.Id,
                name = c.Name,
                resolution = c.Resolution,
                thumbnailDataUrl = c.ThumbnailDataUrl
            })
            .ToList();

        return new
        {
            tool = _terrainEditor.ActivePaintTool.ToString(),
            settings = _terrainEditor.PaintSettings,
            brush = new
            {
                radiusMeters = _terrainEditor.Brush.RadiusMeters,
                strength = _terrainEditor.Brush.Strength,
                falloff = _terrainEditor.Brush.Falloff
            },
            layers,
            installedMaterials,
            tuning = _terrainEditor.Layer1Tuning,
            materialOriginalMode = _terrainEditor.MaterialOriginalMode,
            diagnostics = materialDiagnostics,
            vramDiagnostics = _renderer.GetTerrainVramDiagnostics(),
            customPresets = _customMaterialPresets.Keys.OrderBy(k => k).ToList(),
            autoLandscape = terrain is null ? new TerrainAutoLandscapeSettings() : _terrainEditor.GetOrCreatePaintMask(terrain, projectDir).AutoLandscape,
            canUndo = hist?.CanUndo ?? false,
            canRedo = hist?.CanRedo ?? false
        };
    }

    private object SetMaterialOriginalModeCmd(JsonElement payload)
    {
        lock (_sceneLock)
        {
            _terrainEditor.SetMaterialOriginalMode(GetBoolProp(payload, "enabled", false));
            SyncRenderablesLocked();
        }
        return GetPaintState();
    }

    private object ApplyAutoLandscapeCmd(JsonElement payload)
    {
        lock (_sceneLock)
        {
            var scene = _activeProject?.Scene ?? _validationScene;
            var terrain = scene is null ? null : _terrainEditor.ResolveActiveTerrain(scene, GetActiveOrValidationProjectDir());
            if (terrain is null) return GetPaintState();

            string projectDir = GetActiveOrValidationProjectDir();
            var settings = _terrainEditor.GetOrCreatePaintMask(terrain, projectDir).AutoLandscape;
            if (Enum.TryParse<TerrainAutoLandscapePreset>(PayloadString(payload, "preset", settings.Preset.ToString()), true, out var preset))
                settings.Preset = preset;
            if (payload.ValueKind == JsonValueKind.Object)
            {
                settings.Enabled = GetBoolProp(payload, "enabled", true);
                settings.Seed = GetIntProp(payload, "seed", settings.Seed);
                settings.NoiseStrength = Math.Clamp(GetFloatProp(payload, "noiseStrength", settings.NoiseStrength), 0f, 1f);
                settings.NoiseScale = Math.Clamp(GetFloatProp(payload, "noiseScale", settings.NoiseScale), 0.0001f, 1f);
                settings.TransitionWidthDegrees = Math.Clamp(GetFloatProp(payload, "transitionWidthDegrees", settings.TransitionWidthDegrees), 1f, 30f);
                settings.CurvatureStrength = Math.Clamp(GetFloatProp(payload, "curvatureStrength", settings.CurvatureStrength), 0f, 1f);
            }

            var mask = _terrainEditor.GetOrCreatePaintMask(terrain, projectDir);
            foreach (var material in settings.Enabled ? AssetStoreService.LocalLandscapeMaterials : Array.Empty<(string Id, string Slug, string Name, string Category, string CategoryKey, string Description, string ZipPath, string[] Tags)>())
            {
                string id = material.Id.Replace("material.", "", StringComparison.OrdinalIgnoreCase);
                int existingIndex = mask.IndexOfLayer(id);
                if (existingIndex >= 0)
                {
                    mask.Layers[existingIndex].CategoryKey = material.CategoryKey;
                    continue;
                }

                var entry = _assetStore.GetAssetDetails(material.Id, projectDir);
                if (entry is null)
                    return new { error = $"O material {material.Name} não está disponível na Asset Store.", state = GetPaintState() };

                var installed = Task.Run(async () => await _assetStore.InstallToProjectAsync(
                    material.Id, projectDir, "2K", _ => { }, CancellationToken.None).ConfigureAwait(false)).GetAwaiter().GetResult();
                if (!installed.Completed || installed.InstalledDirectory is null)
                    return new { error = installed.Error ?? $"Não foi possível instalar {material.Name}.", state = GetPaintState() };

                string layerId = _terrainEditor.AddMaterialLayer(terrain, projectDir, material.Id, entry.Name, installed.InstalledDirectory, material.CategoryKey);
                var addedLayer = mask.Layers.FirstOrDefault(layer => layer.Id == layerId);
                if (addedLayer is not null) addedLayer.ThumbnailDataUrl = entry.ThumbnailDataUrl;
            }

            if (settings.Enabled) TerrainMaterialDistribution.ApplyPresetDistribution(mask, settings.Preset, settings.NoiseStrength, settings.CurvatureStrength, settings.Seed);
            else foreach (var layer in mask.Layers.Skip(2)) layer.AutoDistribution = false;
            // The native HLSL distribution evaluates geometric normals, height and curvature in
            // world space per fragment; manual weight maps remain untouched and retain priority.
            TerrainPaintMask.SaveAutoLandscapeSidecar(Path.Combine(projectDir, "WeightMaps", $"{terrain.EntityId}.weights"), settings);
            TerrainPaintMask.SaveStackSidecar(Path.Combine(projectDir, "WeightMaps", $"{terrain.EntityId}.weights"), mask.ExportLayerStack());
            _terrainEditor.MarkPaintWeightsDirty();
            SyncRenderablesLocked();
            if (_activeProject is not null) MarkDirtyLocked();
        }
        return GetPaintState();
    }

    private object SetPaintToolCmd(JsonElement payload)
    {
        if (Enum.TryParse<TerrainPaintTool>(PayloadString(payload, "tool", "Paint"), true, out var tool))
            _terrainEditor.SetPaintTool(tool);
        return GetPaintState();
    }

    private object UpdatePaintBrushCmd(JsonElement payload)
    {
        var s = _terrainEditor.PaintSettings;
        var b = _terrainEditor.Brush;
        if (payload.ValueKind == JsonValueKind.Object)
        {
            if (payload.TryGetProperty("radiusMeters", out var rEl)) b.RadiusMeters = Math.Clamp(rEl.GetSingle(), 0.5f, 300f);
            if (payload.TryGetProperty("strength", out var stEl)) b.Strength = Math.Clamp(stEl.GetSingle(), 0.01f, 2f);
            if (payload.TryGetProperty("falloff", out var fEl)) b.Falloff = Math.Clamp(fEl.GetSingle(), 0f, 1f);
            if (payload.TryGetProperty("opacity", out var opEl)) s.Opacity = opEl.GetSingle();
            if (payload.TryGetProperty("minSlopeDegrees", out var mnSl)) s.MinSlopeDegrees = mnSl.GetSingle();
            if (payload.TryGetProperty("maxSlopeDegrees", out var mxSl)) s.MaxSlopeDegrees = mxSl.GetSingle();
            if (payload.TryGetProperty("minAltitudeMeters", out var mnAl)) s.MinAltitudeMeters = mnAl.GetSingle();
            if (payload.TryGetProperty("maxAltitudeMeters", out var mxAl)) s.MaxAltitudeMeters = mxAl.GetSingle();
            if (payload.TryGetProperty("proceduralNoiseScale", out var ns)) s.ProceduralNoiseScale = ns.GetSingle();
            if (payload.TryGetProperty("proceduralSeed", out var sd)) s.ProceduralSeed = sd.GetInt32();
        }
        return GetPaintState();
    }

    private object AddPaintLayerCmd(JsonElement payload)
    {
        var projectDir = GetActiveOrValidationProjectDir();
        var terrain = ActivePaintTerrain();
        if (terrain is null) return GetPaintState();
        var assetId = PayloadString(payload, "assetId", AssetStoreService.Ground079sId);
        var res = PayloadString(payload, "resolution", "2K");
        var entry = _assetStore.GetAssetDetails(assetId, projectDir);
        string? dir = null;
        if (entry?.InstalledProjectPath is { Length: > 0 } installedRelativePath)
        {
            var existingDir = Path.Combine(projectDir, installedRelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (Directory.Exists(Path.Combine(existingDir, "Textures"))) dir = existingDir;
        }
        if (dir is null)
        {
            var progress = Task.Run(async () =>
                await _assetStore.InstallToProjectAsync(assetId, projectDir, res, _ => { }, CancellationToken.None).ConfigureAwait(false))
                .GetAwaiter().GetResult();
            dir = progress.Completed ? progress.InstalledDirectory : null;
        }
        if (dir is not null)
        {
            lock (_sceneLock)
            {
                var layerId = _terrainEditor.AddMaterialLayer(terrain, projectDir, assetId, entry?.Name ?? "Material", dir);
                var mask = _terrainEditor.GetOrCreatePaintMask(terrain, projectDir);
                var layer = mask.Layers.FirstOrDefault(l => l.Id == layerId);
                if (layer is not null && !string.IsNullOrWhiteSpace(entry?.ThumbnailDataUrl))
                    layer.ThumbnailDataUrl = entry.ThumbnailDataUrl;
                _terrainEditor.SetPaintTool(TerrainPaintTool.Paint);
                MarkDirtyLocked();
                SyncRenderablesLocked();
            }
        }
        return GetPaintState();
    }

    private object RemovePaintLayerCmd(JsonElement payload)
    {
        lock (_sceneLock)
        {
            var terrain = ActivePaintTerrain();
            if (terrain is not null)
            {
                _terrainEditor.RemoveMaterialLayer(terrain, GetActiveOrValidationProjectDir(), PayloadString(payload, "layerId", ""));
                SyncRenderablesLocked();
            }
        }
        return GetPaintState();
    }

    private object MovePaintLayerCmd(JsonElement payload)
    {
        lock (_sceneLock)
        {
            var terrain = ActivePaintTerrain();
            if (terrain is not null)
            {
                int delta = payload.TryGetProperty("delta", out var dEl) ? dEl.GetInt32() : 0;
                _terrainEditor.MoveMaterialLayer(terrain, GetActiveOrValidationProjectDir(), PayloadString(payload, "layerId", ""), delta);
                SyncRenderablesLocked();
            }
        }
        return GetPaintState();
    }

    private object UpdatePaintLayerCmd(JsonElement payload)
    {
        lock (_sceneLock)
        {
            var terrain = ActivePaintTerrain();
            if (terrain is not null)
            {
                string layerId = PayloadString(payload, "layerId", "");
                _terrainEditor.UpdateMaterialLayer(terrain, GetActiveOrValidationProjectDir(), layerId, layer =>
                {
                    if (payload.TryGetProperty("physicalScaleMeters", out var v)) layer.PhysicalScaleMeters = Math.Clamp(v.GetSingle(), 0.25f, 64f);
                    if (payload.TryGetProperty("normalStrength", out v)) layer.NormalStrength = Math.Clamp(v.GetSingle(), 0f, 3f);
                    if (payload.TryGetProperty("roughnessScale", out v)) layer.RoughnessScale = Math.Clamp(v.GetSingle(), 0.1f, 3f);
                    if (payload.TryGetProperty("heightInfluence", out v)) layer.HeightInfluence = Math.Clamp(v.GetSingle(), 0f, 2f);
                    if (payload.TryGetProperty("heightBlendContrast", out v)) layer.HeightBlendContrast = Math.Clamp(v.GetSingle(), 0f, 1.5f);
                    if (payload.TryGetProperty("intensity", out v)) layer.Intensity = Math.Clamp(v.GetSingle(), 0f, 2f);
                    if (payload.TryGetProperty("autoDistribution", out v)) layer.AutoDistribution = v.GetBoolean();
                    if (payload.TryGetProperty("slopeMinDegrees", out v)) layer.SlopeMinDegrees = Math.Clamp(v.GetSingle(), 0f, 90f);
                    if (payload.TryGetProperty("slopeMaxDegrees", out v)) layer.SlopeMaxDegrees = Math.Clamp(v.GetSingle(), 0f, 90f);
                    if (payload.TryGetProperty("altitudeMinMeters", out v)) layer.AltitudeMinMeters = v.GetSingle();
                    if (payload.TryGetProperty("altitudeMaxMeters", out v)) layer.AltitudeMaxMeters = v.GetSingle();
                    if (payload.TryGetProperty("curvatureInfluence", out v)) layer.CurvatureInfluence = Math.Clamp(v.GetSingle(), -1f, 1f);
                    if (payload.TryGetProperty("antiTilingEnabled", out v)) layer.AntiTilingEnabled = v.GetBoolean();
                    if (payload.TryGetProperty("antiTilingQuality", out v)) layer.AntiTilingQuality = Math.Clamp(v.GetInt32(), 0, 3);
                    if (payload.TryGetProperty("triplanarEnabled", out v)) layer.TriplanarEnabled = v.GetBoolean();
                    if (payload.TryGetProperty("visible", out v)) layer.Visible = v.GetBoolean();
                });
                SyncRenderablesLocked();
                if (_activeProject is not null) MarkDirtyLocked();
            }
        }
        return GetPaintState();
    }

    private object ResetPaintLayerDefaultsCmd()
    {
        lock (_sceneLock)
        {
            var terrain = ActivePaintTerrain();
            if (terrain is not null)
            {
                _terrainEditor.ResetLayerStackDefaults(terrain, GetActiveOrValidationProjectDir());
                SyncRenderablesLocked();
                if (_activeProject is not null) MarkDirtyLocked();
            }
        }
        return GetPaintState();
    }

    private object SetPaintDebugMaskCmd(JsonElement payload)
    {
        lock (_sceneLock)
        {
            var scene = _activeProject?.Scene ?? _validationScene;
            if (scene is not null)
            {
                int slotIndex = payload.TryGetProperty("slotIndex", out var sEl) ? sEl.GetInt32() : -1;
                scene.Environment.DebugView = slotIndex switch
                {
                    0 => DebugViewMode.MaterialLayer0Weight,
                    1 => DebugViewMode.MaterialLayer1Weight,
                    2 => DebugViewMode.MaterialLayer2Weight,
                    3 => DebugViewMode.MaterialLayer3Weight,
                    4 => DebugViewMode.MaterialLayer4Weight,
                    _ => DebugViewMode.Lit
                };
                SyncRendererSettingsLocked(scene, _activeProject?.EditorLayout ?? new EditorLayoutSettings());
            }
        }
        return GetPaintState();
    }

    private object SelectPaintLayerCmd(JsonElement payload)
    {
        lock (_sceneLock)
        {
            _terrainEditor.PaintSettings.ActiveLayerId = PayloadString(payload, "layerId", "default");
            SyncRenderablesLocked();
        }
        return GetPaintState();
    }

    private object FillPaintLayerCmd()
    {
        lock (_sceneLock)
        {
            var terrain = ActivePaintTerrain();
            if (terrain is not null)
            {
                _terrainEditor.FillActiveLayer(terrain, GetActiveOrValidationProjectDir());
                SyncRenderablesLocked();
                if (_activeProject is not null) MarkDirtyLocked();
            }
        }
        return GetPaintState();
    }

    private object UndoPaintCmd()
    {
        lock (_sceneLock)
        {
            var terrain = ActivePaintTerrain();
            if (terrain is not null && _terrainEditor.UndoPaint(terrain, GetActiveOrValidationProjectDir()))
            {
                SyncRenderablesLocked();
                if (_activeProject is not null) MarkDirtyLocked();
            }
        }
        return GetPaintState();
    }

    private object RedoPaintCmd()
    {
        lock (_sceneLock)
        {
            var terrain = ActivePaintTerrain();
            if (terrain is not null && _terrainEditor.RedoPaint(terrain, GetActiveOrValidationProjectDir()))
            {
                SyncRenderablesLocked();
                if (_activeProject is not null) MarkDirtyLocked();
            }
        }
        return GetPaintState();
    }

    private object UpdateMaterialTuningCmd(JsonElement payload)
    {
        lock (_sceneLock)
        {
            var t = JsonSerializer.Deserialize<PbrMaterialTuning>(payload.GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new PbrMaterialTuning();
            _terrainEditor.ApplyMaterialTuning(t);
            SyncRenderablesLocked();
            if (_activeProject is not null) MarkDirtyLocked();
        }
        return GetPaintState();
    }

    private object ApplyAntiTilingPresetCmd(JsonElement payload)
    {
        lock (_sceneLock)
        {
            var preset = PayloadString(payload, "preset", "Equilibrado");
            var t = _terrainEditor.Layer1Tuning;
            t.AntiTilingPreset = preset;
            switch (preset)
            {
                case "Desligado":
                    t.AntiTilingEnabled = false; t.StochasticBlend = 0f; t.MacroVariationEnabled = false; t.MicroVariationEnabled = false;
                    break;
                case "Leve":
                    t.AntiTilingEnabled = true; t.StochasticBlend = 0.45f; t.MacroVariationEnabled = true; t.MacroVariationStrength = 0.25f; t.MicroVariationEnabled = true; t.MicroVariationStrength = 0.15f;
                    break;
                case "Máximo":
                    t.AntiTilingEnabled = true; t.StochasticBlend = 1.0f; t.MacroVariationEnabled = true; t.MacroVariationStrength = 0.65f; t.MicroVariationEnabled = true; t.MicroVariationStrength = 0.40f; t.TriplanarEnabled = true;
                    break;
                default: // Equilibrado (GTX 1650)
                    t.AntiTilingEnabled = true; t.StochasticBlend = 0.75f; t.MacroVariationEnabled = true; t.MacroVariationStrength = 0.40f; t.MicroVariationEnabled = true; t.MicroVariationStrength = 0.25f;
                    break;
            }
            _terrainEditor.ApplyMaterialTuning(t);
            SyncRenderablesLocked();
        }
        return GetPaintState();
    }

    private object ApplyQualityPresetCmd(JsonElement payload)
    {
        var preset = PayloadString(payload, "preset", "GTX 1650 Otimizado");
        lock (_sceneLock)
        {
            var t = TerrainEditorController.BuildPresetTuning(preset);
            _terrainEditor.ApplyMaterialTuning(t);
            SyncRenderablesLocked();
            if (_activeProject is not null) MarkDirtyLocked();
        }
        return GetPaintState();
    }

    private object ResetMaterialDefaultsCmd()
    {
        lock (_sceneLock)
        {
            var t = TerrainEditorController.BuildPresetTuning("GTX 1650 Optimized");
            _terrainEditor.ApplyMaterialTuning(t);
            SyncRenderablesLocked();
            if (_activeProject is not null) MarkDirtyLocked();
        }
        return GetPaintState();
    }

    private object SaveCustomMaterialPresetCmd(JsonElement payload)
    {
        var name = PayloadString(payload, "name", "").Trim();
        if (!string.IsNullOrWhiteSpace(name))
        {
            var json = JsonSerializer.Serialize(_terrainEditor.Layer1Tuning);
            var copy = JsonSerializer.Deserialize<PbrMaterialTuning>(json) ?? new PbrMaterialTuning();
            copy.QualityPreset = name;
            _customMaterialPresets[name] = copy;
        }
        return GetPaintState();
    }

    private object ApplyCustomMaterialPresetCmd(JsonElement payload)
    {
        var name = PayloadString(payload, "name", "").Trim();
        if (_customMaterialPresets.TryGetValue(name, out var found))
        {
            lock (_sceneLock)
            {
                var json = JsonSerializer.Serialize(found);
                var copy = JsonSerializer.Deserialize<PbrMaterialTuning>(json) ?? new PbrMaterialTuning();
                _terrainEditor.ApplyMaterialTuning(copy);
                SyncRenderablesLocked();
            }
        }
        return GetPaintState();
    }

    private object AssignAssetMaterialToEntityCmd(JsonElement payload)
    {
        string entityId = GetStringProp(payload, "entityId", "");
        string materialDir = GetStringProp(payload, "materialDirectory", "");
        string materialId = GetStringProp(payload, "materialId", "");
        int submeshIdx = payload.TryGetProperty("submeshIndex", out var sProp) && sProp.ValueKind == JsonValueKind.Number
            ? sProp.GetInt32()
            : -1;
        float uvScale = payload.TryGetProperty("uvScale", out var uProp) && uProp.ValueKind == JsonValueKind.Number
            ? uProp.GetSingle()
            : 1.0f;

        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked ?? throw new InvalidOperationException("Nenhuma cena ativa.");
            var entity = scene.Entities.FirstOrDefault(e => e.Id == entityId)
                ?? throw new InvalidOperationException($"Entidade '{entityId}' não encontrada.");
            if (entity.Kind != EntityKind.Primitive || entity.Primitive is null)
                throw new InvalidOperationException("Atribuição de material suportada apenas em objetos 3D.");

            var texSet = PbrMaterialProcessing.ResolveObjectTextureSet(materialDir, materialId)
                ?? throw new InvalidOperationException($"Mapas PBR não encontrados em '{materialDir}'.");

            var targetMat = submeshIdx >= 0
                ? ((entity.Primitive.SubmeshOverrides ??= new Dictionary<int, PbrMaterialData>()).TryGetValue(submeshIdx, out var existingSub)
                    ? existingSub
                    : (entity.Primitive.SubmeshOverrides[submeshIdx] = new PbrMaterialData()))
                : entity.Primitive.Material;

            targetMat.IsCheckerboard = false;
            targetMat.BaseColorHex = "#FFFFFF";
            targetMat.Roughness = 1.0f;
            targetMat.AssetMaterialId = texSet.MaterialId;
            targetMat.AssetMaterialDirectory = materialDir;
            targetMat.NormalIsOpenGL = texSet.NormalIsOpenGL;
            targetMat.UvScale = Math.Max(uvScale, 0.01f);

            SyncRenderablesLocked();
            MarkDirtyLocked();
            return new { ok = true, entityId, submeshIdx, materialId = texSet.MaterialId };
        }
    }

    public object OpenMaterialValidationScene()
    {
        var res = OpenValidationScene();
        lock (_sceneLock)
        {
            var scene = CurrentSceneLocked;
            if (scene is not null)
            {
                // Exclusive material validation scene: remove Cornell Box / pillars / spheres so no objects obstruct the terrain
                scene.Name = "Cena Exclusiva — Validação de Materiais PBR";
                scene.Entities.RemoveAll(e => e.Kind is EntityKind.Primitive or EntityKind.FogVolume);
                // Controlled light transport for material inspection: retain the sun and
                // sky model, but remove time-varying fog/clouds and automatic exposure.
                scene.Environment.VolumetricClouds.Enabled = false;
                scene.Environment.VolumetricLighting.Enabled = false;
                scene.Environment.Atmosphere.AerialPerspective = 0f;
                scene.Environment.Sun.ElevationDegrees = 55f;
                scene.Environment.Sun.AzimuthDegrees = 135f;
                scene.Environment.Sun.IntensityLux = 95000f;
                scene.Environment.PostProcessing.ExposureMode = ExposureMode.Manual;
                scene.Environment.PostProcessing.ManualEv100 = 14.2f;
                scene.Environment.PostProcessing.BloomEnabled = false;
            }
            var projectDir = GetActiveOrValidationProjectDir();
            var terrain = scene is null ? null : _terrainEditor.ResolveActiveTerrain(scene, projectDir);
            if (terrain is not null)
            {
                // Clean reference render: the editor grid should not tint the material readback.
                var validationLayout = _activeProject?.EditorLayout ?? new EditorLayoutSettings();
                validationLayout.ShowGrid = false;
                SyncRendererSettingsLocked(scene!, validationLayout);

                // Smooth realistic 2x2 km geology: open sunlit central plain + rolling hills + smooth valleys + mountains (no spiky artifacts)
                var hm = terrain.Heightmap;
                for (int gz = 0; gz < hm.Resolution; gz++)
                {
                    for (int gx = 0; gx < hm.Resolution; gx++)
                    {
                        hm.GridToWorld(gx, gz, out float wx, out float wz);
                        float distFromCenter = MathF.Sqrt(wx * wx + wz * wz);
                        float tFlat = Math.Clamp((distFromCenter - 150f) / 180f, 0f, 1f);
                        float flatBlend = tFlat * tFlat * (3f - 2f * tFlat);
                        float broad = (TerrainNoise.FbmValue(wx * 0.0014f, wz * 0.0014f, 404, 4, 1.9f, 0.48f) * 0.5f + 0.5f) * 95f;
                        float hills = TerrainNoise.FbmValue(wx * 0.0032f, wz * 0.0032f, 707, 3, 2.0f, 0.45f) * 26f;
                        float valley = MathF.Sin(wx * 0.0035f) * MathF.Cos(wz * 0.0035f) * 14f;
                        hm.Heights[gz * hm.Resolution + gx] = flatBlend * (broad + hills + valley);
                    }
                }
                terrain.MarkAllDirty();

                // Install Terra 4K/2K into validation project if available in AssetStore
                var entry = _assetStore.GetAssetDetails(AssetStoreService.Ground079sId, projectDir);
                string? matDir = null;
                if (entry is not null)
                {
                    var candidate = Path.Combine(projectDir, "Assets", "Materials", "Ground", entry.Name);
                    if (File.Exists(Path.Combine(candidate, "Textures", "BaseColor.png")) ||
                        File.Exists(Path.Combine(candidate, "Textures", "BaseColor.jpg")))
                    {
                        Engine.Assets.PbrMaterialProcessing.EnsureInstalledMaterialProcessed(candidate);
                        matDir = candidate;
                    }
                    else
                    {
                        var prog = Task.Run(async () =>
                            await _assetStore.InstallToProjectAsync(AssetStoreService.Ground079sId, projectDir, "4K", _ => { }, CancellationToken.None).ConfigureAwait(false))
                            .GetAwaiter().GetResult();
                        matDir = prog.Completed ? prog.InstalledDirectory : null;
                    }
                }

                if (matDir is not null && entry is not null)
                {
                    var layerId = _terrainEditor.AddMaterialLayer(terrain, projectDir, entry.Id, entry.Name, matDir);
                    var mask = _terrainEditor.GetOrCreatePaintMask(terrain, projectDir);
                    var layer = mask.Layers.FirstOrDefault(l => l.Id == layerId);
                    if (layer is not null && !string.IsNullOrWhiteSpace(entry.ThumbnailDataUrl))
                        layer.ThumbnailDataUrl = entry.ThumbnailDataUrl;
                    _terrainEditor.FillActiveLayer(terrain, projectDir);
                    _terrainEditor.ApplyMaterialTuning(TerrainEditorController.BuildPresetTuning("GTX 1650 Otimizado"));
                }

                SyncRenderablesLocked(forceAllTerrainChunks: true);
                EngineLogger.Info("Scene", "Opened dedicated Material Validation Scene (Terra 4K, terrain-only).");
                if (scene is not null)
                {
                    return new
                    {
                        loaded = true,
                        recoveredFromBackup = false,
                        isValidationScene = true,
                        project = new
                        {
                            id = "material-validation-scene",
                            name = "Cena Exclusiva — Validação de Materiais PBR",
                            directory = string.Empty,
                            projectFilePath = string.Empty,
                            lastModifiedUtc = DateTime.UtcNow
                        },
                        layout = new EditorLayoutSettings(),
                        scene = BuildSceneDto(scene),
                        environment = scene.Environment,
                        landscape = _terrainEditor.BuildStateDto(scene, GetCurrentViewProj())
                    };
                }
            }
        }
        return res;
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true; StopCar();
        _bakeCts?.Cancel();
        _bakeCts?.Dispose();
        _autosaveDebounceTimer.Dispose();
        _periodicAutosaveTimer.Dispose();
        _contentBrowser.Dispose();
    }
}
