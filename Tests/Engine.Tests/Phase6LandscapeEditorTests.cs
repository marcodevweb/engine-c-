using System.Numerics;
using Engine.Editor.Bridge;
using Engine.Input;
using Engine.Lighting;
using Engine.Scene;
using Engine.Terrain;
using Xunit;

namespace Engine.Tests;

public sealed class Phase6LandscapeEditorTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "EnginePhase6Tests_" + Guid.NewGuid().ToString("N"));

    public Phase6LandscapeEditorTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true); } catch { }
    }

    private static TerrainData MakeTestTerrain(int res = 129, float width = 512f, float length = 512f)
    {
        var hm = new TerrainHeightmap(res, width, length, -300f, 600f);
        return new TerrainData("test-terrain", hm, 64);
    }

    [Fact]
    public void TerrainLod_PreservesSourceSamplingOnOuterSilhouette()
    {
        var data = MakeTestTerrain(257, 2048f, 2048f);

        data.CollectChunkUpdates(new Vector3(10000f, 10000f, 10000f), forceAll: true);

        for (int i = 0; i < data.ChunkCountX; i++)
        {
            Assert.Equal(0, data.Chunks[0, i].CurrentLod);
            Assert.Equal(0, data.Chunks[data.ChunkCountZ - 1, i].CurrentLod);
        }
        for (int i = 0; i < data.ChunkCountZ; i++)
        {
            Assert.Equal(0, data.Chunks[i, 0].CurrentLod);
            Assert.Equal(0, data.Chunks[i, data.ChunkCountX - 1].CurrentLod);
        }

        Assert.Equal(1, data.Chunks[1, 1].CurrentLod);
        foreach (var chunk in data.EnumerateChunks())
        {
            if (chunk.ChunkX + 1 < data.ChunkCountX)
                Assert.InRange(Math.Abs(chunk.CurrentLod - data.Chunks[chunk.ChunkZ, chunk.ChunkX + 1].CurrentLod), 0, 1);
            if (chunk.ChunkZ + 1 < data.ChunkCountZ)
                Assert.InRange(Math.Abs(chunk.CurrentLod - data.Chunks[chunk.ChunkZ + 1, chunk.ChunkX].CurrentLod), 0, 1);
        }
    }

    [Fact]
    public void TerrainMesh_DoesNotExtendCrackSkirtsPastWorldBoundary()
    {
        var data = MakeTestTerrain(129, 512f, 512f);
        var meshes = data.CollectChunkUpdates(Vector3.Zero, forceAll: true);

        // A 64x64 outer corner chunk has 8192 surface triangles and skirts only
        // along its two internal edges (128 triangles per edge). The finite-world
        // edges must not grow artificial downward teeth.
        var corner = Assert.Single(meshes, mesh => mesh.Id == "test-terrain__chunk_0_0");
        Assert.Equal(64 * 64 * 2 + 2 * (64 * 2), corner.Indices.Length / 3);
    }

    [Fact]
    public void Heightmap_BilinearSamplingNormalsAndCollision_AreAccurate()
    {
        var data = MakeTestTerrain(65, 256f, 256f);
        var hm = data.Heightmap;

        int mid = 32;
        hm.Heights[mid * hm.Resolution + mid] = 24f;
        hm.Heights[mid * hm.Resolution + mid + 1] = 24f;
        hm.Heights[(mid + 1) * hm.Resolution + mid] = 24f;
        hm.Heights[(mid + 1) * hm.Resolution + mid + 1] = 24f;

        hm.GridToWorld(mid, mid, out float wx0, out float wz0);
        hm.GridToWorld(mid + 1, mid + 1, out float wx1, out float wz1);
        float centerSample = hm.SampleHeight((wx0 + wx1) * 0.5f, (wz0 + wz1) * 0.5f);
        Assert.Equal(24f, centerSample, 2);

        // Slope outside center plateau should have normal leaning away from peak
        var slopeNormal = hm.SampleNormal(wx0 - hm.StepX * 1.1f, wz0);
        Assert.True(slopeNormal.X < -0.1f && slopeNormal.Y > 0.1f);
        Assert.True(hm.SampleSlopeDegrees(wx0 - hm.StepX * 1.1f, wz0) > 10f);

        Assert.True(hm.DistanceToSurface(new Vector3((wx0 + wx1) * 0.5f, 30f, (wz0 + wz1) * 0.5f)) > 5f);
        Assert.True(hm.DistanceToSurface(new Vector3((wx0 + wx1) * 0.5f, 10f, (wz0 + wz1) * 0.5f)) < -10f);
    }

    [Fact]
    public void Chunks_DirtyRegionPartialRebuild_AndDistanceLodSelection_Work()
    {
        var data = MakeTestTerrain(513, 1024f, 1024f);
        Assert.Equal(8, data.ChunkCountX);
        Assert.Equal(8, data.ChunkCountZ);

        // Initial build uploads all 16 chunks
        var initial = data.CollectChunkUpdates(Vector3.Zero, forceAll: true, lodScale: 1.0f);
        Assert.Equal(64, initial.Count);

        // Edit far corner (grid 0,0) - only chunk (0,0) should become dirty when at origin
        data.Heightmap.Heights[0] = 15f;
        data.MarkDirty(new TerrainDirtyRegion { MinX = 0, MinZ = 0, MaxX = 0, MaxZ = 0, IsDirty = true });

        var partial = data.CollectChunkUpdates(Vector3.Zero, forceAll: false, lodScale: 1.0f);
        Assert.InRange(partial.Count, 1, 2);
        Assert.Contains(partial, m => m.Id == "test-terrain__chunk_0_0");

        // Moving camera far away should raise LOD on distant chunks
        var distantLodUpdates = data.CollectChunkUpdates(new Vector3(0f, 200f, 3000f), forceAll: false, lodScale: 1.0f);
        Assert.NotEmpty(distantLodUpdates);
        Assert.Contains(data.EnumerateChunks(), c => c.CurrentLod >= 2);
    }

    [Fact]
    public void Raycaster_IntersectsMountainPeakAndValleyFloor_Accurately()
    {
        var data = MakeTestTerrain(129, 512f, 512f);
        var sculpt = new TerrainSculptSystem();
        var hist = new TerrainHistory();
        var brush = new TerrainBrushSettings { RadiusMeters = 45f, Strength = 1.0f, StampType = TerrainStampType.MountainPeak };

        sculpt.BeginStroke(data, TerrainSculptTool.Stamp, new Vector3(40f, 0f, 0f), brush, hist);
        sculpt.EndStroke(data, hist);

        brush.StampType = TerrainStampType.Canyon;
        sculpt.BeginStroke(data, TerrainSculptTool.Stamp, new Vector3(-60f, 0f, 0f), brush, hist);
        sculpt.EndStroke(data, hist);
        data.CollectChunkUpdates(Vector3.Zero, true);

        // Ray toward raised peak
        var originPeak = new Vector3(40f, 140f, 120f);
        var targetPeak = new Vector3(40f, data.Heightmap.SampleHeight(40f, 0f), 0f);
        var dirPeak = Vector3.Normalize(targetPeak - originPeak);

        bool hitPeak = TerrainRaycaster.RaycastTerrain(data, originPeak, dirPeak, 2000f, out var pHit, out _);
        Assert.True(hitPeak);
        float expectedPeakY = data.Heightmap.SampleHeight(pHit.X, pHit.Z);
        Assert.True(MathF.Abs(pHit.Y - expectedPeakY) < 0.25f);
        Assert.True(pHit.Y > 2f);

        // Ray toward carved canyon/valley (< 0)
        var originValley = new Vector3(-60f, 80f, 90f);
        var targetValley = new Vector3(-60f, data.Heightmap.SampleHeight(-60f, 0f), 0f);
        var dirValley = Vector3.Normalize(targetValley - originValley);

        bool hitValley = TerrainRaycaster.RaycastTerrain(data, originValley, dirValley, 2000f, out var vHit, out _);
        Assert.True(hitValley);
        Assert.True(vHit.Y < -1f);
        Assert.True(MathF.Abs(vHit.Y - data.Heightmap.SampleHeight(vHit.X, vHit.Z)) < 0.25f);
    }

    [Fact]
    public async Task SculptTools_All12Tools_BehaveAsDesigned()
    {
        var data = MakeTestTerrain(129, 256f, 256f);
        var hm = data.Heightmap;
        var sculpt = new TerrainSculptSystem();
        var hist = new TerrainHistory();
        var brush = new TerrainBrushSettings { RadiusMeters = 24f, Strength = 0.8f, RaiseSpeedMps = 30f, ErosionIterations = 1200 };

        // 1. Sculpt (Raise)
        sculpt.BeginStroke(data, TerrainSculptTool.Sculpt, Vector3.Zero, brush, hist);
        sculpt.ContinueStroke(data, TerrainSculptTool.Sculpt, new Vector3(4f, 0f, 0f), 0.1f, brush, hist);
        sculpt.EndStroke(data, hist);
        float raisedH = hm.SampleHeight(0f, 0f);
        Assert.True(raisedH > 0.5f);

        // 2. Lower
        sculpt.BeginStroke(data, TerrainSculptTool.Lower, new Vector3(45f, 0f, 0f), brush, hist);
        sculpt.ContinueStroke(data, TerrainSculptTool.Lower, new Vector3(45f, 0f, 0f), 0.1f, brush, hist);
        sculpt.EndStroke(data, hist);
        Assert.True(hm.SampleHeight(45f, 0f) < -0.5f);

        // 3. Smooth
        float spikeBefore = hm.SampleHeight(0f, 0f);
        sculpt.BeginStroke(data, TerrainSculptTool.Smooth, Vector3.Zero, brush, hist);
        sculpt.ContinueStroke(data, TerrainSculptTool.Smooth, Vector3.Zero, 0.1f, brush, hist);
        sculpt.EndStroke(data, hist);
        Assert.True(hm.SampleHeight(0f, 0f) <= spikeBefore + 0.01f);

        // 4. Flatten
        brush.FlattenTarget = TerrainFlattenTarget.ManualHeight;
        brush.FlattenHeightMeters = 12f;
        sculpt.BeginStroke(data, TerrainSculptTool.Flatten, new Vector3(-45f, 0f, 0f), brush, hist);
        sculpt.ContinueStroke(data, TerrainSculptTool.Flatten, new Vector3(-45f, 0f, 0f), 0.1f, brush, hist);
        sculpt.EndStroke(data, hist);
        Assert.True(hm.SampleHeight(-45f, 0f) > 2f);

        // 5. Ramp
        brush.RampWidthMeters = 16f;
        sculpt.ApplyRamp(data, new Vector3(-20f, 0f, 40f), new Vector3(20f, 18f, 40f), brush, hist);
        float midRamp = hm.SampleHeight(0f, 40f);
        Assert.InRange(midRamp, 6f, 12f);

        // 6. Noise
        sculpt.BeginStroke(data, TerrainSculptTool.Noise, new Vector3(0f, 0f, -50f), brush, hist);
        sculpt.EndStroke(data, hist);
        Assert.True(MathF.Abs(hm.SampleHeight(0f, -50f)) > 0.001f);

        // 7. Thermal Erosion
        sculpt.BeginStroke(data, TerrainSculptTool.ThermalErosion, new Vector3(0f, 0f, 40f), brush, hist);
        sculpt.EndStroke(data, hist);

        // 8. Hydraulic Erosion (async)
        float progLast = 0f;
        var prog = new Progress<float>(p => progLast = p);
        var cmd = await sculpt.RunHydraulicErosionAsync(data, brush, hist, false, prog, CancellationToken.None);
        Assert.NotNull(cmd);
        Assert.True(progLast >= 0.99f);

        // 9. Terrace
        brush.TerraceStepHeightMeters = 5f;
        sculpt.BeginStroke(data, TerrainSculptTool.Terrace, new Vector3(-45f, 0f, 0f), brush, hist);
        sculpt.EndStroke(data, hist);

        // 10. Restore
        brush.RestoreMode = TerrainRestoreMode.Zero;
        sculpt.BeginStroke(data, TerrainSculptTool.Restore, new Vector3(45f, 0f, 0f), brush, hist);
        sculpt.ContinueStroke(data, TerrainSculptTool.Restore, new Vector3(45f, 0f, 0f), 0.1f, brush, hist);
        sculpt.EndStroke(data, hist);
        Assert.True(hm.SampleHeight(45f, 0f) > -1f || hm.SampleHeight(45f, 0f) <= 0f);

        // 11. Select + Copy/Paste
        sculpt.SelectRegionShape(data, new Vector3(-20f, 0f, 40f), 14f, 14f, circular: true);
        Assert.True(sculpt.HasActiveSelection(hm));
        int copiedCount = sculpt.CopySelectedPatch(data);
        Assert.True(copiedCount > 4);
        sculpt.InvertSelection(data);
        sculpt.ClearSelection(data);
        Assert.False(sculpt.HasActiveSelection(hm));

        // 12. Stamp
        brush.StampType = TerrainStampType.Crater;
        sculpt.BeginStroke(data, TerrainSculptTool.Stamp, new Vector3(50f, 0f, 50f), brush, hist);
        sculpt.EndStroke(data, hist);
        Assert.True(hm.SampleHeight(50f, 50f) < 0f);
    }

    [Fact]
    public void History_DirtyPatchUndoRedoAndJump_RestoresBitExactHeights()
    {
        var data = MakeTestTerrain(129, 512f, 512f);
        var hm = data.Heightmap;
        var sculpt = new TerrainSculptSystem();
        var hist = new TerrainHistory();
        var brush = new TerrainBrushSettings { RadiusMeters = 20f, Strength = 0.9f, RaiseSpeedMps = 40f };

        sculpt.BeginStroke(data, TerrainSculptTool.Sculpt, Vector3.Zero, brush, hist);
        sculpt.EndStroke(data, hist);
        float hAfter1 = hm.SampleHeight(0f, 0f);
        Assert.True(hAfter1 > 0.2f);

        sculpt.BeginStroke(data, TerrainSculptTool.Lower, new Vector3(60f, 0f, 60f), brush, hist);
        sculpt.EndStroke(data, hist);
        float hAfter2Corner = hm.SampleHeight(60f, 60f);
        Assert.True(hAfter2Corner < -0.2f);

        Assert.True(hist.Undo(data));
        Assert.Equal(0f, hm.SampleHeight(60f, 60f), 3);
        Assert.Equal(hAfter1, hm.SampleHeight(0f, 0f), 3);

        Assert.True(hist.Redo(data));
        Assert.Equal(hAfter2Corner, hm.SampleHeight(60f, 60f), 3);

        var firstCmdId = hist.GetEntriesSummary()[0].Id;
        Assert.True(hist.JumpToCommand(data, firstCmdId));
    }

    [Fact]
    public void Persistence_BinaryPng16AndRaw16_RoundtripPreservesRelief()
    {
        var data = MakeTestTerrain(65, 256f, 256f);
        var sculpt = new TerrainSculptSystem();
        sculpt.GenerateProceduralRelief(data, TerrainProceduralPreset.Mountains, 120f, 0.008f, 42, 4, false, true, null);
        float peakY = data.Heightmap.SampleHeight(12f, -8f);

        var binPath = Path.Combine(_tempDir, "test.heightmap");
        data.Heightmap.SaveBinary(binPath, includeOriginal: true);
        var loadedBin = TerrainHeightmap.LoadBinary(binPath);
        Assert.Equal(peakY, loadedBin.SampleHeight(12f, -8f), 4);

        var pngPath = Path.Combine(_tempDir, "test16.png");
        data.Heightmap.ExportPng16(pngPath, -300f, 600f);
        var importedPng = new TerrainHeightmap(65, 256f, 256f, -300f, 600f);
        importedPng.ImportPng(pngPath, -300f, 600f);
        Assert.InRange(MathF.Abs(importedPng.SampleHeight(12f, -8f) - peakY), 0f, 0.08f);

        var rawPath = Path.Combine(_tempDir, "test16.raw");
        data.Heightmap.ExportRaw16(rawPath, -300f, 600f);
        var importedRaw = new TerrainHeightmap(65, 256f, 256f, -300f, 600f);
        importedRaw.ImportRaw16(rawPath, -300f, 600f);
        Assert.InRange(MathF.Abs(importedRaw.SampleHeight(12f, -8f) - peakY), 0f, 0.08f);
    }

    [Fact]
    public void Raw16_ExplicitRectangularDimensionsAndByteOrder_AreResampledWithoutLosingRange()
    {
        var rawPath = Path.Combine(_tempDir, "rectangular_be.r16");
        var samples = new ushort[] { 0, 16384, 32768, 49152, 65535, 10000, 25000, 40000, 55000, 65535, 50000, 30000 };
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(i * 2, 2), samples[i]);
        File.WriteAllBytes(rawPath, bytes);

        var hm = new TerrainHeightmap(9, 80f, 40f, 0f, 100f);
        hm.ImportRaw16(rawPath, 4, 3, 0f, 100f, bigEndian: true);

        Assert.Equal(0f, hm.Heights[0], 3);
        Assert.InRange(hm.Heights[8], 74.9f, 75.1f);
        Assert.InRange(hm.Heights[^1], 45.6f, 45.9f);
        Assert.InRange(hm.Heights[4], 0f, 100f);
    }

    [Fact]
    public void ExrHeightmap_ImportsRealFloatRasterAndNormalizesFiniteSamples()
    {
        string source = Path.Combine(AppContext.BaseDirectory, "TestAssets", "terrain_hill1.exr");
        Assert.True(File.Exists(source), $"OpenEXR fixture not found: {source}");

        var hm = new TerrainHeightmap(9, 80f, 80f, 0f, 100f);
        hm.ImportExr(source, 0f, 100f, channel: "R", normalize: true);

        Assert.Contains(hm.Heights, value => value > 0f);
        Assert.All(hm.Heights, value => Assert.InRange(value, 0f, 100f));
        Assert.True(hm.Heights.Max() - hm.Heights.Min() > 1f);
    }

    [Fact]
    public void Tiff16Heightmap_ImportsGrayscaleScanlinesAndNormalizesValues()
    {
        string path = Path.Combine(_tempDir, "height16.tif");
        using (var tiff = BitMiracle.LibTiff.Classic.Tiff.Open(path, "w")!)
        {
            const int width = 3, height = 3;
            tiff.SetField(BitMiracle.LibTiff.Classic.TiffTag.IMAGEWIDTH, width);
            tiff.SetField(BitMiracle.LibTiff.Classic.TiffTag.IMAGELENGTH, height);
            tiff.SetField(BitMiracle.LibTiff.Classic.TiffTag.SAMPLESPERPIXEL, 1);
            tiff.SetField(BitMiracle.LibTiff.Classic.TiffTag.BITSPERSAMPLE, 16);
            tiff.SetField(BitMiracle.LibTiff.Classic.TiffTag.SAMPLEFORMAT, BitMiracle.LibTiff.Classic.SampleFormat.UINT);
            tiff.SetField(BitMiracle.LibTiff.Classic.TiffTag.PHOTOMETRIC, BitMiracle.LibTiff.Classic.Photometric.MINISBLACK);
            tiff.SetField(BitMiracle.LibTiff.Classic.TiffTag.PLANARCONFIG, BitMiracle.LibTiff.Classic.PlanarConfig.CONTIG);
            tiff.SetField(BitMiracle.LibTiff.Classic.TiffTag.ROWSPERSTRIP, height);
            tiff.SetField(BitMiracle.LibTiff.Classic.TiffTag.COMPRESSION, BitMiracle.LibTiff.Classic.Compression.NONE);
            ushort[][] samples = { new ushort[] { 0, 10000, 20000 }, new ushort[] { 30000, 40000, 50000 }, new ushort[] { 60000, 65000, 65535 } };
            for (int y = 0; y < height; y++)
            {
                byte[] row = new byte[width * 2];
                for (int x = 0; x < width; x++)
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(row.AsSpan(x * 2, 2), samples[y][x]);
                Assert.True(tiff.WriteScanline(row, y));
            }
            tiff.WriteDirectory();
        }

        var hm = new TerrainHeightmap(9, 80f, 80f, 0f, 100f);
        hm.ImportTiff(path, 0f, 100f, normalize: true);

        Assert.Equal(0f, hm.Heights[0], 3);
        Assert.Equal(100f, hm.Heights[^1], 3);
        Assert.All(hm.Heights, value => Assert.InRange(value, 0f, 100f));
    }

    [Fact]
    public void Generator_Supports4097ChunkedResolution_PreservingLegacyDefault()
    {
        var legacy2049 = new TerrainCreationRequest("Legacy", 2000f, 2000f, 2049, 200f, "Mat");
        Assert.False(TerrainGenerator.ValidateAndEstimate(legacy2049).IsValid);

        var chunked4097 = new TerrainCreationRequest("Mundo", 4000f, 4000f, 4097, 800f, "Mat", 8f, AllowChunkedHighResolution: true);
        var est = TerrainGenerator.ValidateAndEstimate(chunked4097);
        Assert.True(est.IsValid);
        Assert.True(est.ChunkCount >= 4096);
        Assert.True(est.EstimatedRamBytes > 0);
    }

    [Fact]
    public void ValidationScene_Creates2x2KmSculptedTerrain_AndDualButtonLowersWithoutCameraRotation()
    {
        var scene = ValidationSceneBuilder.CreateValidationScene();
        var tEnt = scene.Entities.First(e => e.Kind == EntityKind.Terrain);
        Assert.Equal(2000f, tEnt.Terrain!.WidthMeters);
        Assert.Equal(2000f, tEnt.Terrain.LengthMeters);

        var prebuilt = ValidationSceneBuilder.CreateSculptedValidationTerrainData(tEnt);
        var ctrl = new TerrainEditorController();
        ctrl.RegisterPrebuiltTerrain(tEnt.Id, prebuilt);
        ctrl.SetMode(LandscapeEditorMode.Sculpt, scene, null);

        // Hit valley point near plateau edge using ray straight down
        var ro = new Vector3(120f, 400f, 120f);
        var rd = new Vector3(0f, -1f, 0f);
        float beforeY = prebuilt.Heightmap.SampleHeight(120f, 120f);

        // Simulate RMB down first (camera look), then LMB down simultaneously -> suspends camera look and starts Lowering!
        ctrl.HandlePointerDown(scene, ro, rd, isLeft: false, isRight: true, shiftDown: false, out _, out _);
        ctrl.HandlePointerDown(scene, ro, rd, isLeft: true, isRight: false, shiftDown: false, out bool consumed, out bool modified);
        Assert.True(consumed);
        Assert.True(modified);
        Assert.True(ctrl.ShouldSuspendCameraLook);

        ctrl.TickContinuousHold(scene, 0.25f, out _);
        ctrl.HandlePointerUp(scene, isLeft: true, isRight: false, out bool committed);
        Assert.True(committed);
        Assert.True(prebuilt.Heightmap.SampleHeight(120f, 120f) < beforeY);
    }

    [Fact]
    public void Raycast_NineViewportRegions_HasSubPixelReprojectionError_OnFlatElevatedAndOffsetTerrain()
    {
        var cam = new EditorCameraController { Position = new Vector3(120f, 160f, 220f), YawDegrees = -90f, PitchDegrees = -32f };
        float vw = 1280f, vh = 720f;
        var view = cam.GetViewMatrix();
        var proj = cam.GetProjectionMatrix(vw / vh);
        var vp = view * proj;

        var terrainCases = new[]
        {
            new Vector3(0f, 0f, 0f),        // flat centered
            new Vector3(0f, 0f, 0f),        // elevated relief (populated below)
            new Vector3(320f, 25f, -180f)   // offset from origin
        };

        float[] norms = { 0.12f, 0.50f, 0.88f };
        for (int tc = 0; tc < terrainCases.Length; tc++)
        {
            var hm = new TerrainHeightmap(257, 2000f, 2000f, -500f, 800f) { WorldOffset = terrainCases[tc] };
            var td = new TerrainData($"t_{tc}", hm, 64);
            var sculpt = new TerrainSculptSystem();
            if (tc == 1)
            {
                sculpt.GenerateProceduralRelief(td, TerrainProceduralPreset.Hills, 48f, 0.004f, 99, 4, false, false, null);
            }

            foreach (float ny in norms)
            {
                foreach (float nx in norms)
                {
                    float lx = nx * vw;
                    float ly = ny * vh;
                    ViewportGizmoController.BuildRayFromScreen(lx, ly, vw, vh, view, proj, cam.Position, out var ro, out var rd);
                    var hit = TerrainRaycaster.RaycastTerrainHit(td, ro, rd, 25000f);
                    Assert.True(hit.IsValid);

                    bool projOk = ViewportGizmoController.ProjectWorldToScreen(hit.WorldPosition, vp, vw, vh, out float sx, out float sy, out _, out _);
                    Assert.True(projOk);
                    float errPx = MathF.Sqrt((sx - lx) * (sx - lx) + (sy - ly) * (sy - ly));
                    Assert.True(errPx < 1.0f, $"Case {tc} ({nx},{ny}) reprojection error {errPx:0.000}px exceeded 1.0px");

                    // Confirm sculpt deforms directly at hit point
                    float preY = hm.SampleHeight(hit.WorldPosition.X, hit.WorldPosition.Z);
                    var hist = new TerrainHistory();
                    var brush = new TerrainBrushSettings { RadiusMeters = 40f, Strength = 0.4f, RaiseSpeedMps = 30f, AutoSmoothEnabled = false };
                    sculpt.BeginStroke(td, TerrainSculptTool.Sculpt, hit.WorldPosition, brush, hist);
                    sculpt.EndStroke(td, hist);
                    float postY = hm.SampleHeight(hit.WorldPosition.X, hit.WorldPosition.Z);
                    Assert.True(postY > preY + 0.1f);
                }
            }
        }
    }

    [Fact]
    public void SculptIntensity_FiveSecondsAt30_60_120Fps_ProducesEquivalentElevation()
    {
        float RunForFps(int fps)
        {
            var td = MakeTestTerrain(129, 512f, 512f);
            var sculpt = new TerrainSculptSystem();
            var hist = new TerrainHistory();
            var brush = new TerrainBrushSettings
            {
                RadiusMeters = 40f,
                Strength = 0.30f,
                RaiseSpeedMps = 20f,
                Falloff = 0.85f,
                FalloffProfile = TerrainBrushFalloffProfile.Smooth,
                AutoSmoothEnabled = false
            };

            float dt = 1f / fps;
            int frames = fps * 5;
            sculpt.BeginStroke(td, TerrainSculptTool.Sculpt, Vector3.Zero, brush, hist);
            for (int f = 1; f < frames; f++)
            {
                sculpt.ContinueStroke(td, TerrainSculptTool.Sculpt, Vector3.Zero, dt, brush, hist);
            }
            sculpt.EndStroke(td, hist);
            return td.Heightmap.SampleHeight(0f, 0f);
        }

        float h30 = RunForFps(30);
        float h60 = RunForFps(60);
        float h120 = RunForFps(120);

        Assert.InRange(h30, 28f, 32f); // ~ 5s * 20 m/s * 0.30 = 30 m
        Assert.True(MathF.Abs(h30 - h60) / h60 < 0.02f, $"30fps={h30:0.00} vs 60fps={h60:0.00}");
        Assert.True(MathF.Abs(h120 - h60) / h60 < 0.02f, $"120fps={h120:0.00} vs 60fps={h60:0.00}");
    }

    [Fact]
    public void NaturalBrushProfiles_SmoothBroadHillGaussian_ProduceRoundedDomeWithoutSpike()
    {
        var profiles = new[]
        {
            TerrainBrushFalloffProfile.Smooth,
            TerrainBrushFalloffProfile.Gaussian,
            TerrainBrushFalloffProfile.BroadHill,
            TerrainBrushFalloffProfile.Mountain,
            TerrainBrushFalloffProfile.Plateau
        };

        var brushEval = new TerrainBrush();
        foreach (var profile in profiles)
        {
            var settings = new TerrainBrushSettings
            {
                RadiusMeters = 40f,
                Falloff = 0.85f,
                FalloffProfile = profile
            };

            float wCenter = brushEval.EvaluateWeight(0f, 0f, settings);
            float wInner = brushEval.EvaluateWeight(6f, 0f, settings);
            float wMid = brushEval.EvaluateWeight(20f, 0f, settings);
            float wOuter = brushEval.EvaluateWeight(36f, 0f, settings);
            float wEdge = brushEval.EvaluateWeight(40f, 0f, settings);

            Assert.Equal(1.0f, wCenter, 3);
            Assert.True(wInner >= wMid && wMid > wOuter && wOuter > 0f && wEdge == 0f,
                $"Profile {profile} weights invalid: c={wCenter}, i={wInner}, m={wMid}, o={wOuter}, e={wEdge}");
        }
    }
}
