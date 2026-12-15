namespace Engine.Input;

public enum EngineKey
{
    W, A, S, D, Q, E, F, Space,
    Shift, Control, Alt,
    LeftBracket, RightBracket, Delete, Escape
}

public sealed class InputState
{
    private readonly HashSet<EngineKey> _pressedKeys = new();
    private readonly object _lock = new();

    public bool LeftMouseDown { get; private set; }
    public bool RightMouseDown { get; private set; }
    public bool MiddleMouseDown { get; private set; }

    public float MouseDeltaX { get; private set; }
    public float MouseDeltaY { get; private set; }
    public float WheelDelta { get; private set; }

    public bool ViewportFocused { get; private set; }
    public bool TextInputActive { get; private set; }
    public bool FocusRequested { get; private set; }

    public void SetViewportFocused(bool focused)
    {
        lock (_lock)
        {
            ViewportFocused = focused;
            if (!focused)
            {
                ClearAllLocked();
            }
        }
    }

    public void SetTextInputActive(bool active)
    {
        lock (_lock)
        {
            TextInputActive = active;
            if (active)
            {
                _pressedKeys.Clear();
                FocusRequested = false;
            }
        }
    }

    public void OnKeyDown(EngineKey key)
    {
        lock (_lock)
        {
            if (TextInputActive) return;
            _pressedKeys.Add(key);
            if (key == EngineKey.F && ViewportFocused)
            {
                FocusRequested = true;
            }
        }
    }

    public void OnKeyUp(EngineKey key)
    {
        lock (_lock)
        {
            _pressedKeys.Remove(key);
        }
    }

    public void SetMouseButton(int button, bool isDown)
    {
        lock (_lock)
        {
            switch (button)
            {
                case 0: LeftMouseDown = isDown; break;
                case 1: RightMouseDown = isDown; break;
                case 2: MiddleMouseDown = isDown; break;
            }
        }
    }

    public void AddMouseDelta(float dx, float dy)
    {
        lock (_lock)
        {
            MouseDeltaX += dx;
            MouseDeltaY += dy;
        }
    }

    public void AddWheelDelta(float delta)
    {
        lock (_lock)
        {
            WheelDelta += delta;
        }
    }

    public void ClearAll()
    {
        lock (_lock)
        {
            ClearAllLocked();
        }
    }

    private void ClearAllLocked()
    {
        _pressedKeys.Clear();
        LeftMouseDown = false;
        RightMouseDown = false;
        MiddleMouseDown = false;
        MouseDeltaX = 0f;
        MouseDeltaY = 0f;
        WheelDelta = 0f;
        FocusRequested = false;
    }

    public bool IsKeyDown(EngineKey key)
    {
        lock (_lock)
        {
            return !TextInputActive && _pressedKeys.Contains(key);
        }
    }

    public InputSnapshot ConsumeFrameSnapshot()
    {
        lock (_lock)
        {
            var snap = new InputSnapshot(
                W: !TextInputActive && ViewportFocused && _pressedKeys.Contains(EngineKey.W),
                S: !TextInputActive && ViewportFocused && _pressedKeys.Contains(EngineKey.S),
                A: !TextInputActive && ViewportFocused && _pressedKeys.Contains(EngineKey.A),
                D: !TextInputActive && ViewportFocused && _pressedKeys.Contains(EngineKey.D),
                Q: !TextInputActive && ViewportFocused && _pressedKeys.Contains(EngineKey.Q),
                E: !TextInputActive && ViewportFocused && _pressedKeys.Contains(EngineKey.E),
                Shift: !TextInputActive && _pressedKeys.Contains(EngineKey.Shift),
                Control: !TextInputActive && _pressedKeys.Contains(EngineKey.Control),
                Alt: !TextInputActive && _pressedKeys.Contains(EngineKey.Alt),
                LeftMouseDown: ViewportFocused && LeftMouseDown,
                RightMouseDown: ViewportFocused && RightMouseDown,
                MiddleMouseDown: ViewportFocused && MiddleMouseDown,
                MouseDeltaX: ViewportFocused ? MouseDeltaX : 0f,
                MouseDeltaY: ViewportFocused ? MouseDeltaY : 0f,
                WheelDelta: ViewportFocused ? WheelDelta : 0f,
                FocusRequested: !TextInputActive && ViewportFocused && FocusRequested
            );

            MouseDeltaX = 0f;
            MouseDeltaY = 0f;
            WheelDelta = 0f;
            FocusRequested = false;
            return snap;
        }
    }
}

public readonly record struct InputSnapshot(
    bool W, bool S, bool A, bool D, bool Q, bool E,
    bool Shift, bool Control, bool Alt,
    bool LeftMouseDown, bool RightMouseDown, bool MiddleMouseDown,
    float MouseDeltaX, float MouseDeltaY, float WheelDelta,
    bool FocusRequested
);
