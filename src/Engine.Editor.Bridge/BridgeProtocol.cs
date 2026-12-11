using System.Text.Json;

namespace Engine.Editor.Bridge;

public sealed class BridgeRequestMessage
{
    public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public JsonElement? Payload { get; set; }
}

public sealed class BridgeResponseMessage
{
    public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public bool Ok { get; set; }
    public object? Data { get; set; }
    public string? Error { get; set; }
}

public sealed class BridgeEventMessage
{
    public string Event { get; set; } = string.Empty;
    public object? Data { get; set; }
}

public interface IHostPlatformServices
{
    string? PickFolder(string initialDirectory, string title);
    string? PickFile(string filter, string title, string? initialDirectory = null) => null;
    string? SaveFile(string filter, string title, string defaultFileName, string? initialDirectory = null) => null;
    void MinimizeWindow();
    void ToggleMaximizeWindow();
    void CloseWindow();
    bool IsWindowMaximized { get; }
    void SetViewportRect(double x, double y, double width, double height, bool visible, double dpr = 0);
    void SetTextInputActive(bool active);
    void SetUiBlockingViewport(bool blocking);
}
