using System.Numerics;

namespace Engine.Graphics;

/// <summary>
/// MikkTSpace-compatible tangent frame generator and world-to-normal transform utilities.
/// Uses per-corner interior angle weighting, normal-projected Gram-Schmidt accumulation,
/// and orientation-separated mirrored UV handling so B = cross(N, T) * T.w aligns with +dV.
/// </summary>
public static class MeshTangentGenerator
{
    public static float ComputeCornerAngleWeight(Vector3 pCorner, Vector3 pA, Vector3 pB)
    {
        var e1 = pA - pCorner;
        var e2 = pB - pCorner;
        float lenSq1 = e1.LengthSquared();
        float lenSq2 = e2.LengthSquared();
        if (lenSq1 <= 1e-12f || lenSq2 <= 1e-12f)
            return 0f;
        float cosTheta = Math.Clamp(Vector3.Dot(e1, e2) / MathF.Sqrt(lenSq1 * lenSq2), -1f, 1f);
        return MathF.Max(MathF.Acos(cosTheta), 1e-5f);
    }

    public static void ComputeTangents(VertexPositionNormalUv[] vertices, IReadOnlyList<uint> indices)
    {
        if (vertices is null || vertices.Length == 0 || indices is null || indices.Count < 3)
            return;

        int vCount = vertices.Length;
        var tanAccumPos = new Vector3[vCount];
        var bitanAccumPos = new Vector3[vCount];
        var weightPos = new float[vCount];
        var tanAccumNeg = new Vector3[vCount];
        var bitanAccumNeg = new Vector3[vCount];
        var weightNeg = new float[vCount];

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
            var rawTangent = (e1 * dv2 - e2 * dv1) * invDet;
            var rawBitangent = (e2 * du1 - e1 * du2) * invDet;
            if (rawTangent.LengthSquared() <= 1e-12f || rawBitangent.LengthSquared() <= 1e-12f)
                continue;

            var unitT = Vector3.Normalize(rawTangent);
            var unitB = Vector3.Normalize(rawBitangent);

            float w0 = ComputeCornerAngleWeight(p0, p1, p2);
            float w1 = ComputeCornerAngleWeight(p1, p2, p0);
            float w2 = ComputeCornerAngleWeight(p2, p0, p1);

            bool positiveDet = det > 0f;
            AccumulateCorner(i0, vertices[i0].Normal, unitT, unitB, w0, positiveDet, tanAccumPos, bitanAccumPos, weightPos, tanAccumNeg, bitanAccumNeg, weightNeg);
            AccumulateCorner(i1, vertices[i1].Normal, unitT, unitB, w1, positiveDet, tanAccumPos, bitanAccumPos, weightPos, tanAccumNeg, bitanAccumNeg, weightNeg);
            AccumulateCorner(i2, vertices[i2].Normal, unitT, unitB, w2, positiveDet, tanAccumPos, bitanAccumPos, weightPos, tanAccumNeg, bitanAccumNeg, weightNeg);
        }

        for (int i = 0; i < vCount; i++)
        {
            var n = vertices[i].Normal;
            n = n.LengthSquared() > 1e-10f ? Vector3.Normalize(n) : Vector3.UnitY;
            vertices[i].Normal = n;

            bool usePositive = weightPos[i] >= weightNeg[i];
            var tRaw = usePositive ? tanAccumPos[i] : tanAccumNeg[i];
            var bRaw = usePositive ? bitanAccumPos[i] : bitanAccumNeg[i];
            if (tRaw.LengthSquared() <= 1e-10f)
            {
                tRaw = usePositive ? tanAccumNeg[i] : tanAccumPos[i];
                bRaw = usePositive ? bitanAccumNeg[i] : bitanAccumPos[i];
            }

            // Gram-Schmidt orthogonalization onto vertex normal N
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
            if (bRaw.LengthSquared() > 1e-10f)
            {
                float signTest = Vector3.Dot(Vector3.Cross(n, tFinal), bRaw);
                handedness = signTest < 0f ? -1f : 1f;
            }

            vertices[i].Tangent = new Vector4(tFinal, handedness);
        }
    }

    private static void AccumulateCorner(
        uint idx,
        Vector3 rawNormal,
        Vector3 faceUnitT,
        Vector3 faceUnitB,
        float cornerAngleWeight,
        bool positiveDet,
        Vector3[] tanPos,
        Vector3[] bitanPos,
        float[] wPos,
        Vector3[] tanNeg,
        Vector3[] bitanNeg,
        float[] wNeg)
    {
        if (cornerAngleWeight <= 0f) return;
        var n = rawNormal.LengthSquared() > 1e-10f ? Vector3.Normalize(rawNormal) : Vector3.UnitY;
        var tProj = faceUnitT - n * Vector3.Dot(n, faceUnitT);
        var bProj = faceUnitB - n * Vector3.Dot(n, faceUnitB);
        var tDir = tProj.LengthSquared() > 1e-10f ? Vector3.Normalize(tProj) : faceUnitT;
        var bDir = bProj.LengthSquared() > 1e-10f ? Vector3.Normalize(bProj) : faceUnitB;

        if (positiveDet)
        {
            tanPos[idx] += tDir * cornerAngleWeight;
            bitanPos[idx] += bDir * cornerAngleWeight;
            wPos[idx] += cornerAngleWeight;
        }
        else
        {
            tanNeg[idx] += tDir * cornerAngleWeight;
            bitanNeg[idx] += bDir * cornerAngleWeight;
            wNeg[idx] += cornerAngleWeight;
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
