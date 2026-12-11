using System.Numerics;
using System.Runtime.InteropServices;

namespace Engine.Graphics;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct VertexPositionNormalUv
{
    public Vector3 Position;
    public Vector3 Normal;
    public Vector2 TexCoord;
    public Vector2 LightmapUv;
    public Vector4 Tangent; // xyz = tangent vector, w = bitangent sign (+1 or -1 for B = cross(N, T) * w)

    public VertexPositionNormalUv(
        Vector3 position,
        Vector3 normal,
        Vector2 texCoord,
        Vector2? lightmapUv = null,
        Vector4? tangent = null)
    {
        Position = position;
        Normal = normal;
        TexCoord = texCoord;
        LightmapUv = lightmapUv ?? texCoord;
        Tangent = tangent ?? new Vector4(1f, 0f, 0f, 1f);
    }

    public static int StrideInBytes => Marshal.SizeOf<VertexPositionNormalUv>();
}
