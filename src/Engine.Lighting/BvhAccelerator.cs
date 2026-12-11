using System.Numerics;
using Engine.Graphics;

namespace Engine.Lighting;

public readonly record struct BvhTriangle(
    Vector3 V0,
    Vector3 V1,
    Vector3 V2,
    Vector3 Normal,
    Vector3 Albedo,
    Vector2 Uv0,
    Vector2 Uv1,
    Vector2 Uv2,
    Vector4 LightmapRect,
    bool IsTerrain
);

public readonly record struct RayHit(
    bool Hit,
    float Distance,
    Vector3 Position,
    Vector3 Normal,
    Vector3 Albedo
);

public sealed class BvhAccelerator
{
    private struct Node
    {
        public Vector3 Min;
        public Vector3 Max;
        public int LeftOrFirst;
        public int Right;
        public int Count;
    }

    private readonly BvhTriangle[] _tris;
    private readonly int[] _indices;
    private readonly Node[] _nodes;
    private int _nodeCount;

    public BvhAccelerator(IReadOnlyList<BvhTriangle> triangles)
    {
        _tris = triangles.ToArray();
        _indices = Enumerable.Range(0, _tris.Length).ToArray();
        _nodes = new Node[Math.Max(1, _tris.Length * 2)];

        if (_tris.Length > 0)
        {
            BuildNode(0, 0, _tris.Length);
        }
    }

