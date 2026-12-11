using System.Numerics;

namespace Engine.Terrain;

public sealed class TerrainStrokeState
{
    public bool Active { get; set; }
    public TerrainSculptTool Tool { get; set; }
    public Vector3 LastWorldPos { get; set; }
    public float FlattenReferenceY { get; set; }
    public bool HasFlattenReference { get; set; }
    public bool StampAppliedThisClick { get; set; }
}

/// <summary>
/// Real-time heightmap sculpting engine supporting 12 tools, FPS-independent stroke interpolation,
/// bilateral smooth, droplet hydraulic & thermal erosion, selection operations, and procedural relief generation.
/// </summary>
public sealed class TerrainSculptSystem
{
    private readonly TerrainStrokeState _stroke = new();
    private readonly TerrainRampState _emptyRamp = new(false, false, Vector3.Zero, Vector3.Zero, 18f, 0.45f);
    private Vector3? _rampStart;
    private Vector3? _rampEnd;

    private float[] _smoothSnapshot = Array.Empty<float>();
    private readonly TerrainBrush _brush = new();

    public TerrainAlphaMask? ActiveAlphaMask
    {
        get => _brush.AlphaMask;
        set => _brush.AlphaMask = value;
    }

    public TerrainRampState GetRampState(TerrainBrushSettings settings) =>
        new(_rampStart.HasValue, _rampEnd.HasValue, _rampStart ?? Vector3.Zero, _rampEnd ?? Vector3.Zero, settings.RampWidthMeters, settings.RampSoftness);

    public void ClearRamp()
    {
        _rampStart = null;
        _rampEnd = null;
    }

    public static string GetToolDisplayName(TerrainSculptTool tool) => tool switch
    {
        TerrainSculptTool.Sculpt => "Elevar Terreno",
        TerrainSculptTool.Lower => "Rebaixar Terreno",
        TerrainSculptTool.Smooth => "Suavizar Terreno",
        TerrainSculptTool.Flatten => "Aplanar Terreno",
        TerrainSculptTool.Ramp => "Criar Rampa",
        TerrainSculptTool.Noise => "Ruído / Montanhas",
        TerrainSculptTool.ThermalErosion => "Erosão Térmica",
        TerrainSculptTool.HydraulicErosion => "Erosão Hidráulica",
        TerrainSculptTool.Terrace => "Terraceamento",
        TerrainSculptTool.Restore => "Restaurar Terreno",
        TerrainSculptTool.Select => "Selecionar Região",
        TerrainSculptTool.Stamp => "Carimbo Geológico",
        _ => tool.ToString()
    };

    public bool HasActiveSelection(TerrainHeightmap hm)
    {
        var sel = hm.SelectionMask;
        for (int i = 0; i < sel.Length; i++)
        {
            if (sel[i] > 0.05f) return true;
        }
        return false;
    }

    public void BeginStroke(
        TerrainData terrain,
        TerrainSculptTool tool,
        Vector3 worldPos,
        TerrainBrushSettings settings,
        TerrainHistory history)
    {
        var hm = terrain.Heightmap;
        _stroke.Active = true;
        _stroke.Tool = tool;
        _stroke.LastWorldPos = worldPos;
        _stroke.StampAppliedThisClick = false;
        _stroke.HasFlattenReference = false;

        if (tool == TerrainSculptTool.Ramp)
        {
            if (!_rampStart.HasValue)
            {
                _rampStart = worldPos;
                _rampEnd = null;
            }
            else if (!_rampEnd.HasValue)
            {
                _rampEnd = worldPos;
                ApplyRampInternal(terrain, _rampStart.Value, _rampEnd.Value, settings, history);
            }
            else
            {
                _rampStart = worldPos;
                _rampEnd = null;
            }
            _stroke.Active = false;
            return;
        }

        if (tool == TerrainSculptTool.Flatten)
        {
            _stroke.FlattenReferenceY = ResolveFlattenTargetHeight(hm, worldPos, settings);
            _stroke.HasFlattenReference = true;
        }

        if (tool != TerrainSculptTool.Select)
        {
            history.BeginOperation(GetToolDisplayName(tool));
        }

        ApplyDab(terrain, tool, worldPos, dt: 1f / 30f, settings, history);
    }

    public void ContinueStroke(
        TerrainData terrain,
        TerrainSculptTool tool,
        Vector3 worldPos,
        float deltaSeconds,
        TerrainBrushSettings settings,
        TerrainHistory history)
    {
        if (!_stroke.Active || tool == TerrainSculptTool.Ramp) return;

        float dt = Math.Clamp(deltaSeconds, 0.001f, 0.1f);
        if (tool == TerrainSculptTool.Stamp)
        {
            // Stamp applies on click or at wide spacing drag
            float distMoved = Vector2.Distance(new Vector2(_stroke.LastWorldPos.X, _stroke.LastWorldPos.Z), new Vector2(worldPos.X, worldPos.Z));
            if (distMoved < Math.Max(settings.RadiusMeters * 0.85f, 2f))
            {
                return;
            }
            _stroke.StampAppliedThisClick = false;
        }

        Vector3 prev = _stroke.LastWorldPos;
        float distXZ = Vector2.Distance(new Vector2(prev.X, prev.Z), new Vector2(worldPos.X, worldPos.Z));
        float spacingMeters = Math.Max(settings.RadiusMeters * Math.Clamp(settings.Spacing, 0.05f, 1.5f), 0.35f);

        int steps = Math.Clamp((int)MathF.Floor(distXZ / spacingMeters), 1, 20);
        if (distXZ < 0.05f)
        {
            ApplyDab(terrain, tool, worldPos, dt, settings, history);
        }
        else
        {
            float subDt = dt / steps;
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps;
                var p = Vector3.Lerp(prev, worldPos, t);
                ApplyDab(terrain, tool, p, subDt, settings, history);
            }
        }

