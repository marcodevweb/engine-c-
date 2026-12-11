using System.Numerics;
using Engine.Graphics;
using Engine.Scene;
using Engine.Terrain;

namespace Engine.Lighting;

public static class ValidationSceneBuilder
{
    /// <summary>
    /// Populates a dedicated Landscape + Lighting Validation Scene (2x2 km Sculpted Terrain + Cornell Box + PBR Spheres + Columns + Fog).
    /// Never injected automatically into ordinary user projects.
    /// </summary>
    public static SceneDocument CreateValidationScene()
    {
        var scene = new SceneDocument
        {
            FormatVersion = 2,
            Name = "Cena de Validação — Paisagem e Iluminação",
            Camera = new SceneCameraState
            {
                Position = new Vector3(-24f, 42f, 84f),
                YawDegrees = -76f,
                PitchDegrees = -14f,
                MoveSpeed = 48f
            }
        };

        SceneEnvironmentHelper.EnsureEnvironmentEntities(scene);
        scene.Environment.Sun.ElevationDegrees = 22f;
        scene.Environment.Sun.AzimuthDegrees = 148f;
        scene.Environment.Sun.IntensityLux = 95000f;
        scene.Environment.Sun.TemperatureKelvin = 5750f;
        scene.Environment.GlobalIllumination.Mode = Graphics.GlobalIlluminationMode.Hybrid;
        scene.Environment.AmbientOcclusion.Mode = Graphics.AmbientOcclusionMode.Gtao;
        Graphics.VolumetricLightingSettings.ApplyAtmosphericPreset(scene.Environment.VolumetricLighting, Graphics.VolumetricLightingPreset.RealisticCloudGodRays);

        // 1. Terreno 2x2 km esculpido para validação do Landscape Editor
        var terrainId = "val-terrain";
        scene.Entities.Add(new SceneEntity
        {
            Id = terrainId,
            Name = "Terreno Principal (2×2 km)",
            Kind = EntityKind.Terrain,
            Visible = true,
            Terrain = new TerrainComponentData
            {
                WidthMeters = 2000f,
                LengthMeters = 2000f,
                Resolution = 513,
                MinHeightMeters = -200f,
                MaxHeightMeters = 400f,
                ChunkSizeQuads = 64,
                TileSizeMeters = 8f,
                PrimaryColorHex = "#A3AAB5",
                SecondaryColorHex = "#5A6270"
            }
        });

        // 2. Cornell Box / Color Bleeding Area (left=-6, center, right=+6)
        AddPrimitive(scene, "Cornell Parede Fundo", PrimitiveKind.Cube, new Vector3(0f, 3.5f, -5.5f), new Vector3(12f, 7f, 0.5f), "#E5E7EB", 0f, 0.85f);
        AddPrimitive(scene, "Cornell Parede Esquerda (Vermelha)", PrimitiveKind.Cube, new Vector3(-6f, 3.5f, -1.5f), new Vector3(0.5f, 7f, 8.5f), "#DC2626", 0f, 0.85f);
        AddPrimitive(scene, "Cornell Parede Direita (Verde)", PrimitiveKind.Cube, new Vector3(6f, 3.5f, -1.5f), new Vector3(0.5f, 7f, 8.5f), "#16A34A", 0f, 0.85f);
        AddPrimitive(scene, "Cornell Teto", PrimitiveKind.Cube, new Vector3(0f, 7.1f, -1.5f), new Vector3(12.5f, 0.5f, 8.5f), "#E5E7EB", 0f, 0.85f);
        AddPrimitive(scene, "Cornell Bloco Alto", PrimitiveKind.Cube, new Vector3(-2.1f, 1.8f, -2.5f), new Vector3(2.2f, 3.6f, 2.2f), "#F3F4F6", 0f, 0.78f);
        AddPrimitive(scene, "Cornell Bloco Baixo", PrimitiveKind.Cube, new Vector3(2.1f, 0.9f, -0.8f), new Vector3(1.8f, 1.8f, 1.8f), "#F3F4F6", 0f, 0.65f);

        // 3. Colunas para sombras próximas e distantes + contato AO
        for (int i = 0; i < 4; i++)
        {
            float z = 4f + i * 7f;
            AddPrimitive(scene, $"Coluna Esquerda {i + 1}", PrimitiveKind.Cylinder, new Vector3(-9.5f, 3f, z), new Vector3(1.1f, 6f, 1.1f), "#CBD5E1", 0f, 0.6f);
            AddPrimitive(scene, $"Coluna Direita {i + 1}", PrimitiveKind.Cylinder, new Vector3(9.5f, 3f, z), new Vector3(1.1f, 6f, 1.1f), "#CBD5E1", 0f, 0.6f);
        }

        // 4. Esferas PBR (Metálicas vs Dielétricas com diferentes valores de Roughness)
        float[] roughnessValues = { 0.08f, 0.25f, 0.50f, 0.75f, 0.95f };
        for (int i = 0; i < roughnessValues.Length; i++)
        {
            float x = -4.0f + i * 2.0f;
            float r = roughnessValues[i];
            // Metálica (dourado / aço)
            AddPrimitive(scene, $"Esfera Metálica R={r:0.00}", PrimitiveKind.Sphere, new Vector3(x, 1.0f, 6.5f), new Vector3(1.4f, 1.4f, 1.4f), "#F5C26B", 1.0f, r);
            // Não-metálica
            AddPrimitive(scene, $"Esfera Dielétrica R={r:0.00}", PrimitiveKind.Sphere, new Vector3(x, 1.0f, 9.2f), new Vector3(1.4f, 1.4f, 1.4f), "#3B82F6", 0.0f, r);
        }

        // 5. Objetos dinâmicos (para testar Mixed Lighting + Light Probes)
        AddPrimitive(scene, "Cubo Dinâmico", PrimitiveKind.Cube, new Vector3(0f, 1.1f, 12.2f), new Vector3(1.6f, 2.2f, 1.6f), "#F8FAFC", 0.1f, 0.45f, isStatic: false);

        // 6. Pórticos / Paredes com frestas verticais para validar God Rays bloqueados por objetos e atravessando aberturas
        AddPrimitive(scene, "Pilar Fresta Leste 1", PrimitiveKind.Cube, new Vector3(14f, 6.5f, -12f), new Vector3(1.8f, 13f, 2.2f), "#94A3B8", 0f, 0.72f);
        AddPrimitive(scene, "Pilar Fresta Leste 2", PrimitiveKind.Cube, new Vector3(18.5f, 6.5f, -12f), new Vector3(1.8f, 13f, 2.2f), "#94A3B8", 0f, 0.72f);
        AddPrimitive(scene, "Pilar Fresta Leste 3", PrimitiveKind.Cube, new Vector3(23f, 6.5f, -12f), new Vector3(1.8f, 13f, 2.2f), "#94A3B8", 0f, 0.72f);
        AddPrimitive(scene, "Viga Superior Pórtico", PrimitiveKind.Cube, new Vector3(18.5f, 13.5f, -12f), new Vector3(12f, 1.4f, 2.6f), "#94A3B8", 0f, 0.75f);

        // 7. Fase 5 — Volumes de Névoa Volumétrica real para validação visual imediata
        SceneEnvironmentHelper.EnsureEnvironmentEntities(scene);
        AddFogVolume(
            scene,
            "val-fog-ground",
            "Névoa Rasteira Natural",
            FogVolumeKind.Ground,
            FogVolumeShape.Box,
            new Vector3(0f, 0.0f, 0f),
            FogPreset.SoftGroundFog,
            fog =>
            {
                fog.WidthMeters = 220f;
                fog.LengthMeters = 220f;
                fog.HeightMeters = 7.5f;
                fog.LayerThicknessMeters = 6.5f;
                fog.Density = 0.032f;
                fog.Intensity = 1.22f;
                fog.TransparencyPercent = 18f;
                fog.EdgeSoftness = 0.55f;
                fog.NoiseScale = 0.024f;
                fog.NoiseStrength = 0.74f;
                fog.Turbulence = 0.55f;
                fog.WindSpeedMps = 1.2f;
            });

        AddFogVolume(
            scene,
            "val-fog-box-east",
            "Névoa Local Caixa (Fresta Leste)",
            FogVolumeKind.Local,
            FogVolumeShape.Box,
            new Vector3(18.5f, 0.0f, -10.0f),
            FogPreset.ForestFog,
            fog =>
            {
                fog.WidthMeters = 26f;
                fog.LengthMeters = 26f;
                fog.HeightMeters = 13f;
                fog.Density = 0.042f;
                fog.Intensity = 1.30f;
                fog.TransparencyPercent = 10f;
                fog.Anisotropy = 0.78f;
                fog.EdgeSoftness = 0.56f;
                fog.NoiseStrength = 0.70f;
                fog.AffectGodRays = true;
            });

        AddFogVolume(
            scene,
            "val-fog-sphere-west",
            "Névoa Local Esfera (Vale Oeste)",
            FogVolumeKind.Local,
            FogVolumeShape.Sphere,
            new Vector3(-16.0f, 0.5f, -5.0f),
            FogPreset.RiverFog,
            fog =>
            {
                fog.WidthMeters = 22f;
                fog.LengthMeters = 22f;
                fog.HeightMeters = 10f;
                fog.Density = 0.048f;
                fog.Intensity = 1.25f;
                fog.TransparencyPercent = 12f;
                fog.EdgeSoftness = 0.58f;
                fog.NoiseStrength = 0.72f;
            });

        AddFogVolume(
            scene,
            "val-fog-overlap-cool",
            "Névoa Sobreposta Azulada",
            FogVolumeKind.Local,
            FogVolumeShape.Ellipsoid,
            new Vector3(-13.0f, 0.5f, 6.0f),
            FogPreset.ColoredFog,
            fog =>
            {
                fog.WidthMeters = 14f;
                fog.LengthMeters = 14f;
                fog.HeightMeters = 6f;
                fog.ColorHex = "#7DD3FC";
                fog.Density = 0.055f;
                fog.Intensity = 1.35f;
                fog.TransparencyPercent = 10f;
                fog.BlendMode = FogBlendMode.Additive;
                fog.Priority = 1;
            });

        AddFogVolume(
            scene,
            "val-fog-overlap-warm",
            "Névoa Sobreposta Âmbar",
            FogVolumeKind.Local,
            FogVolumeShape.Ellipsoid,
            new Vector3(-8.5f, 0.5f, 7.5f),
            FogPreset.ColoredFog,
            fog =>
            {
                fog.WidthMeters = 14f;
                fog.LengthMeters = 14f;
                fog.HeightMeters = 6f;
                fog.ColorHex = "#FDBA74";
                fog.Density = 0.055f;
                fog.Intensity = 1.35f;
                fog.TransparencyPercent = 10f;
                fog.BlendMode = FogBlendMode.Additive;
                fog.Priority = 2;
            });

        scene.SelectedEntityId = terrainId;
        return scene;
    }

