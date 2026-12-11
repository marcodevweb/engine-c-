using System.Numerics;
using Engine.Graphics;

namespace Engine.Scene;

public static class PrimitiveMeshGenerator
{
    public static MeshData Generate(string meshId, PrimitiveKind kind, long revision = 1)
    {
        return kind switch
        {
            PrimitiveKind.Cube => GenerateCube(meshId, revision),
            PrimitiveKind.Sphere => GenerateSphere(meshId, 28, 18, revision),
            PrimitiveKind.Cylinder => GenerateCylinder(meshId, 24, revision),
            PrimitiveKind.Plane => GeneratePlane(meshId, revision),
            _ => GenerateCube(meshId, revision)
        };
    }

    private static MeshData GenerateCube(string id, long revision)
    {
        var verts = new List<VertexPositionNormalUv>(24);
        var indices = new List<uint>(36);

        void AddFace(Vector3 normal, Vector3 tangent, Vector3 bitangent)
        {
            uint baseIdx = (uint)verts.Count;
            Vector3 c = normal * 0.5f;
            verts.Add(new VertexPositionNormalUv(c - tangent * 0.5f - bitangent * 0.5f, normal, new Vector2(0, 1)));
            verts.Add(new VertexPositionNormalUv(c + tangent * 0.5f - bitangent * 0.5f, normal, new Vector2(1, 1)));
            verts.Add(new VertexPositionNormalUv(c + tangent * 0.5f + bitangent * 0.5f, normal, new Vector2(1, 0)));
            verts.Add(new VertexPositionNormalUv(c - tangent * 0.5f + bitangent * 0.5f, normal, new Vector2(0, 0)));

            indices.Add(baseIdx + 0); indices.Add(baseIdx + 1); indices.Add(baseIdx + 2);
            indices.Add(baseIdx + 0); indices.Add(baseIdx + 2); indices.Add(baseIdx + 3);
        }

        AddFace(Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY);
        AddFace(-Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY);
        AddFace(Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY);
        AddFace(-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY);
        AddFace(Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ);
        AddFace(-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ);

        var vArr = verts.ToArray();
        var iArr = indices.ToArray();
        MeshTangentGenerator.ComputeTangents(vArr, iArr);
        return new MeshData
        {
            Id = id,
            Vertices = vArr,
            Indices = iArr,
            BoundsMin = new Vector3(-0.5f),
            BoundsMax = new Vector3(0.5f),
            Revision = revision
        };
    }

    private static MeshData GenerateSphere(string id, int slices, int stacks, long revision)
    {
        var verts = new List<VertexPositionNormalUv>();
        var indices = new List<uint>();

        for (int stack = 0; stack <= stacks; stack++)
        {
            float v = (float)stack / stacks;
            float phi = v * MathF.PI;
            float y = MathF.Cos(phi) * 0.5f;
            float r = MathF.Sin(phi) * 0.5f;

            for (int slice = 0; slice <= slices; slice++)
            {
                float u = (float)slice / slices;
                float theta = u * MathF.PI * 2f;
                float x = r * MathF.Cos(theta);
                float z = r * MathF.Sin(theta);
                var pos = new Vector3(x, y, z);
                var n = Vector3.Normalize(pos);
                verts.Add(new VertexPositionNormalUv(pos, n, new Vector2(u, v)));
            }
        }

        int stride = slices + 1;
        for (int stack = 0; stack < stacks; stack++)
        {
            for (int slice = 0; slice < slices; slice++)
            {
                uint a = (uint)(stack * stride + slice);
                uint b = a + 1;
                uint c = (uint)((stack + 1) * stride + slice);
                uint d = c + 1;

                // Counter-clockwise outside winding
                indices.Add(a); indices.Add(b); indices.Add(c);
                indices.Add(b); indices.Add(d); indices.Add(c);
            }
        }

        var vArr = verts.ToArray();
        var iArr = indices.ToArray();
        MeshTangentGenerator.ComputeTangents(vArr, iArr);
        return new MeshData
        {
            Id = id,
            Vertices = vArr,
            Indices = iArr,
            BoundsMin = new Vector3(-0.5f),
            BoundsMax = new Vector3(0.5f),
            Revision = revision
        };
    }

