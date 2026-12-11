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

    public VertexPositionNormalUv(Vector3 position, Vector3 normal, Vector2 texCoord, Vector2? lightmapUv = null)
    {
        Position = position;
        Normal = normal;
        TexCoord = texCoord;
        LightmapUv = lightmapUv ?? texCoord;
    }

    public static int StrideInBytes => Marshal.SizeOf<VertexPositionNormalUv>();
}