    public static TerrainData CreateSculptedValidationTerrainData(SceneEntity terrainEntity)
    {
        var t = terrainEntity.Terrain ?? new TerrainComponentData();
        var hm = new TerrainHeightmap(t.Resolution, t.WidthMeters, t.LengthMeters, t.MinHeightMeters, t.MaxHeightMeters)
        {
            WorldOffset = terrainEntity.Transform.Position
        };
        var data = new TerrainData(terrainEntity.Id, hm, Math.Clamp(t.ChunkSizeQuads, 16, 128));
        var sculpt = new TerrainSculptSystem();
        var brush = new TerrainBrushSettings { RadiusMeters = 120f, Strength = 0.85f, Falloff = 0.7f };

        int res = hm.Resolution;
        for (int z = 0; z < res; z++)
        {
            for (int x = 0; x < res; x++)
            {
                hm.GridToWorld(x, z, out float wx, out float wz);
                float dist = MathF.Sqrt(wx * wx + wz * wz);

                // Keep central plateau flat (r <= 52m) so Cornell box, columns and PBR spheres rest at y = 0
                float plateauBlend = Math.Clamp((dist - 52f) / 85f, 0f, 1f);
                plateauBlend = plateauBlend * plateauBlend * (3f - 2f * plateauBlend);

                float hills = TerrainNoise.FbmValue(wx * 0.0042f, wz * 0.0042f, 404, 4, 2.0f, 0.5f) * 34f;
                float ridges = (TerrainNoise.RidgedFbm(wx * 0.0018f + 2.3f, wz * 0.0018f - 1.1f, 909, 5, 2.1f, 0.52f) * 0.5f + 0.5f) * 145f;
                float rimFactor = Math.Clamp((dist - 190f) / 420f, 0f, 1f);
                rimFactor = rimFactor * rimFactor * (3f - 2f * rimFactor);

                // Sculpted valley depression along north-west and south-east river corridor
                float corridorDist = MathF.Abs((wx + wz * 0.65f) - 140f);
                float valley = MathF.Exp(-(corridorDist * corridorDist) / (2f * 72f * 72f)) * -26f * Math.Clamp((dist - 85f) / 60f, 0f, 1f);

                float h = (hills + ridges * rimFactor + valley) * plateauBlend;
                hm.Heights[z * res + x] = Math.Clamp(h, hm.MinHeightMeters, hm.MaxHeightMeters);
            }
        }

        // Apply localized interactive brush stamps via TerrainSculptSystem for additional hero landforms
        var hist = new TerrainHistory();
        brush.RadiusMeters = 85f;
        brush.Strength = 0.9f;
        brush.StampType = TerrainStampType.MountainPeak;
        sculpt.BeginStroke(data, TerrainSculptTool.Stamp, new Vector3(-260f, hm.SampleHeight(-260f, -240f), -240f), brush, hist);
        sculpt.EndStroke(data, hist);

        brush.RadiusMeters = 95f;
        brush.StampType = TerrainStampType.Ridge;
        sculpt.BeginStroke(data, TerrainSculptTool.Stamp, new Vector3(280f, hm.SampleHeight(280f, -260f), -260f), brush, hist);
        sculpt.EndStroke(data, hist);

        hm.CaptureAsOriginal();
        data.RebuildChunkGrid();
        data.MarkAllDirty();
        return data;
    }

