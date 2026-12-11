using System.Numerics;
using Engine.Graphics;
using Engine.Mathematics;
using Engine.Scene;

namespace Engine.Editor.Bridge;

public enum GizmoHandle
{
    None,
    AxisX,
    AxisY,
    AxisZ,
    PlaneXY,
    PlaneXZ,
    PlaneYZ,
    CenterFree
}

public enum FogPlacementMode
{
    None,
    ClickPlace,
    AreaDrag
}

public sealed class ViewportEditorState
{
    public GizmoMode GizmoMode { get; set; } = GizmoMode.Translate;
    public GizmoSpace GizmoSpace { get; set; } = GizmoSpace.World;
    public bool ShowFogBounds { get; set; } = true;
    public bool SnapEnabled { get; set; } = false;
    public float PositionSnapMeters { get; set; } = 1.0f;
    public float RotationSnapDegrees { get; set; } = 15.0f;
    public float ScaleSnap { get; set; } = 0.25f;

    public FogPlacementMode PlacementMode { get; set; } = FogPlacementMode.None;
    public FogVolumeKind PendingFogKind { get; set; } = FogVolumeKind.Local;
    public FogVolumeShape PendingFogShape { get; set; } = FogVolumeShape.Box;
    public bool IsDraggingArea { get; set; }
    public Vector3 DragStartWorld { get; set; }
    public Vector3 PreviewWorldPos { get; set; }
    public float PreviewWidthMeters { get; set; } = 24f;
    public float PreviewLengthMeters { get; set; } = 24f;
    public float PreviewHeightMeters { get; set; } = 10f;
}

public sealed class ViewportGizmoController
{
    public ViewportEditorState State { get; } = new();

    private GizmoHandle _hoveredHandle = GizmoHandle.None;
    private GizmoHandle _activeHandle = GizmoHandle.None;
    private bool _isDraggingGizmo;
    private Vector3 _dragOriginPos;
    private Vector3 _dragOriginRot;
    private Vector3 _dragOriginScale;
    private Vector3 _dragStartHitPoint;
    private Vector3 _dragAxisDir;
    private Vector3 _dragPlaneNormal;
    private float _dragStartAngle;

    public bool IsInteracting => _isDraggingGizmo || State.PlacementMode != FogPlacementMode.None;

    public static void BuildRayFromScreen(
        float localX,
        float localY,
        float viewportW,
        float viewportH,
        Matrix4x4 view,
        Matrix4x4 proj,
        Vector3 cameraPos,
        out Vector3 rayOrigin,
        out Vector3 rayDir)
    {
        float w = MathF.Max(viewportW, 1f);
        float h = MathF.Max(viewportH, 1f);
        float ndcX = (localX / w) * 2f - 1f;
        float ndcY = 1f - (localY / h) * 2f;

        var viewProj = view * proj;
        Matrix4x4.Invert(viewProj, out var invVp);

        // Unproject near (z=0 -> nearPlane) and mid-depth (z=0.98 -> ~12m) points to avoid far-plane float32 precision loss
        var nearClip = Vector4.Transform(new Vector4(ndcX, ndcY, 0.0f, 1.0f), invVp);
        var midClip = Vector4.Transform(new Vector4(ndcX, ndcY, 0.98f, 1.0f), invVp);

        float nw = MathF.Abs(nearClip.W) > 1e-7f ? nearClip.W : 1f;
        float mw = MathF.Abs(midClip.W) > 1e-7f ? midClip.W : 1f;
        var nearWorld = new Vector3(nearClip.X / nw, nearClip.Y / nw, nearClip.Z / nw);
        var midWorld = new Vector3(midClip.X / mw, midClip.Y / mw, midClip.Z / mw);

        rayOrigin = cameraPos;
        var dir = midWorld - nearWorld;
        rayDir = dir.LengthSquared() > 1e-10f ? Vector3.Normalize(dir) : Vector3.Normalize(midWorld - cameraPos);
    }

    public static bool ProjectWorldToScreen(
        Vector3 worldPos,
        Matrix4x4 viewProj,
        float viewportW,
        float viewportH,
        out float screenX,
        out float screenY,
        out float ndcX,
        out float ndcY)
    {
        var clip = Vector4.Transform(new Vector4(worldPos, 1f), viewProj);
        if (clip.W <= 1e-5f)
        {
            screenX = 0f;
            screenY = 0f;
            ndcX = 0f;
            ndcY = 0f;
            return false;
        }
        ndcX = clip.X / clip.W;
        ndcY = clip.Y / clip.W;
        screenX = (ndcX * 0.5f + 0.5f) * MathF.Max(viewportW, 1f);
        screenY = (0.5f - ndcY * 0.5f) * MathF.Max(viewportH, 1f);
        return true;
    }

    public static bool IntersectHorizontalPlane(Vector3 rayOrigin, Vector3 rayDir, float planeY, out Vector3 hit)
    {
        if (MathF.Abs(rayDir.Y) < 1e-4f)
        {
            hit = rayOrigin + rayDir * 40f;
            hit.Y = planeY;
            return false;
        }
        float t = (planeY - rayOrigin.Y) / rayDir.Y;
        if (t < 0.1f || t > 4000f)
        {
            hit = rayOrigin + rayDir * 60f;
            hit.Y = planeY;
            return false;
        }
        hit = rayOrigin + rayDir * t;
        return true;
    }

