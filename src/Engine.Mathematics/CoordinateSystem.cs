using System.Numerics;

namespace Engine.Mathematics;

/// <summary>
/// Engine coordinate system conventions:
/// Right-Handed Y-Up coordinate system:
/// +X = Right, +Y = Up, -Z = Forward (into screen), 1 world unit = 1 meter.
/// </summary>
public static class CoordinateSystem
{
    public static readonly Vector3 WorldRight = Vector3.UnitX;
    public static readonly Vector3 WorldUp = Vector3.UnitY;
    public static readonly Vector3 WorldForward = -Vector3.UnitZ;

    public static Matrix4x4 CreateTransformMatrix(Vector3 position, Vector3 rotationDegrees, Vector3 scale)
    {
        var s = Matrix4x4.CreateScale(scale);
        var rx = MathF.PI / 180f * rotationDegrees.X;
        var ry = MathF.PI / 180f * rotationDegrees.Y;
        var rz = MathF.PI / 180f * rotationDegrees.Z;
        var r = Matrix4x4.CreateFromYawPitchRoll(ry, rx, rz);
        var t = Matrix4x4.CreateTranslation(position);
        return s * r * t;
    }

    public static float DegreesToRadians(float degrees) => degrees * (MathF.PI / 180f);
    public static float RadiansToDegrees(float radians) => radians * (180f / MathF.PI);

    /// <summary>
    /// Creates a DirectX-compatible perspective projection matrix (depth 0..1) for Right-Handed coordinates.
    /// </summary>
    public static Matrix4x4 CreatePerspectiveFieldOfViewRH(float fovRadians, float aspectRatio, float nearPlane, float farPlane)
    {
        float yScale = 1.0f / MathF.Tan(fovRadians * 0.5f);
        float xScale = yScale / MathF.Max(aspectRatio, 0.0001f);
        float negFarRange = farPlane / (nearPlane - farPlane);

        return new Matrix4x4(
            xScale, 0, 0, 0,
            0, yScale, 0, 0,
            0, 0, negFarRange, -1.0f,
            0, 0, nearPlane * negFarRange, 0
        );
    }

    public static Matrix4x4 CreateLookAtRH(Vector3 eye, Vector3 target, Vector3 up)
    {
        return Matrix4x4.CreateLookAt(eye, target, up);
    }
}
