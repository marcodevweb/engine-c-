using System.Numerics;

namespace Engine.Graphics;

public sealed class GpuProbeData
{
    public Vector3 Position { get; set; }
    // L2 Spherical Harmonics (9 float3 coefficients = 27 floats)
    public Vector3[] Sh { get; set; } = new Vector3[9];
}

public sealed class GpuLightmapData
{
    public int Width { get; set; }
    public int Height { get; set; }
    // Linear RGB float3 data (Width * Height)
    public Vector3[] Pixels { get; set; } = Array.Empty<Vector3>();
}

public interface IViewportRenderer : IDisposable
{
    string GpuName { get; }
    ulong DedicatedVramMb { get; }
    bool IsInitialized { get; }
    void InitializeForComposition(int width, int height);
    void Resize(int width, int height);
    void UploadOrUpdateMesh(string meshId, MeshData mesh);
    void RemoveMesh(string meshId);
    void ClearMeshes();
    void SetSceneRenderables(IReadOnlyList<SceneRenderable> renderables);
    void SetCamera(Matrix4x4 viewMatrix, Matrix4x4 projectionMatrix, Vector3 cameraPosition);
    void UpdateRenderSettings(RenderSettings settings);
    void UploadBakedProbes(IReadOnlyList<GpuProbeData> probes);
    void UploadLightmapAtlas(GpuLightmapData? lightmap);
    void SetFogVolumes(IReadOnlyList<GpuFogVolumeData> volumes);
    void SetEditorOverlayLines(IReadOnlyList<EditorOverlayLineVertex> lines);
    void UploadTerrainHeightfield(float[]? heightGrid128x128, float minWorldX, float minWorldZ, float widthMeters, float lengthMeters) { }
    void UploadTerrainWeightMap(byte[] rgbaWeights, int size) { }
    void UploadTerrainLayerPbrTextures(string? baseColorPath, string? normalPath, string? roughnessPath, string? aoPath, string? heightPath) { }
    void UploadTerrainLayerPbrTextures(string? baseColorPath, string? normalPath, string? roughnessPath, string? aoPath, string? heightPath,
        string? metallicPath, string? emissivePath, string? clearCoatPath, string? clearCoatRoughnessPath)
        => UploadTerrainLayerPbrTextures(baseColorPath, normalPath, roughnessPath, aoPath, heightPath);
    void UploadTerrainLayerPbrTextures(string? baseColorPath, string? normalPath, string? roughnessPath, string? aoPath, string? heightPath,
        string? metallicPath, string? emissivePath, string? clearCoatPath, string? clearCoatRoughnessPath,
        string? mesoModulationPath, string? regionalModulationPath, string? macroModulationPath, string? mesoNormalPath)
        => UploadTerrainLayerPbrTextures(baseColorPath, normalPath, roughnessPath, aoPath, heightPath,
            metallicPath, emissivePath, clearCoatPath, clearCoatRoughnessPath);
    TerrainMaterialDiagnostics GetTerrainMaterialDiagnostics() => new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 8, 0f);
    void UploadTerrainSecondaryLayerTextures(int slotIndex, ObjectPbrTextureSet? textures) { }
    void UploadTerrainCurvatureMap(byte[] rgbaCurvature, int size) { }
    TerrainVramDiagnostics GetTerrainVramDiagnostics() => new(0, 0, 0, 0, 0, 0, 0);
    RenderTelemetry RenderFrame();
    void RequestThumbnailCapture(string outputPngPath, int targetWidth = 640, int targetHeight = 360, Action<bool, string?>? onCompleted = null);
    void RequestNativeCapture(string outputPngPath, int width, int height, Action<bool, string?>? onCompleted = null)
        => RequestThumbnailCapture(outputPngPath, width, height, onCompleted);
    nint GetSwapChainHandle();
}

public sealed class SceneRenderable
{
    public Vector4[]? Plants {get;init;}
    public required string EntityId { get; init; }
    public required string MeshId { get; init; }
    public Matrix4x4 WorldMatrix { get; init; } = Matrix4x4.Identity;
    public Vector3 BoundsMin { get; init; }
    public Vector3 BoundsMax { get; init; }
    public bool Visible { get; init; } = true;
    public TerrainMaterialParams Material { get; init; } = new();
    public IReadOnlyDictionary<int, TerrainMaterialParams>? SubmeshMaterials { get; init; }
}
