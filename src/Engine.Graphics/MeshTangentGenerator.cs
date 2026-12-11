using System.Numerics;

namespace Engine.Graphics;

/// <summary>
/// MikkTSpace-compatible tangent frame generator and world-to-normal transform utilities.
/// Computes vertex tangents (xyz) and bitangent handedness sign (w = ±1) so
/// B = cross(N, T) * T.w aligns with +dV while preserving UV orientation and mirrored UVs.
/// </summary>
public static class MeshTangentGenerator
{
    public static void ComputeTangents(VertexPositionNormalUv[] vertices, IReadOnlyList<uint> indices)
    {
        if (vertices is null || vertices.Length == 0 || indices is null || indices.Count < 3)
            return;

        int vCount = vertices.Length;
        var tanAccum = new Vector3[vCount];
        var bitanAccum = new Vector3[vCount];

        int triCount = indices.Count / 3;
        for (int t = 0; t < triCount; t++)
        {
            uint i0 = indices[t * 3 + 0];
            uint i1 = indices[t * 3 + 1];
            uint i2 = indices[t * 3 + 2];
            if (i0 >= (uint)vCount || i1 >= (uint)vCount || i2 >= (uint)vCount)
                continue;

            var p0 = vertices[i0].Position;
            var p1 = vertices[i1].Position;
            var p2 = vertices[i2].Position;
            var uv0 = vertices[i0].TexCoord;
            var uv1 = vertices[i1].TexCoord;
            var uv2 = vertices[i2].TexCoord;

            var e1 = p1 - p0;
            var e2 = p2 - p0;
            float du1 = uv1.X - uv0.X;
            float dv1 = uv1.Y - uv0.Y;
            float du2 = uv2.X - uv0.X;
            float dv2 = uv2.Y - uv0.Y;

            float det = du1 * dv2 - du2 * dv1;
            if (MathF.Abs(det) < 1e-10f)
                continue;

            float invDet = 1f / det;
            var faceTangent = (e1 * dv2 - e2 * dv1) * invDet;
            var faceBitangent = (e2 * du1 - e1 * du2) * invDet;

            float triArea2 = Vector3.Cross(e1, e2).Length();
            float w = MathF.Max(triArea2, 1e-6f);

            // Normalize direction to avoid extreme UV stretching skewing adjacent triangles,
            // weighted by geometric area.
            if (faceTangent.LengthSquared() > 1e-12f)
                faceTangent = Vector3.Normalize(faceTangent) * w;
            if (faceBitangent.LengthSquared() > 1e-12f)
                faceBitangent = Vector3.Normalize(faceBitangent) * w;

            tanAccum[i0] += faceTangent;
            tanAccum[i1] += faceTangent;
            tanAccum[i2] += faceTangent;

            bitanAccum[i0] += faceBitangent;
            bitanAccum[i1] += faceBitangent;
            bitanAccum[i2] += faceBitangent;
        }

        for (int i = 0; i < vCount; i++)
        {
            var n = vertices[i].Normal;
            n = n.LengthSquared() > 1e-10f ? Vector3.Normalize(n) : Vector3.UnitY;
            vertices[i].Normal = n;

            var tRaw = tanAccum[i];
            // Gram-Schmidt orthogonalization
            var tOrtho = tRaw - n * Vector3.Dot(n, tRaw);
            Vector3 tFinal;
            if (tOrtho.LengthSquared() > 1e-10f)
            {
                tFinal = Vector3.Normalize(tOrtho);
            }
            else
            {
                var fallbackAxis = MathF.Abs(n.Z) < 0.99f ? Vector3.UnitZ : Vector3.UnitX;
                tFinal = Vector3.Normalize(Vector3.Cross(fallbackAxis, n));
            }

            float handedness = 1f;
            if (bitanAccum[i].LengthSquared() > 1e-10f)
            {
                float signTest = Vector3.Dot(Vector3.Cross(n, tFinal), bitanAccum[i]);
                handedness = signTest < 0f ? -1f : 1f;
            }

            vertices[i].Tangent = new Vector4(tFinal, handedness);
        }
    }

    public static float ComputeUpper3x3Determinant(in Matrix4x4 m)
    {
        return m.M11 * (m.M22 * m.M33 - m.M23 * m.M32)
             - m.M12 * (m.M21 * m.M33 - m.M23 * m.M31)
             + m.M13 * (m.M21 * m.M32 - m.M22 * m.M31);
    }

    /// <summary>
    /// Computes the inverse-transpose normal matrix (for row-vector multiplication mul(n, NormalMatrix))
    /// and returns the handedness determinant sign (+1 or -1 for negative/mirrored transforms).
    /// </summary>
    public static void ComputeNormalMatrixRows(
        in Matrix4x4 world,
        out Vector4 row0,
        out Vector4 row1,
        out Vector4 row2,
        out float scaleSign)
    {
        float det = ComputeUpper3x3Determinant(in world);
        scaleSign = det < 0f ? -1f : 1f;

        var upper = new Matrix4x4(
            world.M11, world.M12, world.M13, 0f,
            world.M21, world.M22, world.M23, 0f,
            world.M31, world.M32, world.M33, 0f,
            0f, 0f, 0f, 1f);

        if (Matrix4x4.Invert(upper, out var inv))
        {
            // Normal transforms by transpose(inverse(M)) for row-vector mul(v, Mat):
            // (v * invTrans)[j] = dot(v, column j of invTrans) = dot(v, row j of inv)
            // Wait: in row-vector HLSL mul(float3 n, float3x3 NMat):
            // Let NMat = transpose(inverse(M)): row i of NMat is column i of inv!
            var nMat = Matrix4x4.Transpose(inv);
            row0 = new Vector4(nMat.M11, nMat.M12, nMat.M13, 0f);
            row1 = new Vector4(nMat.M21, nMat.M22, nMat.M23, 0f);
            row2 = new Vector4(nMat.M31, nMat.M32, nMat.M33, 0f);
        }
        else
        {
            row0 = new Vector4(1f, 0f, 0f, 0f);
            row1 = new Vector4(0f, 1f, 0f, 0f);
            row2 = new Vector4(0f, 0f, 1f, 0f);
        }
    }
}