        _stroke.LastWorldPos = worldPos;
    }

    public TerrainUndoCommand? EndStroke(TerrainData terrain, TerrainHistory history)
    {
        bool wasActive = _stroke.Active;
        _stroke.Active = false;
        _stroke.HasFlattenReference = false;
        _stroke.StampAppliedThisClick = false;
        if (wasActive && history.IsStrokeActive)
        {
            return history.CommitOperation(terrain);
        }
        return null;
    }

    public float PickHeightAt(TerrainData terrain, Vector3 worldPos)
    {
        return terrain.Heightmap.SampleHeight(worldPos.X, worldPos.Z);
    }

    public void ApplyRamp(TerrainData terrain, Vector3 startWorld, Vector3 endWorld, TerrainBrushSettings settings, TerrainHistory history)
    {
        _rampStart = startWorld;
        _rampEnd = endWorld;
        ApplyRampInternal(terrain, startWorld, endWorld, settings, history);
    }

    private void ApplyRampInternal(TerrainData terrain, Vector3 startWorld, Vector3 endWorld, TerrainBrushSettings settings, TerrainHistory history)
    {
        var hm = terrain.Heightmap;
        var a = new Vector2(startWorld.X, startWorld.Z);
        var b = new Vector2(endWorld.X, endWorld.Z);
        var ab = b - a;
        float lenSq = ab.LengthSquared();
        if (lenSq < 0.01f) return;
        float len = MathF.Sqrt(lenSq);
        var dir = ab / len;

        float width = Math.Max(settings.RampWidthMeters, 2f);
        float margin = width + 4f;
        float minWX = MathF.Min(a.X, b.X) - margin;
        float maxWX = MathF.Max(a.X, b.X) + margin;
        float minWZ = MathF.Min(a.Y, b.Y) - margin;
        float maxWZ = MathF.Max(a.Y, b.Y) + margin;

        hm.WorldToGridFloat(minWX, minWZ, out float gx0, out float gz0);
        hm.WorldToGridFloat(maxWX, maxWZ, out float gx1, out float gz1);
        int xMin = Math.Clamp((int)MathF.Floor(gx0), 0, hm.Resolution - 1);
        int xMax = Math.Clamp((int)MathF.Ceiling(gx1), 0, hm.Resolution - 1);
        int zMin = Math.Clamp((int)MathF.Floor(gz0), 0, hm.Resolution - 1);
        int zMax = Math.Clamp((int)MathF.Ceiling(gz1), 0, hm.Resolution - 1);

        float yA = startWorld.Y - hm.WorldOffset.Y;
        float yB = endWorld.Y - hm.WorldOffset.Y;
        bool useSel = HasActiveSelection(hm);
        var dirty = TerrainDirtyRegion.Empty;

        history.BeginOperation("Criar Rampa");
        for (int gz = zMin; gz <= zMax; gz++)
        {
            for (int gx = xMin; gx <= xMax; gx++)
            {
                hm.GridToWorld(gx, gz, out float wx, out float wz);
                var p = new Vector2(wx, wz) - a;
                float along = Vector2.Dot(p, dir);
                if (along < -width * 0.5f || along > len + width * 0.5f) continue;

                float perp = MathF.Abs(p.X * (-dir.Y) + p.Y * dir.X);
                if (perp > width) continue;

                float tAlong = Math.Clamp(along / len, 0f, 1f);
                float endTaper = along < 0f
                    ? 1f - Math.Clamp(-along / (width * 0.5f), 0f, 1f)
                    : (along > len ? 1f - Math.Clamp((along - len) / (width * 0.5f), 0f, 1f) : 1f);
                float sideT = Math.Clamp(perp / width, 0f, 1f);
                float sideInner = Math.Clamp(1f - Math.Clamp(settings.RampSoftness, 0.05f, 1f), 0f, 0.95f);
                float sideW = sideT <= sideInner
                    ? 1f
                    : MathF.Pow(1f - (sideT - sideInner) / Math.Max(1f - sideInner, 1e-4f), 2f);

                float w = endTaper * sideW;
                if (useSel) w *= hm.SelectionMask[gz * hm.Resolution + gx];
                if (w <= 1e-4f) continue;

                int idx = gz * hm.Resolution + gx;
                history.RecordSampleBeforeWrite(hm, gx, gz);
                float targetY = yA + (yB - yA) * tAlong;
                float current = hm.Heights[idx];
                hm.Heights[idx] = Math.Clamp(current + (targetY - current) * w, hm.MinHeightMeters, hm.MaxHeightMeters);
                dirty.Expand(gx, gz);
            }
        }
        terrain.MarkDirty(dirty);
        history.CommitOperation(terrain);
    }

    private float ResolveFlattenTargetHeight(TerrainHeightmap hm, Vector3 worldPos, TerrainBrushSettings settings)
    {
        return settings.FlattenTarget switch
        {
            TerrainFlattenTarget.ManualHeight => settings.FlattenHeightMeters,
            TerrainFlattenTarget.Eyedropper => settings.FlattenHeightMeters,
            TerrainFlattenTarget.RegionAverage => ComputeRegionAverageHeight(hm, worldPos, settings),
            _ => hm.SampleHeight(worldPos.X, worldPos.Z) - hm.WorldOffset.Y
        };
    }

    private float ComputeRegionAverageHeight(TerrainHeightmap hm, Vector3 worldPos, TerrainBrushSettings settings)
    {
        GetBrushGridBounds(hm, worldPos, settings.RadiusMeters, out int xMin, out int xMax, out int zMin, out int zMax);
        double sum = 0;
        double wSum = 0;
        for (int gz = zMin; gz <= zMax; gz++)
        {
            for (int gx = xMin; gx <= xMax; gx++)
            {
                hm.GridToWorld(gx, gz, out float wx, out float wz);
                float w = _brush.EvaluateWeight(wx - worldPos.X, wz - worldPos.Z, settings);
                if (w <= 0.01f) continue;
                sum += hm.Heights[gz * hm.Resolution + gx] * w;
                wSum += w;
            }
        }
        return wSum > 1e-4 ? (float)(sum / wSum) : (hm.SampleHeight(worldPos.X, worldPos.Z) - hm.WorldOffset.Y);
    }

    private void ApplyDab(
        TerrainData terrain,
        TerrainSculptTool tool,
        Vector3 worldPos,
        float dt,
        TerrainBrushSettings settings,
        TerrainHistory history)
    {
        var hm = terrain.Heightmap;
        GetBrushGridBounds(hm, worldPos, settings.RadiusMeters, out int xMin, out int xMax, out int zMin, out int zMax);
        if (xMax < xMin || zMax < zMin) return;

        bool hasSelectionMask = tool != TerrainSculptTool.Select && HasActiveSelection(hm);
        var dirty = TerrainDirtyRegion.Empty;

        if (tool == TerrainSculptTool.Smooth)
        {
            ApplySmoothDab(terrain, worldPos, dt, settings, history, hasSelectionMask, xMin, xMax, zMin, zMax);
            return;
        }

        if (tool == TerrainSculptTool.ThermalErosion)
        {
            ApplyThermalErosionDab(terrain, worldPos, dt, settings, history, hasSelectionMask, xMin, xMax, zMin, zMax);
            return;
        }

        if (tool == TerrainSculptTool.HydraulicErosion)
        {
            ApplyHydraulicErosionDab(terrain, worldPos, settings, history, hasSelectionMask, xMin, xMax, zMin, zMax);
            return;
        }

        if (tool == TerrainSculptTool.Stamp && _stroke.StampAppliedThisClick)
        {
            return;
        }
        if (tool == TerrainSculptTool.Stamp)
        {
            _stroke.StampAppliedThisClick = true;
        }

        float strength = Math.Clamp(settings.Strength, 0.01f, 2f);
        float speed = Math.Max(settings.RaiseSpeedMps, 0.5f);
        float flattenTarget = _stroke.HasFlattenReference
            ? _stroke.FlattenReferenceY
            : ResolveFlattenTargetHeight(hm, worldPos, settings);

        int res = hm.Resolution;
        for (int gz = zMin; gz <= zMax; gz++)
        {
            for (int gx = xMin; gx <= xMax; gx++)
            {
                hm.GridToWorld(gx, gz, out float wx, out float wz);
                float dx = wx - worldPos.X;
                float dz = wz - worldPos.Z;
                float w = tool == TerrainSculptTool.Stamp
                    ? TerrainBrush.EvaluateStampProfile(dx, dz, settings)
                    : _brush.EvaluateWeight(dx, dz, settings);

                if (tool == TerrainSculptTool.Stamp && MathF.Abs(w) <= 1e-4f) continue;
                if (tool != TerrainSculptTool.Stamp && w <= 1e-4f) continue;

                int idx = gz * res + gx;
                if (hasSelectionMask)
                {
                    float sel = hm.SelectionMask[idx];
                    if (sel <= 1e-3f) continue;
                    w *= sel;
                }

                if (tool == TerrainSculptTool.Select)
                {
                    float curSel = hm.SelectionMask[idx];
                    float stepSel = Math.Clamp(w * strength * Math.Max(dt * 8f, 0.25f), 0f, 1f);
                    hm.SelectionMask[idx] = settings.InvertMask
                        ? Math.Clamp(curSel - stepSel, 0f, 1f)
                        : Math.Clamp(MathF.Max(curSel, stepSel), 0f, 1f);
                    continue;
                }

                history.RecordSampleBeforeWrite(hm, gx, gz);
                float h = hm.Heights[idx];
                float newH = h;

                switch (tool)
                {
                    case TerrainSculptTool.Sculpt:
                        newH = h + speed * strength * dt * w;
                        break;

                    case TerrainSculptTool.Lower:
                        newH = h - speed * strength * dt * w;
                        break;

                    case TerrainSculptTool.Flatten:
                    {
                        float delta = flattenTarget - h;
                        bool allow = settings.FlattenMode switch
                        {
                            TerrainFlattenMode.RaiseOnly => delta > 0f,
                            TerrainFlattenMode.LowerOnly => delta < 0f,
                            _ => true
                        };
                        if (allow)
                        {
                            float blend = Math.Clamp((1f - settings.FlattenSoftness * 0.65f) * strength * dt * 10f * w, 0f, 1f);
                            newH = h + delta * blend;
                        }
                        break;
                    }

                    case TerrainSculptTool.Noise:
                    {
                        float nVal = TerrainNoise.Evaluate(
                            wx, wz,
                            settings.NoiseKind,
                            settings.NoiseSeed,
                            settings.NoiseFrequency,
                            settings.NoiseOctaves,
                            settings.NoiseLacunarity,
                            settings.NoiseGain,
                            settings.NoiseWarpStrength,
                            settings.NoiseDirectionAngle);
                        newH = h + nVal * settings.NoiseAmplitude * strength * dt * 2.5f * w;
                        break;
                    }

                    case TerrainSculptTool.Terrace:
                    {
                        float stepH = Math.Max(settings.TerraceStepHeightMeters, 0.5f);
                        float q = MathF.Round(h / stepH) * stepH;
                        float localT = (h - MathF.Floor(h / stepH) * stepH) / stepH;
                        float slopeBlend = Math.Clamp(settings.TerraceSlope * 0.5f, 0f, 0.5f);
                        float rampT = Math.Clamp((localT - (0.5f - slopeBlend)) / Math.Max(slopeBlend * 2f, 0.05f), 0f, 1f);
                        float terraced = MathF.Floor(h / stepH) * stepH + rampT * stepH;
                        float target = q + (terraced - q) * Math.Clamp(settings.TerraceSoftness, 0f, 1f);
                        float blend = Math.Clamp(strength * dt * 8f * w, 0f, 1f);
                        newH = h + (target - h) * blend;
                        break;
                    }

                    case TerrainSculptTool.Restore:
                    {
                        float target = settings.RestoreMode switch
                        {
                            TerrainRestoreMode.Zero => 0f,
                            TerrainRestoreMode.CustomHeight => settings.RestoreCustomHeightMeters,
                            _ => hm.OriginalHeights[idx]
                        };
                        float blend = Math.Clamp(strength * dt * 10f * w, 0f, 1f);
                        newH = h + (target - h) * blend;
                        break;
                    }

                    case TerrainSculptTool.Stamp:
                        newH = h + w * Math.Max(Math.Min(speed, 24f) * 1.15f, 8f) * strength;
                        break;
                }

                hm.Heights[idx] = Math.Clamp(newH, hm.MinHeightMeters, hm.MaxHeightMeters);
                dirty.Expand(gx, gz);
            }
        }

        if (dirty.IsDirty)
        {
            terrain.MarkDirty(dirty);
            if (settings.AutoSmoothEnabled && (tool == TerrainSculptTool.Sculpt || tool == TerrainSculptTool.Lower))
            {
                ApplyAutoSmoothRegion(terrain, worldPos, settings, history, hasSelectionMask);
            }
        }
    }

    private void ApplyAutoSmoothRegion(
        TerrainData terrain,
        Vector3 worldPos,
        TerrainBrushSettings settings,
        TerrainHistory history,
        bool hasSelectionMask)
    {
        var hm = terrain.Heightmap;
        int res = hm.Resolution;
        float rSmooth = Math.Clamp(settings.RadiusMeters * Math.Clamp(settings.AutoSmoothRadiusScale, 0.8f, 2.0f), 1f, 350f);
        GetBrushGridBounds(hm, worldPos, rSmooth, out int xMin, out int xMax, out int zMin, out int zMax);
        if (xMax < xMin || zMax < zMin) return;

        int totalCount = hm.Heights.Length;
        if (_smoothSnapshot.Length < totalCount) _smoothSnapshot = new float[totalCount];

        int gz0 = Math.Max(1, zMin);
        int gz1 = Math.Min(res - 2, zMax);
        int gx0 = Math.Max(1, xMin);
        int gx1 = Math.Min(res - 2, xMax);
        if (gz1 < gz0 || gx1 < gx0) return;

        int rowStart = (gz0 - 1) * res;
        int sliceLen = (gz1 + 2 - (gz0 - 1)) * res;

        int iters = Math.Clamp(settings.AutoSmoothIterations, 1, 4);
        float smoothMix = Math.Clamp(settings.AutoSmoothStrength, 0.02f, 0.85f);
        float heightKeep = Math.Clamp(settings.AutoSmoothHeightPreservation, 0f, 1f);
        float detailKeep = Math.Clamp(settings.AutoSmoothDetailPreservation, 0f, 0.9f);
        var dirty = TerrainDirtyRegion.Empty;

        for (int pass = 0; pass < iters; pass++)
        {
            Array.Copy(hm.Heights, rowStart, _smoothSnapshot, rowStart, sliceLen);
            for (int gz = gz0; gz <= gz1; gz++)
            {
                for (int gx = gx0; gx <= gx1; gx++)
                {
                    hm.GridToWorld(gx, gz, out float wx, out float wz);
                    float distNorm = MathF.Sqrt((wx - worldPos.X) * (wx - worldPos.X) + (wz - worldPos.Z) * (wz - worldPos.Z)) / Math.Max(rSmooth, 0.25f);
                    if (distNorm >= 1f) continue;

                    float mask = 1f - distNorm * distNorm * (3f - 2f * distNorm);
                    int centerIdx = gz * res + gx;
                    if (hasSelectionMask)
                    {
                        float sel = hm.SelectionMask[centerIdx];
                        if (sel <= 1e-3f) continue;
                        mask *= sel;
                    }

                    // 3x3 Gaussian-weighted kernel
                    float hC = _smoothSnapshot[centerIdx];
                    float sum =
                        hC * 4f +
                        (_smoothSnapshot[centerIdx - 1] + _smoothSnapshot[centerIdx + 1] + _smoothSnapshot[centerIdx - res] + _smoothSnapshot[centerIdx + res]) * 2f +
                        (_smoothSnapshot[centerIdx - res - 1] + _smoothSnapshot[centerIdx - res + 1] + _smoothSnapshot[centerIdx + res - 1] + _smoothSnapshot[centerIdx + res + 1]);
                    float blurred = sum * (1f / 16f);
                    float target = blurred + (hC - blurred) * detailKeep;
                    float blended = hC + (target - hC) * smoothMix * mask;
                    // Preserve peak height cleanly to avoid flattening mountains excessively
                    if (hC > 0f && blended < hC)
                    {
                        blended = blurred + (hC - blurred) * Math.Max(detailKeep, heightKeep);
                        blended = hC + (blended - hC) * smoothMix * mask;
                    }

                    history.RecordSampleBeforeWrite(hm, gx, gz);
                    hm.Heights[centerIdx] = Math.Clamp(blended, hm.MinHeightMeters, hm.MaxHeightMeters);
                    dirty.Expand(gx, gz);
                }
            }
        }

        if (dirty.IsDirty)
        {
            terrain.MarkDirty(dirty);
        }
    }

    private void ApplySmoothDab(
        TerrainData terrain,
        Vector3 worldPos,
        float dt,
        TerrainBrushSettings settings,
        TerrainHistory history,
        bool hasSelectionMask,
        int xMin, int xMax, int zMin, int zMax)
    {
        var hm = terrain.Heightmap;
        int res = hm.Resolution;
        if (_smoothSnapshot.Length != res * res)
        {
            _smoothSnapshot = new float[res * res];
        }

        int halfK = settings.SmoothKernelSize >= 7 ? 3 : (settings.SmoothKernelSize >= 5 ? 2 : 1);
        int iterCount = Math.Clamp(settings.SmoothIterations, 1, 5);
        float blendStrength = Math.Clamp(settings.Strength * Math.Max(dt * 14f, 0.25f), 0.05f, 0.95f);
        float detailKeep = Math.Clamp(settings.SmoothDetailPreservation, 0f, 0.9f);
        float edgeKeep = Math.Clamp(settings.SmoothEdgePreservation, 0f, 1f);

        int padX0 = Math.Max(0, xMin - halfK);
        int padX1 = Math.Min(res - 1, xMax + halfK);
        int padZ0 = Math.Max(0, zMin - halfK);
        int padZ1 = Math.Min(res - 1, zMax + halfK);
        var dirty = TerrainDirtyRegion.Empty;

        for (int iter = 0; iter < iterCount; iter++)
        {
            for (int gz = padZ0; gz <= padZ1; gz++)
            {
                Array.Copy(hm.Heights, gz * res + padX0, _smoothSnapshot, gz * res + padX0, padX1 - padX0 + 1);
            }

            for (int gz = zMin; gz <= zMax; gz++)
            {
                for (int gx = xMin; gx <= xMax; gx++)
                {
                    hm.GridToWorld(gx, gz, out float wx, out float wz);
                    float w = _brush.EvaluateWeight(wx - worldPos.X, wz - worldPos.Z, settings);
                    if (w <= 1e-4f) continue;

                    int centerIdx = gz * res + gx;
                    if (hasSelectionMask)
                    {
                        float sel = hm.SelectionMask[centerIdx];
                        if (sel <= 1e-3f) continue;
                        w *= sel;
                    }

                    float centerH = _smoothSnapshot[centerIdx];
                    double acc = 0;
                    double wSum = 0;

                    for (int kz = -halfK; kz <= halfK; kz++)
                    {
                        int sz = Math.Clamp(gz + kz, 0, res - 1);
                        for (int kx = -halfK; kx <= halfK; kx++)
                        {
                            int sx = Math.Clamp(gx + kx, 0, res - 1);
                            float sampleH = _smoothSnapshot[sz * res + sx];
                            float spatial = MathF.Exp(-(kx * kx + kz * kz) / (2f * halfK * halfK + 0.5f));
                            float bilateral = 1f;
                            if (edgeKeep > 0.01f)
                            {
                                float diff = MathF.Abs(sampleH - centerH);
                                float sigma = Math.Max(1.0f, 12f * (1f - edgeKeep * 0.88f));
                                bilateral = MathF.Exp(-(diff * diff) / (2f * sigma * sigma));
                            }
                            float kw = spatial * bilateral;
                            acc += sampleH * kw;
                            wSum += kw;
                        }
                    }

                    if (wSum <= 1e-5) continue;
                    float blurred = (float)(acc / wSum);
                    float target = blurred + (centerH - blurred) * detailKeep;

                    history.RecordSampleBeforeWrite(hm, gx, gz);
                    hm.Heights[centerIdx] = Math.Clamp(centerH + (target - centerH) * blendStrength * w, hm.MinHeightMeters, hm.MaxHeightMeters);
                    dirty.Expand(gx, gz);
                }
            }
        }

        if (dirty.IsDirty) terrain.MarkDirty(dirty);
    }

    private void ApplyThermalErosionDab(
        TerrainData terrain,
        Vector3 worldPos,
        float dt,
        TerrainBrushSettings settings,
        TerrainHistory history,
        bool hasSelectionMask,
        int xMin, int xMax, int zMin, int zMax)
    {
        var hm = terrain.Heightmap;
        int res = hm.Resolution;
        float tanTalus = MathF.Tan(Math.Clamp(settings.ErosionCriticalSlopeDeg, 10f, 75f) * (MathF.PI / 180f));
        float talusX = tanTalus * hm.StepX;
        float talusZ = tanTalus * hm.StepZ;
        float rate = Math.Clamp((1f - settings.ErosionHardness * 0.8f) * settings.Strength * Math.Max(dt * 12f, 0.3f), 0.05f, 0.5f);
        var dirty = TerrainDirtyRegion.Empty;

        int[] dx = { -1, 1, 0, 0 };
        int[] dz = { 0, 0, -1, 1 };

        for (int gz = Math.Max(1, zMin); gz <= Math.Min(res - 2, zMax); gz++)
        {
            for (int gx = Math.Max(1, xMin); gx <= Math.Min(res - 2, xMax); gx++)
            {
                hm.GridToWorld(gx, gz, out float wx, out float wz);
                float w = _brush.EvaluateWeight(wx - worldPos.X, wz - worldPos.Z, settings);
                if (w <= 1e-4f) continue;

                int idx = gz * res + gx;
                if (hasSelectionMask)
                {
                    float sel = hm.SelectionMask[idx];
                    if (sel <= 1e-3f) continue;
                    w *= sel;
                }

                float h = hm.Heights[idx];
                float maxExcess = 0f;
                int bestNeighbor = -1;

                for (int k = 0; k < 4; k++)
                {
                    int nx = gx + dx[k];
                    int nz = gz + dz[k];
                    int nIdx = nz * res + nx;
                    float talus = k < 2 ? talusX : talusZ;
                    float diff = h - hm.Heights[nIdx];
                    float excess = diff - talus;
                    if (excess > maxExcess)
                    {
                        maxExcess = excess;
                        bestNeighbor = nIdx;
                    }
                }

                if (bestNeighbor >= 0 && maxExcess > 0.01f)
                {
                    int nGx = bestNeighbor % res;
                    int nGz = bestNeighbor / res;
                    history.RecordSampleBeforeWrite(hm, gx, gz);
                    history.RecordSampleBeforeWrite(hm, nGx, nGz);

                    float move = maxExcess * 0.45f * rate * w;
                    hm.Heights[idx] -= move;
                    hm.Heights[bestNeighbor] += move;
                    hm.ErosionFlow[bestNeighbor] = Math.Clamp(hm.ErosionFlow[bestNeighbor] + move * 0.2f, 0f, 10f);
                    dirty.Expand(gx, gz);
                    dirty.Expand(nGx, nGz);
                }
            }
        }

        if (dirty.IsDirty) terrain.MarkDirty(dirty);
    }

    private void ApplyHydraulicErosionDab(
        TerrainData terrain,
        Vector3 worldPos,
        TerrainBrushSettings settings,
        TerrainHistory history,
        bool hasSelectionMask,
        int xMin, int xMax, int zMin, int zMax)
    {
        int droplets = Math.Clamp(settings.ErosionIterations / 40, 80, 600);
        SimulateHydraulicDroplets(terrain, xMin, xMax, zMin, zMax, droplets, settings, history, hasSelectionMask, worldPos, useBrushMask: true, cancellationToken: CancellationToken.None, progress: null);
    }

    public Task<TerrainUndoCommand?> RunHydraulicErosionAsync(
        TerrainData terrain,
        TerrainBrushSettings settings,
        TerrainHistory history,
        bool onlySelected,
        IProgress<float>? progress,
        CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            var hm = terrain.Heightmap;
            bool useSel = onlySelected && HasActiveSelection(hm);
            int xMin = 1, zMin = 1, xMax = hm.Resolution - 2, zMax = hm.Resolution - 2;
            int droplets = Math.Clamp(settings.ErosionIterations, 1000, 120000);

            history.BeginOperation("Erosão Hidráulica Global");
            SimulateHydraulicDroplets(terrain, xMin, xMax, zMin, zMax, droplets, settings, history, useSel, Vector3.Zero, useBrushMask: false, cancellationToken, progress);
            if (cancellationToken.IsCancellationRequested)
            {
                history.CancelOperation(terrain);
                return null;
            }
            return history.CommitOperation(terrain);
        }, cancellationToken);
    }

    private void SimulateHydraulicDroplets(
        TerrainData terrain,
        int xMin, int xMax, int zMin, int zMax,
        int dropletCount,
        TerrainBrushSettings settings,
        TerrainHistory history,
        bool hasSelectionMask,
        Vector3 brushCenter,
        bool useBrushMask,
        CancellationToken cancellationToken,
        IProgress<float>? progress)
    {
        var hm = terrain.Heightmap;
        int res = hm.Resolution;
        if (xMax <= xMin + 1 || zMax <= zMin + 1) return;

        var rng = new Random(settings.NoiseSeed ^ dropletCount);
        float inertia = 0.08f;
        float minSlope = 0.01f;
        float capacityFactor = Math.Clamp(settings.ErosionSedimentCapacity, 0.5f, 16f);
        float erodeSpeed = Math.Clamp((1f - settings.ErosionHardness * 0.8f) * 0.35f * settings.Strength, 0.02f, 0.65f);
        float depositSpeed = Math.Clamp(settings.ErosionDeposition, 0.05f, 0.85f);
        float evaporateSpeed = Math.Clamp(settings.ErosionEvaporation, 0.005f, 0.25f);
        float gravity = 4.0f;
        int maxSteps = 42;
        var dirty = TerrainDirtyRegion.Empty;

        for (int d = 0; d < dropletCount; d++)
        {
            if ((d & 255) == 0)
            {
                if (cancellationToken.IsCancellationRequested) break;
                progress?.Report((float)d / dropletCount);
            }

            float px = xMin + (float)rng.NextDouble() * (xMax - xMin);
            float pz = zMin + (float)rng.NextDouble() * (zMax - zMin);

            if (useBrushMask)
            {
                hm.GridToWorld((int)px, (int)pz, out float wx, out float wz);
                if (_brush.EvaluateWeight(wx - brushCenter.X, wz - brushCenter.Z, settings) < 0.05f)
                {
                    continue;
                }
            }

            float dirX = 0f, dirZ = 0f;
            float speed = 1f;
            float water = Math.Clamp(settings.ErosionRain, 0.2f, 3f);
            float sediment = 0f;

            for (int step = 0; step < maxSteps; step++)
            {
                int ix = Math.Clamp((int)px, 1, res - 3);
                int iz = Math.Clamp((int)pz, 1, res - 3);
                float fx = px - ix;
                float fz = pz - iz;

                int i00 = iz * res + ix;
                float h00 = hm.Heights[i00];
                float h10 = hm.Heights[i00 + 1];
                float h01 = hm.Heights[i00 + res];
                float h11 = hm.Heights[i00 + res + 1];

                float gradX = (h10 - h00) * (1f - fz) + (h11 - h01) * fz;
                float gradZ = (h01 - h00) * (1f - fx) + (h11 - h10) * fx;
                float oldH = (h00 * (1f - fx) + h10 * fx) * (1f - fz) + (h01 * (1f - fx) + h11 * fx) * fz;

                dirX = dirX * inertia - gradX * (1f - inertia);
                dirZ = dirZ * inertia - gradZ * (1f - inertia);
                float len = MathF.Sqrt(dirX * dirX + dirZ * dirZ);
                if (len > 1e-5f)
                {
                    dirX /= len;
                    dirZ /= len;
                }

                px += dirX;
                pz += dirZ;
                if (px < 1f || px >= res - 2f || pz < 1f || pz >= res - 2f) break;

                int nx = (int)px;
                int nz = (int)pz;
                float nfx = px - nx;
                float nfz = pz - nz;
                int ni00 = nz * res + nx;
                float newH =
                    (hm.Heights[ni00] * (1f - nfx) + hm.Heights[ni00 + 1] * nfx) * (1f - nfz) +
                    (hm.Heights[ni00 + res] * (1f - nfx) + hm.Heights[ni00 + res + 1] * nfx) * nfz;

                float deltaH = newH - oldH;
                float capacity = MathF.Max(-deltaH, minSlope) * speed * water * capacityFactor;

                float selScale = hasSelectionMask ? hm.SelectionMask[i00] : 1f;
                if (selScale <= 0.01f) break;

                history.RecordSampleBeforeWrite(hm, ix, iz);
                history.RecordSampleBeforeWrite(hm, ix + 1, iz);
                history.RecordSampleBeforeWrite(hm, ix, iz + 1);
                history.RecordSampleBeforeWrite(hm, ix + 1, iz + 1);

                if (sediment > capacity || deltaH > 0f)
                {
                    float dep = (deltaH > 0f ? MathF.Min(deltaH, sediment) : (sediment - capacity) * depositSpeed) * selScale;
                    sediment -= dep;
                    hm.Heights[i00] += dep * (1f - fx) * (1f - fz);
                    hm.Heights[i00 + 1] += dep * fx * (1f - fz);
                    hm.Heights[i00 + res] += dep * (1f - fx) * fz;
                    hm.Heights[i00 + res + 1] += dep * fx * fz;
                    hm.ErosionFlow[i00] = Math.Clamp(hm.ErosionFlow[i00] + water * 0.08f, 0f, 10f);
                }
                else
                {
                    float erode = MathF.Min((capacity - sediment) * erodeSpeed, -deltaH + 0.05f) * 0.45f * selScale;
                    sediment += erode;
                    hm.Heights[i00] -= erode * (1f - fx) * (1f - fz);
                    hm.Heights[i00 + 1] -= erode * fx * (1f - fz);
                    hm.Heights[i00 + res] -= erode * (1f - fx) * fz;
                    hm.Heights[i00 + res + 1] -= erode * fx * fz;
                    hm.ErosionFlow[i00] = Math.Clamp(hm.ErosionFlow[i00] + erode * 0.6f, 0f, 10f);
                }

                dirty.ExpandRect(ix, iz, ix + 1, iz + 1);
                speed = MathF.Sqrt(MathF.Max(speed * speed + MathF.Max(-deltaH, 0f) * gravity, 0.05f));
                water *= 1f - evaporateSpeed;
                if (water < 0.02f) break;
            }
        }

        progress?.Report(1f);
        if (dirty.IsDirty) terrain.MarkDirty(dirty);
    }

    public void SelectRegionShape(TerrainData terrain, Vector3 centerWorld, float halfExtentX, float halfExtentZ, bool circular, bool addOrReplace = true)
    {
        var hm = terrain.Heightmap;
        if (!addOrReplace)
        {
            Array.Clear(hm.SelectionMask);
        }

        hm.WorldToGridFloat(centerWorld.X - halfExtentX, centerWorld.Z - halfExtentZ, out float gx0, out float gz0);
        hm.WorldToGridFloat(centerWorld.X + halfExtentX, centerWorld.Z + halfExtentZ, out float gx1, out float gz1);
        int xMin = Math.Clamp((int)MathF.Floor(gx0), 0, hm.Resolution - 1);
        int xMax = Math.Clamp((int)MathF.Ceiling(gx1), 0, hm.Resolution - 1);
        int zMin = Math.Clamp((int)MathF.Floor(gz0), 0, hm.Resolution - 1);
        int zMax = Math.Clamp((int)MathF.Ceiling(gz1), 0, hm.Resolution - 1);

        for (int gz = zMin; gz <= zMax; gz++)
        {
            for (int gx = xMin; gx <= xMax; gx++)
            {
                hm.GridToWorld(gx, gz, out float wx, out float wz);
                float nx = (wx - centerWorld.X) / Math.Max(halfExtentX, 0.5f);
                float nz = (wz - centerWorld.Z) / Math.Max(halfExtentZ, 0.5f);
                float r = circular ? MathF.Sqrt(nx * nx + nz * nz) : MathF.Max(MathF.Abs(nx), MathF.Abs(nz));
                if (r <= 1f)
                {
                    float feather = r < 0.85f ? 1f : Math.Clamp((1f - r) / 0.15f, 0f, 1f);
                    hm.SelectionMask[gz * hm.Resolution + gx] = MathF.Max(hm.SelectionMask[gz * hm.Resolution + gx], feather);
                }
            }
        }
    }

    public void InvertSelection(TerrainData terrain)
    {
        var sel = terrain.Heightmap.SelectionMask;
        for (int i = 0; i < sel.Length; i++)
        {
            sel[i] = 1f - sel[i];
        }
    }

    public void ClearSelection(TerrainData terrain)
    {
        Array.Clear(terrain.Heightmap.SelectionMask);
    }

    public int CopySelectedPatch(TerrainData terrain)
    {
        var hm = terrain.Heightmap;
        int res = hm.Resolution;
        int minX = res, minZ = res, maxX = -1, maxZ = -1;
        for (int z = 0; z < res; z++)
        {
            for (int x = 0; x < res; x++)
            {
                if (hm.SelectionMask[z * res + x] > 0.05f)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (z < minZ) minZ = z;
                    if (z > maxZ) maxZ = z;
                }
            }
        }
        if (maxX < minX) return 0;

        int pw = maxX - minX + 1;
        int ph = maxZ - minZ + 1;
        var patch = new float[pw * ph];
        for (int pz = 0; pz < ph; pz++)
        {
            for (int px = 0; px < pw; px++)
            {
                patch[pz * pw + px] = hm.Heights[(minZ + pz) * res + (minX + px)];
            }
        }
        hm.CopiedPatchHeights = patch;
        hm.CopiedPatchWidth = pw;
        hm.CopiedPatchHeight = ph;
        return pw * ph;
    }

    public TerrainUndoCommand? PasteSelectedPatch(TerrainData terrain, Vector3 targetWorld, TerrainHistory history)
    {
        var hm = terrain.Heightmap;
        if (hm.CopiedPatchHeights is null || hm.CopiedPatchWidth <= 0 || hm.CopiedPatchHeight <= 0) return null;

        hm.WorldToGridFloat(targetWorld.X, targetWorld.Z, out float cgx, out float cgz);
        int startX = (int)MathF.Round(cgx) - hm.CopiedPatchWidth / 2;
        int startZ = (int)MathF.Round(cgz) - hm.CopiedPatchHeight / 2;

        history.BeginOperation("Colar Região Copiada");
        var dirty = TerrainDirtyRegion.Empty;
        for (int pz = 0; pz < hm.CopiedPatchHeight; pz++)
        {
            int gz = startZ + pz;
            if (gz < 0 || gz >= hm.Resolution) continue;
            for (int px = 0; px < hm.CopiedPatchWidth; px++)
            {
                int gx = startX + px;
                if (gx < 0 || gx >= hm.Resolution) continue;

                float u = (float)px / Math.Max(hm.CopiedPatchWidth - 1, 1) * 2f - 1f;
                float v = (float)pz / Math.Max(hm.CopiedPatchHeight - 1, 1) * 2f - 1f;
                float edge = 1f - Math.Clamp((MathF.Max(MathF.Abs(u), MathF.Abs(v)) - 0.8f) / 0.2f, 0f, 1f);
                if (edge <= 1e-3f) continue;

                history.RecordSampleBeforeWrite(hm, gx, gz);
                int dst = gz * hm.Resolution + gx;
                hm.Heights[dst] = Math.Clamp(hm.Heights[dst] + (hm.CopiedPatchHeights[pz * hm.CopiedPatchWidth + px] - hm.Heights[dst]) * edge, hm.MinHeightMeters, hm.MaxHeightMeters);
                dirty.Expand(gx, gz);
            }
        }
        terrain.MarkDirty(dirty);
        return history.CommitOperation(terrain);
    }

    public TerrainUndoCommand? ModifySelectedHeights(TerrainData terrain, float deltaMeters, TerrainHistory history)
    {
        var hm = terrain.Heightmap;
        int res = hm.Resolution;
        history.BeginOperation(deltaMeters >= 0 ? "Elevar Seleção" : "Rebaixar Seleção");
        var dirty = TerrainDirtyRegion.Empty;
        for (int z = 0; z < res; z++)
        {
            for (int x = 0; x < res; x++)
            {
                float w = hm.SelectionMask[z * res + x];
                if (w <= 0.02f) continue;
                history.RecordSampleBeforeWrite(hm, x, z);
                int idx = z * res + x;
                hm.Heights[idx] = Math.Clamp(hm.Heights[idx] + deltaMeters * w, hm.MinHeightMeters, hm.MaxHeightMeters);
                dirty.Expand(x, z);
            }
        }
        terrain.MarkDirty(dirty);
        return history.CommitOperation(terrain);
    }

    public TerrainUndoCommand? RestoreSelectedOrAll(TerrainData terrain, TerrainRestoreMode mode, float customHeight, bool onlySelected, TerrainHistory history)
    {
        var hm = terrain.Heightmap;
        int res = hm.Resolution;
        bool useSel = onlySelected && HasActiveSelection(hm);
        history.BeginOperation(useSel ? "Restaurar Seleção" : "Restaurar Terreno");
        var dirty = TerrainDirtyRegion.Empty;

        for (int z = 0; z < res; z++)
        {
            for (int x = 0; x < res; x++)
            {
                int idx = z * res + x;
                float w = useSel ? hm.SelectionMask[idx] : 1f;
                if (w <= 0.02f) continue;
                float target = mode switch
                {
                    TerrainRestoreMode.Zero => 0f,
                    TerrainRestoreMode.CustomHeight => customHeight,
                    _ => hm.OriginalHeights[idx]
                };
                if (MathF.Abs(hm.Heights[idx] - target) > 1e-4f)
                {
                    history.RecordSampleBeforeWrite(hm, x, z);
                    hm.Heights[idx] = hm.Heights[idx] + (target - hm.Heights[idx]) * w;
                    dirty.Expand(x, z);
                }
            }
        }
        terrain.MarkDirty(dirty);
        return history.CommitOperation(terrain);
    }

    public TerrainUndoCommand? GenerateProceduralRelief(
        TerrainData terrain,
        TerrainProceduralPreset preset,
        float scaleAmplitude,
        float frequency,
        int seed,
        int octaves,
        bool addToExisting,
        bool captureAsOriginal,
        TerrainHistory? history,
        float roughness = 0.5f,
        bool applyThermalPass = true)
    {
        var hm = terrain.Heightmap;
        int res = hm.Resolution;
        history?.BeginOperation($"Gerar Relevo ({preset})");

        if (history is not null)
        {
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                    history.RecordSampleBeforeWrite(hm, x, z);
        }

        var generated = TerrainNoise.GenerateReliefHeights(
            hm,
            preset,
            seed,
            scaleAmplitude,
            frequency,
            scale: 1.0f,
            roughness: roughness,
            octaves: octaves,
            applyThermalPass: applyThermalPass);

        for (int i = 0; i < generated.Length; i++)
        {
            hm.Heights[i] = addToExisting
                ? Math.Clamp(hm.Heights[i] + generated[i], hm.MinHeightMeters, hm.MaxHeightMeters)
                : Math.Clamp(generated[i], hm.MinHeightMeters, hm.MaxHeightMeters);
        }

        if (captureAsOriginal)
        {
            hm.CaptureAsOriginal();
        }
        terrain.MarkAllDirty();
        return history?.CommitOperation(terrain);
    }

    private static void GetBrushGridBounds(TerrainHeightmap hm, Vector3 worldPos, float radiusMeters, out int xMin, out int xMax, out int zMin, out int zMax)
    {
        float r = Math.Max(radiusMeters * 1.6f, 1f);
        hm.WorldToGridFloat(worldPos.X - r, worldPos.Z - r, out float gx0, out float gz0);
        hm.WorldToGridFloat(worldPos.X + r, worldPos.Z + r, out float gx1, out float gz1);
        xMin = Math.Clamp((int)MathF.Floor(gx0), 0, hm.Resolution - 1);
        xMax = Math.Clamp((int)MathF.Ceiling(gx1), 0, hm.Resolution - 1);
        zMin = Math.Clamp((int)MathF.Floor(gz0), 0, hm.Resolution - 1);
        zMax = Math.Clamp((int)MathF.Ceiling(gz1), 0, hm.Resolution - 1);
    }
}