    public static (Vector3 AxisX, Vector3 AxisY, Vector3 AxisZ) GetEntityAxes(SceneEntity entity, GizmoSpace space)
    {
        if (space == GizmoSpace.World)
        {
            return (Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
        }

        float rx = CoordinateSystem.DegreesToRadians(entity.Transform.Rotation.X);
        float ry = CoordinateSystem.DegreesToRadians(entity.Transform.Rotation.Y);
        float rz = CoordinateSystem.DegreesToRadians(entity.Transform.Rotation.Z);
        var rotMat = Matrix4x4.CreateFromYawPitchRoll(ry, rx, rz);
        return (
            Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitX, rotMat)),
            Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY, rotMat)),
            Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, rotMat))
        );
    }

    public static Vector3 GetVolumeHalfExtents(SceneEntity entity)
    {
        if (entity.FogVolume is not null)
        {
            var f = entity.FogVolume;
            return new Vector3(
                MathF.Max(0.25f, f.WidthMeters * 0.5f * MathF.Max(0.05f, entity.Transform.Scale.X)),
                MathF.Max(0.25f, f.HeightMeters * 0.5f * MathF.Max(0.05f, entity.Transform.Scale.Y)),
                MathF.Max(0.25f, f.LengthMeters * 0.5f * MathF.Max(0.05f, entity.Transform.Scale.Z)));
        }
        return Vector3.Max(entity.Transform.Scale * 0.5f, new Vector3(0.25f));
    }

    public static Vector3 GetVolumeWorldCenter(SceneEntity entity)
    {
        if (entity.FogVolume is not null)
        {
            var f = entity.FogVolume;
            float baseY = f.Kind == FogVolumeKind.Global || f.Kind == FogVolumeKind.Height
                ? f.BaseHeightMeters + f.HeightMeters * 0.5f * MathF.Max(0.05f, entity.Transform.Scale.Y)
                : entity.Transform.Position.Y + f.HeightOffsetMeters;
            return new Vector3(entity.Transform.Position.X, baseY, entity.Transform.Position.Z);
        }
        return entity.Transform.Position;
    }

    public GizmoHandle HitTestGizmo(
        Vector3 rayOrigin,
        Vector3 rayDir,
        Vector3 cameraPos,
        SceneEntity? selected)
    {
        if (selected is null || State.GizmoMode == GizmoMode.Select) return GizmoHandle.None;
        if (selected.Kind is EntityKind.Folder or EntityKind.Atmosphere or EntityKind.SkyLight or EntityKind.VolumetricClouds or EntityKind.VolumetricLighting or EntityKind.PostProcessing)
            return GizmoHandle.None;

        var center = GetVolumeWorldCenter(selected);
        float camDist = Vector3.Distance(cameraPos, center);
        float gSize = Math.Clamp(camDist * 0.14f, 1.8f, 45f);
        var (ax, ay, az) = GetEntityAxes(selected, State.GizmoSpace);

        // Center uniform sphere/cube hit
        float centerDist = DistanceRayToPoint(rayOrigin, rayDir, center);
        if (centerDist < gSize * 0.14f) return GizmoHandle.CenterFree;

        if (State.GizmoMode == GizmoMode.Rotate)
        {
            float ringRad = gSize * 0.92f;
            float tol = gSize * 0.14f;
            float best = float.MaxValue;
            var hit = GizmoHandle.None;

            void CheckRing(Vector3 normal, GizmoHandle handle)
            {
                if (IntersectPlaneWithNormal(rayOrigin, rayDir, center, normal, out var p))
                {
                    float radialErr = MathF.Abs(Vector3.Distance(p, center) - ringRad);
                    float d = Vector3.Distance(p, rayOrigin);
                    if (radialErr < tol && d < best)
                    {
                        best = d;
                        hit = handle;
                    }
                }
            }

            CheckRing(ax, GizmoHandle.AxisX);
            CheckRing(ay, GizmoHandle.AxisY);
            CheckRing(az, GizmoHandle.AxisZ);
            return hit;
        }

        // Plane quads (Translate mode)
        if (State.GizmoMode == GizmoMode.Translate)
        {
            float qMin = gSize * 0.18f;
            float qMax = gSize * 0.42f;
            if (CheckPlaneQuad(rayOrigin, rayDir, center, ax, ay, az, qMin, qMax)) return GizmoHandle.PlaneXY;
            if (CheckPlaneQuad(rayOrigin, rayDir, center, ax, az, ay, qMin, qMax)) return GizmoHandle.PlaneXZ;
            if (CheckPlaneQuad(rayOrigin, rayDir, center, ay, az, ax, qMin, qMax)) return GizmoHandle.PlaneYZ;
        }

        // Axis segments (Translate / Scale)
        float axisTol = gSize * 0.11f;
        float dx = DistanceRayToSegment(rayOrigin, rayDir, center, center + ax * gSize);
        float dy = DistanceRayToSegment(rayOrigin, rayDir, center, center + ay * gSize);
        float dz = DistanceRayToSegment(rayOrigin, rayDir, center, center + az * gSize);

        float minD = MathF.Min(dx, MathF.Min(dy, dz));
        if (minD > axisTol) return GizmoHandle.None;
        if (minD == dx) return GizmoHandle.AxisX;
        if (minD == dy) return GizmoHandle.AxisY;
        return GizmoHandle.AxisZ;
    }

    public static string? PickEntityByRay(Vector3 rayOrigin, Vector3 rayDir, IEnumerable<SceneEntity> entities)
    {
        string? bestId = null;
        float bestT = float.MaxValue;

        foreach (var e in entities)
        {
            if (!e.Visible) continue;
            if (e.Kind is not EntityKind.FogVolume and not EntityKind.Primitive) continue;

            // Global/Height fog volumes cover huge regions; prioritize Local/Ground/Primitive volumes unless clicked near their bounds
            if (e.Kind == EntityKind.FogVolume && e.FogVolume is { Kind: FogVolumeKind.Global or FogVolumeKind.Height })
                continue;

            var center = GetVolumeWorldCenter(e);
            var he = GetVolumeHalfExtents(e);
            var mat = CoordinateSystem.CreateTransformMatrix(center, e.Transform.Rotation, Vector3.One);
            if (!Matrix4x4.Invert(mat, out var invMat)) continue;

            var localOrigin = Vector3.Transform(rayOrigin, invMat);
            var localDir = Vector3.Normalize(Vector3.TransformNormal(rayDir, invMat));

            if (IntersectRayAabb(localOrigin, localDir, -he, he, out float t) && t > 0.1f && t < bestT)
            {
                bestT = t;
                bestId = e.Id;
            }
        }

        return bestId;
    }

    public bool BeginGizmoDrag(
        Vector3 rayOrigin,
        Vector3 rayDir,
        Vector3 cameraPos,
        Vector3 cameraForward,
        SceneEntity selected)
    {
        var handle = HitTestGizmo(rayOrigin, rayDir, cameraPos, selected);
        if (handle == GizmoHandle.None) return false;

        _activeHandle = handle;
        _isDraggingGizmo = true;
        _dragOriginPos = selected.Transform.Position;
        _dragOriginRot = selected.Transform.Rotation;
        _dragOriginScale = selected.Transform.Scale;

        var center = GetVolumeWorldCenter(selected);
        var (ax, ay, az) = GetEntityAxes(selected, State.GizmoSpace);

        _dragAxisDir = handle switch
        {
            GizmoHandle.AxisX => ax,
            GizmoHandle.AxisY => ay,
            GizmoHandle.AxisZ => az,
            _ => Vector3.UnitY
        };

        if (State.GizmoMode == GizmoMode.Rotate)
        {
            _dragPlaneNormal = _dragAxisDir;
            IntersectPlaneWithNormal(rayOrigin, rayDir, center, _dragPlaneNormal, out _dragStartHitPoint);
            _dragStartAngle = ComputeSignedAngleOnPlane(_dragStartHitPoint - center, _dragPlaneNormal);
        }
        else if (handle is GizmoHandle.PlaneXY or GizmoHandle.PlaneXZ or GizmoHandle.PlaneYZ or GizmoHandle.CenterFree)
        {
            _dragPlaneNormal = handle switch
            {
                GizmoHandle.PlaneXY => az,
                GizmoHandle.PlaneXZ => ay,
                GizmoHandle.PlaneYZ => ax,
                _ => Vector3.Normalize(cameraForward)
            };
            IntersectPlaneWithNormal(rayOrigin, rayDir, center, _dragPlaneNormal, out _dragStartHitPoint);
        }
        else
        {
            // Plane containing axis and facing camera
            var side = Vector3.Cross(_dragAxisDir, cameraPos - center);
            _dragPlaneNormal = side.LengthSquared() > 1e-5f
                ? Vector3.Normalize(Vector3.Cross(_dragAxisDir, side))
                : Vector3.Normalize(cameraPos - center);
            IntersectPlaneWithNormal(rayOrigin, rayDir, center, _dragPlaneNormal, out _dragStartHitPoint);
        }

        return true;
    }

    public bool UpdateHover(Vector3 rayOrigin, Vector3 rayDir, Vector3 cameraPos, SceneEntity? selected)
    {
        if (_isDraggingGizmo) return false;
        var next = HitTestGizmo(rayOrigin, rayDir, cameraPos, selected);
        if (next != _hoveredHandle)
        {
            _hoveredHandle = next;
            return true;
        }
        return false;
    }

    public bool UpdateGizmoDrag(Vector3 rayOrigin, Vector3 rayDir, SceneEntity selected)
    {
        if (!_isDraggingGizmo || _activeHandle == GizmoHandle.None) return false;

        var center = GetVolumeWorldCenter(selected);
        if (!IntersectPlaneWithNormal(rayOrigin, rayDir, center, _dragPlaneNormal, out var hitPoint))
        {
            return false;
        }

        if (State.GizmoMode == GizmoMode.Translate)
        {
            var delta = hitPoint - _dragStartHitPoint;
            if (_activeHandle is GizmoHandle.AxisX or GizmoHandle.AxisY or GizmoHandle.AxisZ)
            {
                float projLen = Vector3.Dot(delta, _dragAxisDir);
                delta = _dragAxisDir * projLen;
            }
            var target = _dragOriginPos + delta;
            if (State.SnapEnabled && State.PositionSnapMeters > 0.01f)
            {
                float s = State.PositionSnapMeters;
                target = new Vector3(
                    MathF.Round(target.X / s) * s,
                    MathF.Round(target.Y / s) * s,
                    MathF.Round(target.Z / s) * s);
            }
            selected.Transform.Position = target;
            return true;
        }

        if (State.GizmoMode == GizmoMode.Rotate)
        {
            float angleNow = ComputeSignedAngleOnPlane(hitPoint - center, _dragPlaneNormal);
            float deltaDeg = CoordinateSystem.RadiansToDegrees(angleNow - _dragStartAngle);
            if (State.SnapEnabled && State.RotationSnapDegrees > 0.5f)
            {
                deltaDeg = MathF.Round(deltaDeg / State.RotationSnapDegrees) * State.RotationSnapDegrees;
            }
            var rot = _dragOriginRot;
            switch (_activeHandle)
            {
                case GizmoHandle.AxisX: rot.X += deltaDeg; break;
                case GizmoHandle.AxisY: rot.Y += deltaDeg; break;
                case GizmoHandle.AxisZ: rot.Z += deltaDeg; break;
            }
            selected.Transform.Rotation = rot;
            return true;
        }

        if (State.GizmoMode == GizmoMode.Scale)
        {
            var delta = hitPoint - _dragStartHitPoint;
            var scale = _dragOriginScale;
            if (_activeHandle == GizmoHandle.CenterFree)
            {
                float factor = 1f + (delta.X + delta.Y) * 0.08f;
                factor = Math.Clamp(factor, 0.05f, 20f);
                scale = _dragOriginScale * factor;
            }
            else
            {
                float projLen = Vector3.Dot(delta, _dragAxisDir) * 0.12f;
                switch (_activeHandle)
                {
                    case GizmoHandle.AxisX: scale.X = MathF.Max(0.1f, _dragOriginScale.X + projLen); break;
                    case GizmoHandle.AxisY: scale.Y = MathF.Max(0.1f, _dragOriginScale.Y + projLen); break;
                    case GizmoHandle.AxisZ: scale.Z = MathF.Max(0.1f, _dragOriginScale.Z + projLen); break;
                }
            }
            if (State.SnapEnabled && State.ScaleSnap > 0.01f)
            {
                float s = State.ScaleSnap;
                scale = new Vector3(
                    MathF.Max(0.1f, MathF.Round(scale.X / s) * s),
                    MathF.Max(0.1f, MathF.Round(scale.Y / s) * s),
                    MathF.Max(0.1f, MathF.Round(scale.Z / s) * s));
            }
            selected.Transform.Scale = scale;
            return true;
        }

        return false;
    }

    public void EndGizmoDrag()
    {
        _isDraggingGizmo = false;
        _activeHandle = GizmoHandle.None;
    }

    public List<EditorOverlayLineVertex> BuildOverlayLines(SceneDocument scene, Vector3 cameraPos)
    {
        var lines = new List<EditorOverlayLineVertex>(1024);

        // 1. Fog Volume bounds & shape outlines
        foreach (var e in scene.Entities)
        {
            if (e.Kind != EntityKind.FogVolume || e.FogVolume is null || !e.Visible) continue;
            bool selected = scene.SelectedEntityId == e.Id;
            if (!selected && (!State.ShowFogBounds || !e.FogVolume.ShowBounds)) continue;
            if (!selected && e.FogVolume.Kind is FogVolumeKind.Global or FogVolumeKind.Height) continue;

            var center = GetVolumeWorldCenter(e);
            var he = GetVolumeHalfExtents(e);
            var mat = CoordinateSystem.CreateTransformMatrix(center, e.Transform.Rotation, Vector3.One);

            var mainColor = selected
                ? new Vector4(0.98f, 0.78f, 0.18f, 0.96f)
                : new Vector4(0.38f, 0.68f, 0.98f, 0.48f);
            var innerColor = selected
                ? new Vector4(0.22f, 0.85f, 0.95f, 0.45f)
                : new Vector4(0.35f, 0.55f, 0.80f, 0.18f);

            AddShapeWireframe(lines, e.FogVolume.Shape, mat, he, mainColor);
            if (selected)
            {
                // Inner dissipation boundary preview (showing soft fade zone)
                float edge = Math.Clamp(e.FogVolume.EdgeSoftness, 0.05f, 0.9f);
                AddShapeWireframe(lines, e.FogVolume.Shape, mat, he * MathF.Max(0.12f, 1f - edge), innerColor);
            }
        }

        // 2. Placement / Area-Drag live preview wireframe
        if (State.PlacementMode != FogPlacementMode.None)
        {
            var previewHe = new Vector3(
                State.PreviewWidthMeters * 0.5f,
                State.PreviewHeightMeters * 0.5f,
                State.PreviewLengthMeters * 0.5f);
            var previewCenter = State.PreviewWorldPos + new Vector3(0f, previewHe.Y, 0f);
            var mat = Matrix4x4.CreateTranslation(previewCenter);
            var col = new Vector4(0.20f, 0.95f, 0.62f, 0.92f);
            AddShapeWireframe(lines, State.PendingFogShape, mat, previewHe, col);
        }

        // 3. Active 3D Transform Gizmo for Selected Entity
        if (State.GizmoMode != GizmoMode.Select && !string.IsNullOrEmpty(scene.SelectedEntityId))
        {
            var sel = scene.Entities.FirstOrDefault(x => x.Id == scene.SelectedEntityId);
            if (sel is not null && sel.Kind is EntityKind.FogVolume or EntityKind.Primitive or EntityKind.Terrain)
            {
                AddGizmoLines(lines, sel, cameraPos);
            }
        }

        return lines;
    }

    private void AddGizmoLines(List<EditorOverlayLineVertex> lines, SceneEntity entity, Vector3 cameraPos)
    {
        var center = GetVolumeWorldCenter(entity);
        float dist = Vector3.Distance(cameraPos, center);
        float s = Math.Clamp(dist * 0.14f, 1.8f, 45f);
        var (ax, ay, az) = GetEntityAxes(entity, State.GizmoSpace);

        var colX = (_activeHandle == GizmoHandle.AxisX || _hoveredHandle == GizmoHandle.AxisX) ? new Vector4(1f, 0.92f, 0.25f, 1f) : new Vector4(0.95f, 0.22f, 0.24f, 1f);
        var colY = (_activeHandle == GizmoHandle.AxisY || _hoveredHandle == GizmoHandle.AxisY) ? new Vector4(1f, 0.92f, 0.25f, 1f) : new Vector4(0.22f, 0.90f, 0.35f, 1f);
        var colZ = (_activeHandle == GizmoHandle.AxisZ || _hoveredHandle == GizmoHandle.AxisZ) ? new Vector4(1f, 0.92f, 0.25f, 1f) : new Vector4(0.25f, 0.55f, 1.0f, 1f);
        var colW = (_activeHandle == GizmoHandle.CenterFree || _hoveredHandle == GizmoHandle.CenterFree) ? new Vector4(1f, 0.92f, 0.25f, 1f) : new Vector4(0.95f, 0.95f, 0.98f, 0.9f);

        if (State.GizmoMode == GizmoMode.Translate)
        {
            AddArrow(lines, center, ax, ay, s, colX);
            AddArrow(lines, center, ay, az, s, colY);
            AddArrow(lines, center, az, ax, s, colZ);

            float q0 = s * 0.18f, q1 = s * 0.42f;
            AddQuadOutline(lines, center + ax * q0 + ay * q0, ax * (q1 - q0), ay * (q1 - q0), colZ);
            AddQuadOutline(lines, center + ax * q0 + az * q0, ax * (q1 - q0), az * (q1 - q0), colY);
            AddQuadOutline(lines, center + ay * q0 + az * q0, ay * (q1 - q0), az * (q1 - q0), colX);
            AddBoxOutline(lines, Matrix4x4.CreateTranslation(center), new Vector3(s * 0.06f), colW);
        }
        else if (State.GizmoMode == GizmoMode.Rotate)
        {
            float r = s * 0.92f;
            AddCircle(lines, center, ay, az, r, colX, 32);
            AddCircle(lines, center, ax, az, r, colY, 32);
            AddCircle(lines, center, ax, ay, r, colZ, 32);
        }
        else if (State.GizmoMode == GizmoMode.Scale)
        {
            AddLine(lines, center, center + ax * s, colX);
            AddBoxOutline(lines, Matrix4x4.CreateTranslation(center + ax * s), new Vector3(s * 0.07f), colX);
            AddLine(lines, center, center + ay * s, colY);
            AddBoxOutline(lines, Matrix4x4.CreateTranslation(center + ay * s), new Vector3(s * 0.07f), colY);
            AddLine(lines, center, center + az * s, colZ);
            AddBoxOutline(lines, Matrix4x4.CreateTranslation(center + az * s), new Vector3(s * 0.07f), colZ);
            AddBoxOutline(lines, Matrix4x4.CreateTranslation(center), new Vector3(s * 0.08f), colW);
        }
    }

    public static List<GpuFogVolumeData> BuildGpuFogVolumes(SceneDocument scene, float timeSec)
    {
        var list = new List<GpuFogVolumeData>();
        var globalWind = scene.Environment.VolumetricClouds;
        float globalWindSpeed = globalWind.AnimationEnabled ? globalWind.WindSpeedMps : 0f;
        float globalWindRad = CoordinateSystem.DegreesToRadians(globalWind.WindDirectionDegrees);

        foreach (var e in scene.Entities)
        {
            if (e.Kind != EntityKind.FogVolume || e.FogVolume is null || !e.Visible || !e.FogVolume.Enabled || e.FogVolume.TransparencyPercent >= 99.99f) continue;
            var f = e.FogVolume;

            // Resolve Coverage Mode against Terrain entity when configured
            Vector3 pos = e.Transform.Position;
            float width = f.WidthMeters;
            float length = f.LengthMeters;
            if (f.CoverageMode == FogCoverageMode.SelectedTerrain)
            {
                var terrain = scene.Entities.FirstOrDefault(t => t.Kind == EntityKind.Terrain && t.Terrain is not null && (string.IsNullOrEmpty(f.TargetTerrainId) || t.Id == f.TargetTerrainId));
                if (terrain?.Terrain is not null)
                {
                    pos.X = terrain.Transform.Position.X;
                    pos.Z = terrain.Transform.Position.Z;
                    width = terrain.Terrain.WidthMeters + f.CoverageMarginMeters * 2f;
                    length = terrain.Terrain.LengthMeters + f.CoverageMarginMeters * 2f;
                }
            }
            else if (f.CoverageMode == FogCoverageMode.WholeWorld)
            {
                width = MathF.Max(width, 4000f);
                length = MathF.Max(length, 4000f);
            }

            float baseY = f.Kind is FogVolumeKind.Global or FogVolumeKind.Height
                ? f.BaseHeightMeters + f.HeightMeters * 0.5f * MathF.Max(0.05f, e.Transform.Scale.Y)
                : pos.Y + f.HeightOffsetMeters;
            var center = new Vector3(pos.X, baseY, pos.Z);

            var he = new Vector3(
                MathF.Max(0.25f, width * 0.5f * MathF.Max(0.05f, e.Transform.Scale.X)),
                MathF.Max(0.25f, f.HeightMeters * 0.5f * MathF.Max(0.05f, e.Transform.Scale.Y)),
                MathF.Max(0.25f, length * 0.5f * MathF.Max(0.05f, e.Transform.Scale.Z)));

            var worldMat = CoordinateSystem.CreateTransformMatrix(center, e.Transform.Rotation, Vector3.One);
            if (!Matrix4x4.Invert(worldMat, out var invWorld)) invWorld = Matrix4x4.Identity;

            float windSpeed = f.UseGlobalWind ? globalWindSpeed : (f.AnimationPaused ? 0f : f.WindSpeedMps);
            float windRad = f.UseGlobalWind ? globalWindRad : MathF.Atan2(f.WindDirectionZ, f.WindDirectionX);

            list.Add(new GpuFogVolumeData
            {
                InvWorld = invWorld,
                WorldCenter = center,
                MaxDistance = MathF.Max(f.MaxRenderDistanceMeters, 50f),
                HalfExtents = he,
                Opacity = Math.Clamp(1.0f - f.TransparencyPercent * 0.01f, 0f, 1f),
                Kind = (int)f.Kind,
                Shape = (int)f.Shape,
                BlendMode = (int)f.BlendMode,
                Priority = f.Priority,
                AlbedoLinear = TerrainComponentData.ParseHexColor(f.ColorHex, new Vector3(0.85f, 0.90f, 0.96f)),
                Density = MathF.Max(f.Density, 0f),
                EmissiveLinear = TerrainComponentData.ParseHexColor(f.EmissiveColorHex, Vector3.Zero),
                Intensity = MathF.Max(f.Intensity, 0f),
                Extinction = MathF.Max(f.Extinction, 0.01f),
                Absorption = MathF.Max(f.Absorption, 0f),
                EmissiveIntensity = MathF.Max(f.EmissiveIntensity, 0f),
                Anisotropy = Math.Clamp(f.Anisotropy, -0.5f, 0.90f),
                BaseHeight = f.BaseHeightMeters,
                HeightOffset = f.HeightOffsetMeters,
                LayerThickness = f.LayerThicknessMeters,
                HeightFalloff = MathF.Max(f.HeightFalloff, 0.0001f),
                MinAltitude = f.MinAltitudeMeters,
                MaxAltitude = f.MaxAltitudeMeters,
                TerrainFollowing = f.TerrainFollowing ? 1f : 0f,
                TerrainReliefInfluence = Math.Clamp(f.TerrainReliefInfluence, 0f, 1f),
                EdgeSoftness = Math.Clamp(f.EdgeSoftness, 0.01f, 0.98f),
                HorizontalFalloff = Math.Clamp(f.HorizontalFalloff, 0.01f, 0.98f),
                VerticalFalloff = Math.Clamp(f.VerticalFalloff, 0.01f, 0.98f),
                RadialFalloff = Math.Clamp(f.RadialFalloff, 0.01f, 0.98f),
                BottomFade = Math.Clamp(f.BottomFade, 0f, 0.95f),
                TopFade = Math.Clamp(f.TopFade, 0f, 0.95f),
                NoiseEnabled = f.NoiseEnabled ? 1 : 0,
                NoiseScale = MathF.Max(f.NoiseScale, 0.0005f),
                NoiseStrength = Math.Clamp(f.NoiseStrength, 0f, 1f),
                NoiseContrast = Math.Clamp(f.NoiseContrast, 0.25f, 3.0f),
                DetailScale = MathF.Max(f.DetailScale, 0.001f),
                DetailStrength = Math.Clamp(f.DetailStrength, 0f, 1f),
                Turbulence = Math.Clamp(f.Turbulence, 0f, 1.5f),
                NoiseSeed = f.NoiseSeed,
                AnimEnabled = (f.AnimationEnabled && !f.AnimationPaused) ? 1 : 0,
                MoveMode = (int)f.MovementMode,
                WindSpeed = MathF.Max(windSpeed, 0f),
                WindDirRad = windRad,
                VerticalMove = f.VerticalMovement,
                TurbSpeed = f.TurbulenceSpeed,
                DetailAnimSpeed = f.DetailAnimationSpeed,
                MoveScale = f.MovementScale,
                TimeScale = f.AnimationTimeScale,
                Scattering = MathF.Max(f.Scattering, 0f),
                ReceiveSun = f.ReceiveSunLight ? 1 : 0,
                ReceiveSky = f.ReceiveSkyLight ? 1 : 0,
                ReceiveObjShadows = f.ReceiveObjectShadows ? 1 : 0,
                ReceiveCloudShadows = f.ReceiveCloudShadows ? 1 : 0,
                AffectGodRays = f.AffectGodRays ? 1 : 0,
                MultiScatter = Math.Clamp(f.MultipleScattering, 0f, 1f),
                Selected = scene.SelectedEntityId == e.Id ? 1 : 0,
                FadeDistance = MathF.Max(f.FadeDistanceMeters, 0.5f)
            });
        }

        return list;
    }

    // Geometry / Ray helpers
    private static void AddShapeWireframe(List<EditorOverlayLineVertex> lines, FogVolumeShape shape, Matrix4x4 world, Vector3 he, Vector4 color)
    {
        switch (shape)
        {
            case FogVolumeShape.Box:
                AddBoxOutline(lines, world, he, color);
                break;

            case FogVolumeShape.Sphere:
            {
                float r = MathF.Min(he.X, MathF.Min(he.Y, he.Z));
                AddTransformedCircle(lines, world, new Vector3(r, r, r), 0, color);
                AddTransformedCircle(lines, world, new Vector3(r, r, r), 1, color);
                AddTransformedCircle(lines, world, new Vector3(r, r, r), 2, color);
                break;
            }

            case FogVolumeShape.Ellipsoid:
                AddTransformedCircle(lines, world, he, 0, color);
                AddTransformedCircle(lines, world, he, 1, color);
                AddTransformedCircle(lines, world, he, 2, color);
                break;

            case FogVolumeShape.Cylinder:
            {
                var top = Matrix4x4.CreateTranslation(0, he.Y, 0) * world;
                var bot = Matrix4x4.CreateTranslation(0, -he.Y, 0) * world;
                AddTransformedCircle(lines, top, he, 1, color);
                AddTransformedCircle(lines, bot, he, 1, color);
                AddLine(lines, Vector3.Transform(new Vector3(he.X, -he.Y, 0), world), Vector3.Transform(new Vector3(he.X, he.Y, 0), world), color);
                AddLine(lines, Vector3.Transform(new Vector3(-he.X, -he.Y, 0), world), Vector3.Transform(new Vector3(-he.X, he.Y, 0), world), color);
                AddLine(lines, Vector3.Transform(new Vector3(0, -he.Y, he.Z), world), Vector3.Transform(new Vector3(0, he.Y, he.Z), world), color);
                AddLine(lines, Vector3.Transform(new Vector3(0, -he.Y, -he.Z), world), Vector3.Transform(new Vector3(0, he.Y, -he.Z), world), color);
                break;
            }

            case FogVolumeShape.Capsule:
            {
                float rad = MathF.Min(he.X, he.Z);
                float hSeg = MathF.Max(he.Y - rad, 0f);
                AddTransformedCircle(lines, Matrix4x4.CreateTranslation(0, hSeg, 0) * world, new Vector3(rad), 1, color);
                AddTransformedCircle(lines, Matrix4x4.CreateTranslation(0, -hSeg, 0) * world, new Vector3(rad), 1, color);
                AddTransformedCircle(lines, world, new Vector3(rad, he.Y, rad), 0, color);
                AddTransformedCircle(lines, world, new Vector3(rad, he.Y, rad), 2, color);
                break;
            }
        }
    }

    private static void AddBoxOutline(List<EditorOverlayLineVertex> lines, Matrix4x4 world, Vector3 he, Vector4 color)
    {
        Span<Vector3> c = stackalloc Vector3[8]
        {
            Vector3.Transform(new Vector3(-he.X, -he.Y, -he.Z), world),
            Vector3.Transform(new Vector3( he.X, -he.Y, -he.Z), world),
            Vector3.Transform(new Vector3( he.X, -he.Y,  he.Z), world),
            Vector3.Transform(new Vector3(-he.X, -he.Y,  he.Z), world),
            Vector3.Transform(new Vector3(-he.X,  he.Y, -he.Z), world),
            Vector3.Transform(new Vector3( he.X,  he.Y, -he.Z), world),
            Vector3.Transform(new Vector3( he.X,  he.Y,  he.Z), world),
            Vector3.Transform(new Vector3(-he.X,  he.Y,  he.Z), world),
        };
        for (int i = 0; i < 4; i++)
        {
            AddLine(lines, c[i], c[(i + 1) % 4], color);
            AddLine(lines, c[i + 4], c[((i + 1) % 4) + 4], color);
            AddLine(lines, c[i], c[i + 4], color);
        }
    }

    private static void AddTransformedCircle(List<EditorOverlayLineVertex> lines, Matrix4x4 world, Vector3 radii, int axis, Vector4 color, int segs = 24)
    {
        for (int i = 0; i < segs; i++)
        {
            float a0 = i * (2f * MathF.PI / segs);
            float a1 = (i + 1) * (2f * MathF.PI / segs);
            Vector3 p0 = axis switch
            {
                0 => new Vector3(0, MathF.Cos(a0) * radii.Y, MathF.Sin(a0) * radii.Z),
                1 => new Vector3(MathF.Cos(a0) * radii.X, 0, MathF.Sin(a0) * radii.Z),
                _ => new Vector3(MathF.Cos(a0) * radii.X, MathF.Sin(a0) * radii.Y, 0)
            };
            Vector3 p1 = axis switch
            {
                0 => new Vector3(0, MathF.Cos(a1) * radii.Y, MathF.Sin(a1) * radii.Z),
                1 => new Vector3(MathF.Cos(a1) * radii.X, 0, MathF.Sin(a1) * radii.Z),
                _ => new Vector3(MathF.Cos(a1) * radii.X, MathF.Sin(a1) * radii.Y, 0)
            };
            AddLine(lines, Vector3.Transform(p0, world), Vector3.Transform(p1, world), color);
        }
    }

    private static void AddCircle(List<EditorOverlayLineVertex> lines, Vector3 center, Vector3 u, Vector3 v, float radius, Vector4 color, int segs)
    {
        for (int i = 0; i < segs; i++)
        {
            float a0 = i * (2f * MathF.PI / segs);
            float a1 = (i + 1) * (2f * MathF.PI / segs);
            var p0 = center + (u * MathF.Cos(a0) + v * MathF.Sin(a0)) * radius;
            var p1 = center + (u * MathF.Cos(a1) + v * MathF.Sin(a1)) * radius;
            AddLine(lines, p0, p1, color);
        }
    }

    private static void AddArrow(List<EditorOverlayLineVertex> lines, Vector3 origin, Vector3 dir, Vector3 perp, float length, Vector4 color)
    {
        var tip = origin + dir * length;
        AddLine(lines, origin, tip, color);
        var headBase = origin + dir * (length * 0.84f);
        var ortho = Vector3.Cross(dir, perp);
        AddLine(lines, tip, headBase + perp * (length * 0.055f), color);
        AddLine(lines, tip, headBase - perp * (length * 0.055f), color);
        AddLine(lines, tip, headBase + ortho * (length * 0.055f), color);
        AddLine(lines, tip, headBase - ortho * (length * 0.055f), color);
    }

    private static void AddQuadOutline(List<EditorOverlayLineVertex> lines, Vector3 origin, Vector3 u, Vector3 v, Vector4 color)
    {
        AddLine(lines, origin, origin + u, color);
        AddLine(lines, origin + u, origin + u + v, color);
        AddLine(lines, origin + u + v, origin + v, color);
        AddLine(lines, origin + v, origin, color);
    }

    private static void AddLine(List<EditorOverlayLineVertex> lines, Vector3 a, Vector3 b, Vector4 color)
    {
        lines.Add(new EditorOverlayLineVertex { Position = a, Color = color });
        lines.Add(new EditorOverlayLineVertex { Position = b, Color = color });
    }

    private static bool CheckPlaneQuad(Vector3 ro, Vector3 rd, Vector3 center, Vector3 u, Vector3 v, Vector3 normal, float qMin, float qMax)
    {
        if (!IntersectPlaneWithNormal(ro, rd, center, normal, out var p)) return false;
        var rel = p - center;
        float cu = Vector3.Dot(rel, u);
        float cv = Vector3.Dot(rel, v);
        return cu >= qMin && cu <= qMax && cv >= qMin && cv <= qMax;
    }

    private static bool IntersectPlaneWithNormal(Vector3 ro, Vector3 rd, Vector3 planePoint, Vector3 planeNormal, out Vector3 hit)
    {
        float denom = Vector3.Dot(rd, planeNormal);
        if (MathF.Abs(denom) < 1e-4f)
        {
            hit = planePoint;
            return false;
        }
        float t = Vector3.Dot(planePoint - ro, planeNormal) / denom;
        if (t < 0.01f)
        {
            hit = planePoint;
            return false;
        }
        hit = ro + rd * t;
        return true;
    }

    private static float DistanceRayToPoint(Vector3 ro, Vector3 rd, Vector3 p)
    {
        float proj = MathF.Max(0f, Vector3.Dot(p - ro, rd));
        return Vector3.Distance(ro + rd * proj, p);
    }

    private static float DistanceRayToSegment(Vector3 ro, Vector3 rd, Vector3 a, Vector3 b)
    {
        var u = rd;
        var v = b - a;
        var w = ro - a;
        float aa = Vector3.Dot(u, u);
        float bb = Vector3.Dot(u, v);
        float cc = Vector3.Dot(v, v);
        float dd = Vector3.Dot(u, w);
        float ee = Vector3.Dot(v, w);
        float denom = aa * cc - bb * bb;
        float sN, sD = denom;
        float tN, tD = denom;

        if (denom < 1e-5f) { sN = 0f; sD = 1f; tN = ee; tD = cc; }
        else
        {
            sN = (bb * ee - cc * dd);
            tN = (aa * ee - bb * dd);
            if (sN < 0f) { sN = 0f; tN = ee; tD = cc; }
        }
        if (tN < 0f) { tN = 0f; sN = MathF.Max(0f, -dd); sD = aa; }
        else if (tN > tD) { tN = tD; sN = MathF.Max(0f, -dd + bb); sD = aa; }

        float sc = MathF.Abs(sN) < 1e-5f ? 0f : sN / sD;
        float tc = MathF.Abs(tN) < 1e-5f ? 0f : tN / tD;
        var dP = w + sc * u - tc * v;
        return dP.Length();
    }

    private static float ComputeSignedAngleOnPlane(Vector3 vec, Vector3 normal)
    {
        var up = MathF.Abs(normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        var u = Vector3.Normalize(Vector3.Cross(up, normal));
        var v = Vector3.Cross(normal, u);
        return MathF.Atan2(Vector3.Dot(vec, v), Vector3.Dot(vec, u));
    }

    private static bool IntersectRayAabb(Vector3 ro, Vector3 rd, Vector3 minB, Vector3 maxB, out float tMin)
    {
        tMin = 0f;
        float tMax = float.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            float o = i == 0 ? ro.X : (i == 1 ? ro.Y : ro.Z);
            float d = i == 0 ? rd.X : (i == 1 ? rd.Y : rd.Z);
            float b0 = i == 0 ? minB.X : (i == 1 ? minB.Y : minB.Z);
            float b1 = i == 0 ? maxB.X : (i == 1 ? maxB.Y : maxB.Z);
            if (MathF.Abs(d) < 1e-6f)
            {
                if (o < b0 || o > b1) return false;
            }
            else
            {
                float inv = 1f / d;
                float t1 = (b0 - o) * inv;
                float t2 = (b1 - o) * inv;
                if (t1 > t2) (t1, t2) = (t2, t1);
                tMin = MathF.Max(tMin, t1);
                tMax = MathF.Min(tMax, t2);
                if (tMin > tMax) return false;
            }
        }
        return tMax >= 0f;
    }
}