    private static MeshData GenerateCylinder(string id, int slices, long revision)
    {
        var verts = new List<VertexPositionNormalUv>();
        var indices = new List<uint>();

        // Side wall
        uint sideBase = (uint)verts.Count;
        for (int i = 0; i <= slices; i++)
        {
            float u = (float)i / slices;
            float ang = u * MathF.PI * 2f;
            float x = MathF.Cos(ang) * 0.5f;
            float z = MathF.Sin(ang) * 0.5f;
            var n = Vector3.Normalize(new Vector3(x, 0f, z));
            verts.Add(new VertexPositionNormalUv(new Vector3(x, -0.5f, z), n, new Vector2(u, 1f)));
            verts.Add(new VertexPositionNormalUv(new Vector3(x, 0.5f, z), n, new Vector2(u, 0f)));
        }
        for (int i = 0; i < slices; i++)
        {
            uint b0 = sideBase + (uint)(i * 2);
            uint t0 = b0 + 1;
            uint b1 = b0 + 2;
            uint t1 = b0 + 3;
            indices.Add(b0); indices.Add(t0); indices.Add(b1);
            indices.Add(b1); indices.Add(t0); indices.Add(t1);
        }

        // Top cap (+Y)
        uint topCenter = (uint)verts.Count;
        verts.Add(new VertexPositionNormalUv(new Vector3(0, 0.5f, 0), Vector3.UnitY, new Vector2(0.5f, 0.5f)));
        uint topRing = (uint)verts.Count;
        for (int i = 0; i <= slices; i++)
        {
            float ang = ((float)i / slices) * MathF.PI * 2f;
            float x = MathF.Cos(ang) * 0.5f;
            float z = MathF.Sin(ang) * 0.5f;
            verts.Add(new VertexPositionNormalUv(new Vector3(x, 0.5f, z), Vector3.UnitY, new Vector2(x + 0.5f, z + 0.5f)));
        }
        for (int i = 0; i < slices; i++)
        {
            indices.Add(topCenter);
            indices.Add(topRing + (uint)i + 1);
            indices.Add(topRing + (uint)i);
        }

        // Bottom cap (-Y)
        uint botCenter = (uint)verts.Count;
        verts.Add(new VertexPositionNormalUv(new Vector3(0, -0.5f, 0), -Vector3.UnitY, new Vector2(0.5f, 0.5f)));
        uint botRing = (uint)verts.Count;
        for (int i = 0; i <= slices; i++)
        {
            float ang = ((float)i / slices) * MathF.PI * 2f;
            float x = MathF.Cos(ang) * 0.5f;
            float z = MathF.Sin(ang) * 0.5f;
            verts.Add(new VertexPositionNormalUv(new Vector3(x, -0.5f, z), -Vector3.UnitY, new Vector2(x + 0.5f, z + 0.5f)));
        }
        for (int i = 0; i < slices; i++)
        {
            indices.Add(botCenter);
            indices.Add(botRing + (uint)i);
            indices.Add(botRing + (uint)i + 1);
        }

        var vArr = verts.ToArray();
        var iArr = indices.ToArray();
        MeshTangentGenerator.ComputeTangents(vArr, iArr);
        return new MeshData
        {
            Id = id,
            Vertices = vArr,
            Indices = iArr,
            BoundsMin = new Vector3(-0.5f),
            BoundsMax = new Vector3(0.5f),
            Revision = revision
        };
    }

    private static MeshData GeneratePlane(string id, long revision)
    {
        var verts = new[]
        {
            new VertexPositionNormalUv(new Vector3(-0.5f, 0, -0.5f), Vector3.UnitY, new Vector2(0, 0)),
            new VertexPositionNormalUv(new Vector3(0.5f, 0, -0.5f), Vector3.UnitY, new Vector2(1, 0)),
            new VertexPositionNormalUv(new Vector3(0.5f, 0, 0.5f), Vector3.UnitY, new Vector2(1, 1)),
            new VertexPositionNormalUv(new Vector3(-0.5f, 0, 0.5f), Vector3.UnitY, new Vector2(0, 1)),
        };
        var indices = new uint[] { 0, 3, 1, 1, 3, 2 };
        var vArr = verts;
        MeshTangentGenerator.ComputeTangents(vArr, indices);
        return new MeshData
        {
            Id = id,
            Vertices = vArr,
            Indices = indices,
            BoundsMin = new Vector3(-0.5f, -0.01f, -0.5f),
            BoundsMax = new Vector3(0.5f, 0.01f, 0.5f),
            Revision = revision
        };
    }
}