    private static void AddFogVolume(
        SceneDocument scene,
        string id,
        string name,
        FogVolumeKind kind,
        FogVolumeShape shape,
        Vector3 position,
        FogPreset preset,
        Action<FogVolumeComponentData> configure)
    {
        var fog = FogVolumeComponentData.CreateForType(kind, shape);
        FogVolumeComponentData.ApplyPreset(fog, preset);
        configure(fog);
        scene.Entities.Add(new SceneEntity
        {
            Id = id,
            ParentId = SceneEnvironmentHelper.FogFolderId,
            Name = name,
            Kind = EntityKind.FogVolume,
            Visible = true,
            Transform = new TransformData
            {
                Position = position,
                Rotation = Vector3.Zero,
                Scale = Vector3.One
            },
            FogVolume = fog
        });
    }

    private static void AddPrimitive(
        SceneDocument scene,
        string name,
        PrimitiveKind shape,
        Vector3 pos,
        Vector3 scale,
        string hex,
        float metallic,
        float roughness,
        bool isStatic = true)
    {
        scene.Entities.Add(new SceneEntity
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Kind = EntityKind.Primitive,
            Visible = true,
            Transform = new TransformData { Position = pos, Scale = scale },
            Primitive = new PrimitiveComponentData
            {
                Shape = shape,
                Material = new PbrMaterialData
                {
                    BaseColorHex = hex,
                    Metallic = metallic,
                    Roughness = roughness,
                    IsStatic = isStatic,
                    CastShadows = true
                }
            }
        });
    }
}
