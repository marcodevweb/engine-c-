using System.Numerics;
using Engine.Mathematics;

namespace Engine.Input;

public sealed class EditorCameraController
{
    private Vector3 _velocity = Vector3.Zero;
    private float _orbitDistance = 80f;

    public Vector3 Position { get; set; } = new(0f, 18f, 38f);
    public float YawDegrees { get; set; } = -90f;
    public float PitchDegrees { get; set; } = -20f;
    public float MoveSpeed { get; set; } = 35f;
    public float MouseSensitivity { get; set; } = 0.16f;
    public float FovDegrees { get; set; } = 60f;
    public float NearPlane { get; set; } = 0.25f;
    public float FarPlane { get; set; } = 15000f;

    public Vector3 Forward
    {
        get
        {
            float yaw = CoordinateSystem.DegreesToRadians(YawDegrees);
            float pitch = CoordinateSystem.DegreesToRadians(PitchDegrees);
            float cosP = MathF.Cos(pitch);
            return Vector3.Normalize(new Vector3(
                cosP * MathF.Cos(yaw),
                MathF.Sin(pitch),
                cosP * MathF.Sin(yaw)
            ));
        }
    }

    public Vector3 Right => Vector3.Normalize(Vector3.Cross(Forward, Vector3.UnitY));
    public Vector3 Up => Vector3.Normalize(Vector3.Cross(Right, Forward));

    public void FrameTarget(Vector3 targetCenter, float radius)
    {
        float dist = Math.Clamp(radius * 1.15f, 20f, 3500f);
        _orbitDistance = dist;
        YawDegrees = -135f;
        PitchDegrees = -28f;
        Position = targetCenter - Forward * dist;
        _velocity = Vector3.Zero;
    }

    public bool Update(
        float deltaTime,
        InputSnapshot input,
        Vector3? focusTargetCenter,
        float focusRadius,
        bool suppressMouseRotation = false,
        bool suppressWheelZoom = false)
    {
        deltaTime = Math.Clamp(deltaTime, 0.0001f, 0.1f);
        bool moved = false;

        if (input.FocusRequested && focusTargetCenter.HasValue)
        {
            FrameTarget(focusTargetCenter.Value, focusRadius);
            return true;
        }

        if (!suppressWheelZoom && MathF.Abs(input.WheelDelta) > 0.001f)
        {
            if (input.Shift)
            {
                float factor = MathF.Pow(1.15f, input.WheelDelta);
                MoveSpeed = Math.Clamp(MoveSpeed * factor, 2f, 1500f);
            }
            else
            {
                // Smooth scroll wheel zoom along camera forward vector
                float zoomStep = Math.Max(MoveSpeed * 0.35f, 3.0f) * input.WheelDelta;
                Position += Forward * zoomStep;
            }
            moved = true;
        }

        // Right mouse button: free look (suppressed during dual-button terrain sculpting)
        if (!suppressMouseRotation && input.RightMouseDown && (input.MouseDeltaX != 0f || input.MouseDeltaY != 0f))
        {
            YawDegrees += input.MouseDeltaX * MouseSensitivity;
            PitchDegrees = Math.Clamp(PitchDegrees - input.MouseDeltaY * MouseSensitivity, -89f, 89f);
            moved = true;
        }
        // Alt + Left mouse button: orbit around focus target
        else if (!suppressMouseRotation && input.Alt && input.LeftMouseDown && (input.MouseDeltaX != 0f || input.MouseDeltaY != 0f))
        {
            var pivot = focusTargetCenter ?? (Position + Forward * _orbitDistance);
            _orbitDistance = Math.Max(Vector3.Distance(Position, pivot), 5f);
            YawDegrees += input.MouseDeltaX * MouseSensitivity * 1.15f;
            PitchDegrees = Math.Clamp(PitchDegrees - input.MouseDeltaY * MouseSensitivity * 1.15f, -89f, 89f);
            Position = pivot - Forward * _orbitDistance;
            moved = true;
        }
        // Middle mouse button: lateral / vertical pan
        else if (input.MiddleMouseDown && (input.MouseDeltaX != 0f || input.MouseDeltaY != 0f))
        {
            float panScale = Math.Max(MoveSpeed * 0.015f, 0.08f);
            Position -= Right * (input.MouseDeltaX * panScale);
            Position += Up * (input.MouseDeltaY * panScale);
            moved = true;
        }

        // Keyboard movement
        Vector3 moveDir = Vector3.Zero;
        if (input.W) moveDir += Forward;
        if (input.S) moveDir -= Forward;
        if (input.D) moveDir += Right;
        if (input.A) moveDir -= Right;
        if (input.E) moveDir += Vector3.UnitY;
        if (input.Q) moveDir -= Vector3.UnitY;

        float speedMult = 1f;
        if (input.Shift) speedMult *= 3.0f;
        if (input.Control) speedMult *= 0.25f;

        Vector3 targetVelocity = moveDir.LengthSquared() > 0.0001f
            ? Vector3.Normalize(moveDir) * (MoveSpeed * speedMult)
            : Vector3.Zero;

        float smoothFactor = 1f - MathF.Exp(-14f * deltaTime);
        _velocity = Vector3.Lerp(_velocity, targetVelocity, smoothFactor);

        if (_velocity.LengthSquared() > 0.0001f)
        {
            Position += _velocity * deltaTime;
            moved = true;
        }
        else
        {
            _velocity = Vector3.Zero;
        }

        return moved;
    }

    public Matrix4x4 GetViewMatrix()
    {
        return CoordinateSystem.CreateLookAtRH(Position, Position + Forward, Vector3.UnitY);
    }

    public Matrix4x4 GetProjectionMatrix(float aspectRatio)
    {
        return CoordinateSystem.CreatePerspectiveFieldOfViewRH(
            CoordinateSystem.DegreesToRadians(FovDegrees),
            aspectRatio,
            NearPlane,
            FarPlane);
    }
}