    private int BuildNode(int nodeIdx, int start, int count)
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);

        for (int i = start; i < start + count; i++)
        {
            ref readonly var t = ref _tris[_indices[i]];
            min = Vector3.Min(min, Vector3.Min(t.V0, Vector3.Min(t.V1, t.V2)));
            max = Vector3.Max(max, Vector3.Max(t.V0, Vector3.Max(t.V1, t.V2)));
        }

        _nodes[nodeIdx] = new Node { Min = min, Max = max };
        if (nodeIdx >= _nodeCount) _nodeCount = nodeIdx + 1;

        if (count <= 4)
        {
            _nodes[nodeIdx].LeftOrFirst = start;
            _nodes[nodeIdx].Count = count;
            return nodeIdx;
        }

        var extent = max - min;
        int axis = extent.X > extent.Y && extent.X > extent.Z ? 0 : (extent.Y > extent.Z ? 1 : 2);
        float split = axis == 0 ? (min.X + max.X) * 0.5f : (axis == 1 ? (min.Y + max.Y) * 0.5f : (min.Z + max.Z) * 0.5f);

        int mid = start;
        for (int i = start; i < start + count; i++)
        {
            ref readonly var t = ref _tris[_indices[i]];
            var c = (t.V0 + t.V1 + t.V2) * (1f / 3f);
            float val = axis == 0 ? c.X : (axis == 1 ? c.Y : c.Z);
            if (val < split)
            {
                (_indices[i], _indices[mid]) = (_indices[mid], _indices[i]);
                mid++;
            }
        }

        int leftCount = mid - start;
        if (leftCount == 0 || leftCount == count)
        {
            leftCount = count / 2;
        }

        int leftIdx = _nodeCount++;
        int rightIdx = _nodeCount++;
        _nodes[nodeIdx].LeftOrFirst = leftIdx;
        _nodes[nodeIdx].Right = rightIdx;
        _nodes[nodeIdx].Count = 0;

        BuildNode(leftIdx, start, leftCount);
        BuildNode(rightIdx, start + leftCount, count - leftCount);
        return nodeIdx;
    }

    public bool IsOccluded(Vector3 origin, Vector3 dir, float maxDist)
    {
        if (_tris.Length == 0) return false;
        var invDir = new Vector3(
            MathF.Abs(dir.X) > 1e-6f ? 1f / dir.X : 1e6f,
            MathF.Abs(dir.Y) > 1e-6f ? 1f / dir.Y : 1e6f,
            MathF.Abs(dir.Z) > 1e-6f ? 1f / dir.Z : 1e6f);

        Span<int> stack = stackalloc int[64];
        int sp = 0;
        stack[sp++] = 0;

        while (sp > 0)
        {
            int idx = stack[--sp];
            ref readonly var node = ref _nodes[idx];
            if (!IntersectAabb(origin, invDir, node.Min, node.Max, maxDist)) continue;

            if (node.Count > 0)
            {
                for (int i = 0; i < node.Count; i++)
                {
                    ref readonly var t = ref _tris[_indices[node.LeftOrFirst + i]];
                    if (IntersectTriangle(origin, dir, t.V0, t.V1, t.V2, maxDist, out _))
                    {
                        return true;
                    }
                }
            }
            else
            {
                if (sp + 2 < 64)
                {
                    stack[sp++] = node.LeftOrFirst;
                    stack[sp++] = node.Right;
                }
            }
        }

        return false;
    }

    public RayHit TraceNearest(Vector3 origin, Vector3 dir, float maxDist)
    {
        if (_tris.Length == 0) return default;
        var invDir = new Vector3(
            MathF.Abs(dir.X) > 1e-6f ? 1f / dir.X : 1e6f,
            MathF.Abs(dir.Y) > 1e-6f ? 1f / dir.Y : 1e6f,
            MathF.Abs(dir.Z) > 1e-6f ? 1f / dir.Z : 1e6f);

        float bestT = maxDist;
        int bestTri = -1;

        Span<int> stack = stackalloc int[64];
        int sp = 0;
        stack[sp++] = 0;

        while (sp > 0)
        {
            int idx = stack[--sp];
            ref readonly var node = ref _nodes[idx];
            if (!IntersectAabb(origin, invDir, node.Min, node.Max, bestT)) continue;

            if (node.Count > 0)
            {
                for (int i = 0; i < node.Count; i++)
                {
                    int triIdx = _indices[node.LeftOrFirst + i];
                    ref readonly var t = ref _tris[triIdx];
                    if (IntersectTriangle(origin, dir, t.V0, t.V1, t.V2, bestT, out float dist))
                    {
                        bestT = dist;
                        bestTri = triIdx;
                    }
                }
            }
            else if (sp + 2 < 64)
            {
                stack[sp++] = node.LeftOrFirst;
                stack[sp++] = node.Right;
            }
        }

        if (bestTri < 0) return default;
        ref readonly var hitTri = ref _tris[bestTri];
        return new RayHit(true, bestT, origin + dir * bestT, hitTri.Normal, hitTri.Albedo);
    }

    private static bool IntersectAabb(Vector3 orig, Vector3 invDir, Vector3 min, Vector3 max, float maxT)
    {
        float t1 = (min.X - orig.X) * invDir.X;
        float t2 = (max.X - orig.X) * invDir.X;
        float t3 = (min.Y - orig.Y) * invDir.Y;
        float t4 = (max.Y - orig.Y) * invDir.Y;
        float t5 = (min.Z - orig.Z) * invDir.Z;
        float t6 = (max.Z - orig.Z) * invDir.Z;

        float tmin = MathF.Max(MathF.Max(MathF.Min(t1, t2), MathF.Min(t3, t4)), MathF.Min(t5, t6));
        float tmax = MathF.Min(MathF.Min(MathF.Max(t1, t2), MathF.Max(t3, t4)), MathF.Max(t5, t6));

        return tmax >= 0f && tmin <= tmax && tmin <= maxT;
    }

    private static bool IntersectTriangle(Vector3 orig, Vector3 dir, Vector3 v0, Vector3 v1, Vector3 v2, float maxT, out float t)
    {
        t = 0f;
        var e1 = v1 - v0;
        var e2 = v2 - v0;
        var p = Vector3.Cross(dir, e2);
        float det = Vector3.Dot(e1, p);
        if (MathF.Abs(det) < 1e-6f) return false;

        float invDet = 1f / det;
        var tv = orig - v0;
        float u = Vector3.Dot(tv, p) * invDet;
        if (u < 0f || u > 1f) return false;

        var q = Vector3.Cross(tv, e1);
        float v = Vector3.Dot(dir, q) * invDet;
        if (v < 0f || u + v > 1f) return false;

        float dist = Vector3.Dot(e2, q) * invDet;
        if (dist > 0.002f && dist < maxT)
        {
            t = dist;
            return true;
        }
        return false;
    }
}
