using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.Json;
using Engine.Core;
using Engine.Editor.Bridge;
using Engine.Graphics;
using Engine.Graphics.D3D12;
using Engine.Input;
using Engine.Serialization;
using Microsoft.Web.WebView2.Core;

namespace Engine.Editor;

public sealed class MainForm : Form, IHostPlatformServices, IMessageFilter
{
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;

    private readonly D3D12Renderer _renderer = new();
    private readonly DirectCompositionHost _dcomp = new();
    private readonly InputState _inputState = new();
    private readonly EditorCameraController _camera = new();
    private readonly EditorEngineController _controller;

    private CoreWebView2Environment? _webViewEnv;
    private CoreWebView2CompositionController? _compositionController;
    private CoreWebView2? _webView;

    private Thread? _renderThread;
    private volatile bool _minimized;
    private volatile bool _running;
    private volatile bool _closingRequested;

    private Rectangle _viewportRectPx = new(260, 72, 800, 500);
    private volatile bool _viewportVisible;
    private volatile bool _uiBlockingViewport;
    private volatile bool _isCameraDragging;
    private Point _lastMousePoint;

    private readonly bool _enableCdp;
    private readonly bool _openValidationOnStart;
    private readonly bool _openMaterialValidationOnStart;
    private readonly string? _automatedCapturePath;
    private readonly string? _automatedCaptureSeriesDirectory;
    private readonly int _automatedCaptureWidth;
    private readonly int _automatedCaptureHeight;
    private DateTime _lastTelemetrySentUtc = DateTime.MinValue;

    public bool? AutomatedCaptureResult { get; private set; }

    public bool IsWindowMaximized => WindowState == FormWindowState.Maximized;

    public MainForm(bool enableCdp = false, bool openValidationOnStart = false, bool openMaterialValidationOnStart = false,
        string? automatedCapturePath = null, int automatedCaptureWidth = 1920, int automatedCaptureHeight = 1080,
        string? automatedCaptureSeriesDirectory = null)
    {
        Resize += (_, _) => _minimized = WindowState == FormWindowState.Minimized;
        _enableCdp = enableCdp;
        _openValidationOnStart = openValidationOnStart;
        _openMaterialValidationOnStart = openMaterialValidationOnStart;
        _automatedCapturePath = automatedCapturePath;
        _automatedCaptureSeriesDirectory = automatedCaptureSeriesDirectory;
        _automatedCaptureWidth = automatedCaptureWidth;
        _automatedCaptureHeight = automatedCaptureHeight;
        Text = $"{EngineVersion.Name} {EngineVersion.Version}";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1024, 640);
        Size = new Size(1440, 900);
        BackColor = Color.FromArgb(17, 19, 24);
        DoubleBuffered = false;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque, true);

        _controller = new EditorEngineController(_renderer, this, _inputState, _camera);
        _controller.OnEvent += OnBridgeEvent;

        Application.AddMessageFilter(this);

        Load += OnFormLoad;
        Resize += OnFormResize;
        Deactivate += OnFormDeactivate;
        FormClosing += OnFormClosing;
    }

    private async void OnFormLoad(object? sender, EventArgs e)
    {
        try
        {
            _renderer.InitializeForComposition(Math.Max(ClientSize.Width, 640), Math.Max(ClientSize.Height, 480));
            _dcomp.Initialize(Handle, _renderer.GetSwapChainHandle());
            _dcomp.UpdateViewportVisualBounds(0, 0, 0, 0, false);

            var userDataFolder = Path.Combine(EnginePaths.RuntimeDirectory, "WebView2Cache");
            Directory.CreateDirectory(userDataFolder);

            var browserArgs = "--disable-features=msWebOOUI,msPdfOOUI";
            if (_enableCdp)
            {
                browserArgs += " --remote-debugging-port=9222";
            }

            var options = new CoreWebView2EnvironmentOptions
            {
                AdditionalBrowserArguments = browserArgs
            };
            _webViewEnv = await CoreWebView2Environment.CreateAsync(null, userDataFolder, options);
            _compositionController = await _webViewEnv.CreateCoreWebView2CompositionControllerAsync(Handle);

            _compositionController.RootVisualTarget = _dcomp.WebViewRootTargetComObject;
            _compositionController.DefaultBackgroundColor = Color.Transparent;
            _compositionController.Bounds = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
            _compositionController.CursorChanged += (_, _) =>
            {
                if (!IsDisposed && _compositionController is not null && !_isCameraDragging)
                {
                    BeginInvoke(() =>
                    {
                        try
                        {
                            var hCursor = _compositionController.Cursor;
                            if (hCursor != 0)
                            {
                                Cursor = new Cursor(hCursor);
                            }
                        }
                        catch { }
                    });
                }
            };

            _webView = _compositionController.CoreWebView2;
            _webView.Settings.IsStatusBarEnabled = false;
            _webView.Settings.AreDefaultContextMenusEnabled = false;
            _webView.Settings.IsZoomControlEnabled = false;
            _webView.Settings.AreDevToolsEnabled = true;

            var frontendDist = EnginePaths.FrontendDistDirectory;
            if (!Directory.Exists(frontendDist))
            {
                throw new DirectoryNotFoundException($"Frontend dist folder not found at '{frontendDist}'.");
            }

            _webView.SetVirtualHostNameToFolderMapping(
                "engine.local",
                frontendDist,
                CoreWebView2HostResourceAccessKind.Allow);

            _webView.WebMessageReceived += OnWebMessageReceived;
            _webView.NavigationCompleted += (_, args) =>
            {
                EngineLogger.Info("WebView2", $"Frontend navigation completed (Success={args.IsSuccess}).");
                _dcomp.Commit();
                if (_openMaterialValidationOnStart)
                {
                    BeginInvoke(async () =>
                    {
                        var res = await _controller.HandleRequestJsonAsync("{\"id\":\"boot-mat-val\",\"type\":\"terrain.openMaterialValidation\",\"payload\":{}}");
                        PostJsonToFrontend(new BridgeEventMessage { Event = "scene.validationLoaded", Data = res.Data });
                        if (_automatedCaptureSeriesDirectory is not null)
                        {
                            await CaptureMaterialDistanceSeriesAsync(_automatedCaptureSeriesDirectory);
                        }
                        else if (_automatedCapturePath is not null)
                        {
                            await Task.Delay(1400);
                            try
                            {
                                _renderer.RequestNativeCapture(_automatedCapturePath, _automatedCaptureWidth, _automatedCaptureHeight, (ok, output) =>
                                {
                                    EngineLogger.Info("Capture", $"Automated validation capture completed: {ok}; {output}");
                                    BeginInvoke(() =>
                                    {
                                        AutomatedCaptureResult = ok;
                                        Close();
                                    });
                                });
                            }
                            catch (Exception ex)
                            {
                                EngineLogger.Error("Capture", "Could not enqueue the validation capture", ex);
                                AutomatedCaptureResult = false;
                                Close();
                            }
                        }
                    });
                }
                else if (_openValidationOnStart)
                {
                    BeginInvoke(async () =>
                    {
                        var res = await _controller.HandleRequestJsonAsync("{\"id\":\"boot-val\",\"type\":\"scene.openValidationScene\",\"payload\":{}}");
                        PostJsonToFrontend(new BridgeEventMessage { Event = "scene.validationLoaded", Data = res.Data });
                        if(Environment.GetCommandLineArgs().Contains("--drive911")) _controller.ToggleDrive();
                    });
                }
            };

            _webView.Navigate("https://engine.local/index.html" + (Environment.GetCommandLineArgs().Contains("--drive-project") && Environment.GetCommandLineArgs().Last() is string path && File.Exists(path) ? "?driveProject="+Uri.EscapeDataString(Path.GetFullPath(path)) + (Environment.GetCommandLineArgs().Contains("--parked") ? "&parked=1" : "") : Environment.GetCommandLineArgs().Contains("--asset-store") ? "?store=1" : Environment.GetCommandLineArgs().Contains("--foliage") ? "?flora=1" : ""));
            _dcomp.Commit();

            StartRenderLoop();
        }
        catch (Exception ex)
        {
            EngineLogger.Error("Editor", "Fatal initialization failure", ex);
            MessageBox.Show(
                $"Falha ao inicializar a engine:\n{ex.Message}",
                "Engine C#",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private async Task CaptureMaterialDistanceSeriesAsync(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            // Validation captures use the active material tuning so the screenshot
            // series validates the actual multiscale/stochastic pipeline.
            float[] distances = [0.25f, 0.5f, 1f, 2f, 5f, 10f, 25f, 50f, 100f, 200f, 250f, 500f, 1000f, 2000f];
            foreach (float distance in distances)
            {
                float cameraY = distance * 0.5f;
                float cameraZ = distance * 0.8660254f;
                var pose = JsonSerializer.Serialize(new
                {
                    id = $"capture-pose-{distance}",
                    type = "camera.setPose",
                    payload = new { position = new { x = 0f, y = cameraY, z = cameraZ }, yaw = -90f, pitch = -30f, nearPlane = 0.01f }
                });
                await _controller.HandleRequestJsonAsync(pose);
                await Task.Delay(250);

                string distanceLabel = distance < 1f ? distance.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : distance.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
                string outputPath = Path.Combine(directory, $"Terra-{distanceLabel}m-{_automatedCaptureWidth}x{_automatedCaptureHeight}.png");
                var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _renderer.RequestNativeCapture(outputPath, _automatedCaptureWidth, _automatedCaptureHeight, (ok, output) =>
                {
                    EngineLogger.Info("Capture", $"Material distance {distanceLabel}m completed: {ok}; {output}");
                    completion.TrySetResult(ok);
                });
                if (!await completion.Task.WaitAsync(TimeSpan.FromSeconds(45)))
                    throw new IOException($"A captura de {distanceLabel} m falhou.");
            }

            // Capture the actual shader debug outputs from one stable 25 m camera pose.
            var diagnosticPose = JsonSerializer.Serialize(new
            {
                id = "capture-pose-material-debug",
                type = "camera.setPose",
                payload = new { position = new { x = 0f, y = 12.5f, z = 21.650635f }, yaw = -90f, pitch = -30f, nearPlane = 0.01f }
            });
            await _controller.HandleRequestJsonAsync(diagnosticPose);
            string debugDirectory = Path.Combine(Path.GetDirectoryName(directory)!, "Debug");
            Directory.CreateDirectory(debugDirectory);
            string[] debugViews = [
                "Lit", "MaterialBaseColor", "MaterialNormalMap", "MaterialRoughness", "MaterialMetallic",
                "MaterialAo", "MaterialHeight", "MaterialWeightMaps", "MaterialMipLevels",
                "MaterialTextureDerivatives", "MaterialStochasticTiles", "MaterialMacroVariation",
                "DirectLighting", "IndirectLighting", "MaterialFootprintLod", "MaterialScaleWeights",
                "MaterialMesoStructure", "MaterialRegionalStructure", "MaterialMacroStructure", "MaterialNormalVariance",
                "Coverage", "MaterialPhysicalAlbedo", "MaterialMesoFactor", "MaterialRegionalFactor", "MaterialMacroFactor", "DepthLinearized", "MaterialMultiLayerMask"
            ];
            debugViews = [.. debugViews, .. Enumerable.Range(0, 13).Select(level => $"MaterialNormalMip{level}")];
            foreach (string debugView in debugViews)
            {
                string request = JsonSerializer.Serialize(new
                {
                    id = $"capture-debug-{debugView}",
                    type = "environment.setDebugView",
                    payload = new { debugView }
                });
                await _controller.HandleRequestJsonAsync(request);
                await Task.Delay(250);
                bool forcedNormalMip = debugView.StartsWith("MaterialNormalMip", StringComparison.Ordinal);
                string outputDirectory = forcedNormalMip
                    ? Path.Combine(Path.GetDirectoryName(directory)!, "MipmapDiagnostics")
                    : debugDirectory;
                Directory.CreateDirectory(outputDirectory);
                string fileName = debugView == "Lit"
                    ? "Terra-PBR-Reference-25m.png"
                    : forcedNormalMip
                        ? $"Terra-Normal-{debugView["MaterialNormalMip".Length..]}-Forced-25m.png"
                        : $"Terra-{debugView}-25m.png";
                string outputPath = Path.Combine(outputDirectory, fileName);
                var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _renderer.RequestNativeCapture(outputPath, _automatedCaptureWidth, _automatedCaptureHeight,
                    (ok, output) =>
                    {
                        EngineLogger.Info("Capture", $"Material debug {debugView} completed: {ok}; {output}");
                        completion.TrySetResult(ok);
                    });
                if (!await completion.Task.WaitAsync(TimeSpan.FromSeconds(45)))
                    throw new IOException($"A captura debug {debugView} falhou.");
            }

            var farDiagnosticPose = JsonSerializer.Serialize(new
            {
                id = "capture-pose-material-artifact-debug",
                type = "camera.setPose",
                payload = new { position = new { x = 0f, y = 50f, z = 86.60254f }, yaw = -90f, pitch = -30f, nearPlane = 0.01f }
            });
            await _controller.HandleRequestJsonAsync(farDiagnosticPose);
            await Task.Delay(300);
            string farDebugDirectory = Path.Combine(Path.GetDirectoryName(directory)!, "Debug100m");
            Directory.CreateDirectory(farDebugDirectory);
            foreach (string debugView in new[] { "Lit", "Unlit", "MaterialBaseColor", "Depth", "ShadowCascades", "TerrainWireframe", "Normals", "DirectLighting" })
            {
                string request = JsonSerializer.Serialize(new
                {
                    id = $"capture-debug-100m-{debugView}",
                    type = "environment.setDebugView",
                    payload = new { debugView }
                });
                await _controller.HandleRequestJsonAsync(request);
                await Task.Delay(250);
                var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                string outputPath = Path.Combine(farDebugDirectory, $"Terra-{debugView}-100m.png");
                _renderer.RequestNativeCapture(outputPath, _automatedCaptureWidth, _automatedCaptureHeight,
                    (ok, output) =>
                    {
                        EngineLogger.Info("Capture", $"Material artifact debug {debugView} completed: {ok}; {output}");
                        completion.TrySetResult(ok);
                    });
                if (!await completion.Task.WaitAsync(TimeSpan.FromSeconds(45)))
                    throw new IOException($"A captura de diagnóstico {debugView} em 100 m falhou.");
            }

            var longRangeDiagnosticPose = JsonSerializer.Serialize(new
            {
                id = "capture-pose-material-long-range-debug",
                type = "camera.setPose",
                payload = new { position = new { x = 0f, y = 1000f, z = 1732.0508f }, yaw = -90f, pitch = -30f, nearPlane = 0.01f }
            });
            await _controller.HandleRequestJsonAsync(longRangeDiagnosticPose);
            await Task.Delay(500);
            string longRangeDebugDirectory = Path.Combine(Path.GetDirectoryName(directory)!, "DebugFar");
            Directory.CreateDirectory(longRangeDebugDirectory);
            foreach (string debugView in new[] { "Lit", "MaterialBaseColor", "Depth", "DepthLinearized", "Coverage", "ShadowCascades", "TerrainWireframe", "Normals", "DirectLighting" })
            {
                var request = JsonSerializer.Serialize(new
                {
                    id = $"capture-debug-2000m-{debugView}",
                    type = "environment.setDebugView",
                    payload = new { debugView }
                });
                await _controller.HandleRequestJsonAsync(request);
                await Task.Delay(250);
                var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                string outputPath = Path.Combine(longRangeDebugDirectory, $"Terra-{debugView}-2000m.png");
                _renderer.RequestNativeCapture(outputPath, _automatedCaptureWidth, _automatedCaptureHeight,
                    (ok, output) =>
                    {
                        EngineLogger.Info("Capture", $"Material long-range debug {debugView} completed: {ok}; {output}");
                        completion.TrySetResult(ok);
                    });
                if (!await completion.Task.WaitAsync(TimeSpan.FromSeconds(45)))
                    throw new IOException($"A captura de diagnóstico {debugView} em 2000 m falhou.");
            }

            // Additional camera & lighting views requested for V3.2 validation
            var extraViews = new[]
            {
                (Name: "Aerial", Position: new { x = 0f, y = 600f, z = 0f }, Yaw: -90f, Pitch: -89f),
                (Name: "FirstPerson", Position: new { x = 0f, y = 1.7f, z = 25f }, Yaw: -90f, Pitch: 0f),
                (Name: "Grazing", Position: new { x = 0f, y = 1.7f, z = 25f }, Yaw: -90f, Pitch: -4f),
                (Name: "FlatTerrain", Position: new { x = 0f, y = 4.5f, z = 14f }, Yaw: -90f, Pitch: -18f),
                (Name: "Slopes", Position: new { x = 220f, y = 95f, z = -190f }, Yaw: -45f, Pitch: -16f),
                (Name: "SculptedTerrain", Position: new { x = 180f, y = 140f, z = 320f }, Yaw: -125f, Pitch: -18f)
            };
            foreach (var extraView in extraViews)
            {
                var pose = JsonSerializer.Serialize(new
                {
                    id = $"capture-pose-{extraView.Name}",
                    type = "camera.setPose",
                    payload = new { position = extraView.Position, yaw = extraView.Yaw, pitch = extraView.Pitch, nearPlane = 0.01f }
                });
                await _controller.HandleRequestJsonAsync(pose);
                await Task.Delay(500);
                string outputDirectory = Path.Combine(Path.GetDirectoryName(directory)!, extraView.Name == "Aerial" ? "Aerial" : "TechniqueComparison");
                Directory.CreateDirectory(outputDirectory);
                string outputPath = Path.Combine(outputDirectory, $"Terra-{extraView.Name}-{_automatedCaptureWidth}x{_automatedCaptureHeight}.png");
                var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _renderer.RequestNativeCapture(outputPath, _automatedCaptureWidth, _automatedCaptureHeight,
                    (ok, output) =>
                    {
                        EngineLogger.Info("Capture", $"Material camera view {extraView.Name} completed: {ok}; {output}");
                        completion.TrySetResult(ok);
                    });
                if (!await completion.Task.WaitAsync(TimeSpan.FromSeconds(45)))
                    throw new IOException($"A captura da vista {extraView.Name} falhou.");
                if (extraView.Name == "Aerial")
                {
                    string debugAerialDirectory = Path.Combine(Path.GetDirectoryName(directory)!, "DebugAerial");
                    Directory.CreateDirectory(debugAerialDirectory);
                    foreach (string debugView in new[] { "MaterialBaseColor", "Depth", "TerrainWireframe", "Normals" })
                    {
                        var debugRequest = JsonSerializer.Serialize(new
                        {
                            id = $"capture-aerial-debug-{debugView}",
                            type = "environment.setDebugView",
                            payload = new { debugView }
                        });
                        await _controller.HandleRequestJsonAsync(debugRequest);
                        await Task.Delay(250);
                        string debugPath = Path.Combine(debugAerialDirectory, $"Terra-{debugView}-Aerial.png");
                        var debugCompletion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                        _renderer.RequestNativeCapture(debugPath, _automatedCaptureWidth, _automatedCaptureHeight,
                            (ok, output) =>
                            {
                                EngineLogger.Info("Capture", $"Material aerial debug {debugView} completed: {ok}; {output}");
                                debugCompletion.TrySetResult(ok);
                            });
                        if (!await debugCompletion.Task.WaitAsync(TimeSpan.FromSeconds(45)))
                            throw new IOException($"A captura aérea {debugView} falhou.");
                    }
                    await _controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
                    {
                        id = "capture-aerial-debug-reset", type = "environment.setDebugView", payload = new { debugView = "Lit" }
                    }));
                }
            }

            // Lighting variations at 25m/slopes view: Noon, SideLighting, Sunset, and Neutral Unlit Evaluation
            var lightPose = JsonSerializer.Serialize(new
            {
                id = "capture-pose-lighting",
                type = "camera.setPose",
                payload = new { position = new { x = 220f, y = 95f, z = -190f }, yaw = -45f, pitch = -16f, nearPlane = 0.01f }
            });
            await _controller.HandleRequestJsonAsync(lightPose);
            await Task.Delay(300);

            var lightConds = new[]
            {
                (Name: "Noon", Elev: 72f, Azim: 135f, Lux: 105000f, Debug: "Lit"),
                (Name: "SideLighting", Elev: 22f, Azim: 225f, Lux: 82000f, Debug: "Lit"),
                (Name: "Sunset", Elev: 10f, Azim: 260f, Lux: 52000f, Debug: "Lit"),
                (Name: "NeutralLighting", Elev: 55f, Azim: 135f, Lux: 95000f, Debug: "MaterialPhysicalAlbedo")
            };
            string techDir = Path.Combine(Path.GetDirectoryName(directory)!, "TechniqueComparison");
            Directory.CreateDirectory(techDir);
            foreach (var lc in lightConds)
            {
                await _controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
                {
                    id = $"capture-sun-{lc.Name}",
                    type = "environment.update",
                    payload = new { sun = new { elevationDegrees = lc.Elev, azimuthDegrees = lc.Azim, intensityLux = lc.Lux } }
                }));
                await _controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
                {
                    id = $"capture-dbg-{lc.Name}",
                    type = "environment.setDebugView",
                    payload = new { debugView = lc.Debug }
                }));
                await Task.Delay(350);
                string outputPath = Path.Combine(techDir, $"Terra-{lc.Name}-{_automatedCaptureWidth}x{_automatedCaptureHeight}.png");
                var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _renderer.RequestNativeCapture(outputPath, _automatedCaptureWidth, _automatedCaptureHeight, (ok, output) => completion.TrySetResult(ok));
                if (!await completion.Task.WaitAsync(TimeSpan.FromSeconds(45)))
                    throw new IOException($"A captura de iluminação {lc.Name} falhou.");
            }
            // Restore default debug view & sun
            await _controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
            {
                id = "capture-sun-restore", type = "environment.update",
                payload = new { sun = new { elevationDegrees = 55f, azimuthDegrees = 135f, intensityLux = 95000f } }
            }));
            await _controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
            {
                id = "capture-dbg-restore", type = "environment.setDebugView", payload = new { debugView = "Lit" }
            }));

            AutomatedCaptureResult = true;
        }
        catch (Exception ex)
        {
            EngineLogger.Error("Capture", "Material distance-series capture failed", ex);
            AutomatedCaptureResult = false;
        }
        finally
        {
            Close();
        }
    }

    private void StartRenderLoop()
    {
        _running = true;
        _renderThread = new Thread(RenderLoopWorker)
        {
            IsBackground = true,
            Name = "D3D12RenderThread",
            Priority = ThreadPriority.AboveNormal
        };
        _renderThread.Start();
    }

    private void RenderLoopWorker()
    {
        var sw = Stopwatch.StartNew();
        double lastTime = sw.Elapsed.TotalSeconds;

        while (_running)
        {
            if (_minimized && _automatedCapturePath == null && _automatedCaptureSeriesDirectory == null) { Thread.Sleep(60); lastTime=sw.Elapsed.TotalSeconds; continue; }
            double now = sw.Elapsed.TotalSeconds;
            float dt = (float)(now - lastTime);
            lastTime = now;

            try
            {
                if (_viewportVisible && _viewportRectPx.Width > 0 && _viewportRectPx.Height > 0)
                {
                    _controller.UpdateCameraAndSync(dt, _viewportRectPx.Width, _viewportRectPx.Height);
                }

                var telemetry = _renderer.RenderFrame();

                if ((DateTime.UtcNow - _lastTelemetrySentUtc).TotalMilliseconds >= 120)
                {
                    _lastTelemetrySentUtc = DateTime.UtcNow;
                    _controller.PublishTelemetry(telemetry);
                }
            }
            catch (Exception ex)
            {
                EngineLogger.Error("RenderLoop", "Frame render error", ex);
                Thread.Sleep(16);
            }

            if (!_viewportVisible)
            {
                Thread.Sleep(12);
            }
        }
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            var rawJson = e.WebMessageAsJson;
            if (rawJson.StartsWith('"'))
            {
                rawJson = JsonSerializer.Deserialize<string>(rawJson) ?? rawJson;
            }

            var response = await _controller.HandleRequestJsonAsync(rawJson);
            PostJsonToFrontend(response);
        }
        catch (Exception ex)
        {
            EngineLogger.Error("Bridge", "Failed to process WebMessage", ex);
        }
    }

    private void OnBridgeEvent(BridgeEventMessage evt)
    {
        PostJsonToFrontend(evt);
    }

    private void PostJsonToFrontend(object payload)
    {
        if (IsDisposed || _webView is null || _closingRequested) return;
        var json = JsonSerializer.Serialize(payload, EngineJsonOptions.Default);

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() =>
                {
                    if (!IsDisposed && _webView is not null && !_closingRequested)
                    {
                        _webView.PostWebMessageAsJson(json);
                    }
                });
            }
            catch { }
        }
        else
        {
            _webView.PostWebMessageAsJson(json);
        }
    }

    private void OnFormResize(object? sender, EventArgs e)
    {
        if (_compositionController is not null)
        {
            _compositionController.Bounds = new Rectangle(0, 0, Math.Max(ClientSize.Width, 1), Math.Max(ClientSize.Height, 1));
            _compositionController.NotifyParentWindowPositionChanged();
        }
        _dcomp.Commit();
    }

    private void OnFormDeactivate(object? sender, EventArgs e)
    {
        _inputState.SetViewportFocused(false);
        _isCameraDragging = false;
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        _closingRequested = true;
        try
        {
            if (_controller.HasActiveProject)
            {
                _controller.SaveNow(captureThumbnail: true);
                Thread.Sleep(80);
            }
        }
        catch (Exception ex)
        {
            EngineLogger.Error("Editor", "Error saving on close", ex);
        }

        _running = false;
        _renderThread?.Join(1500);

        Application.RemoveMessageFilter(this);
        _controller.Dispose();
        _compositionController?.Close();
        _dcomp.Dispose();
        _renderer.Dispose();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);

        bool inViewport = _viewportVisible && !_uiBlockingViewport && _viewportRectPx.Contains(e.Location);
        _inputState.SetViewportFocused(inViewport);

        if (inViewport)
        {
            _lastMousePoint = e.Location;
            float localX = e.X - _viewportRectPx.Left;
            float localY = e.Y - _viewportRectPx.Top;

            if (e.Button == MouseButtons.Left)
            {
                _inputState.SetMouseButton(0, true);
                if (_controller.HandleViewportPointerDown(localX, localY, isLeftButton: true))
                {
                    Capture = true;
                }
                if (_controller.ShouldSuspendCameraLook)
                {
                    _isCameraDragging = false;
                }
            }
            if (e.Button == MouseButtons.Right)
            {
                _inputState.SetMouseButton(1, true);
                bool terrainDualLower = _controller.HandleViewportPointerDown(localX, localY, isLeftButton: false);
                _isCameraDragging = !terrainDualLower && !_controller.ShouldSuspendCameraLook;
                Capture = true;
            }
            if (e.Button == MouseButtons.Middle)
            {
                _inputState.SetMouseButton(2, true);
                _isCameraDragging = true;
                Capture = true;
            }
        }

        ForwardMouseToWebView(e, isWheel: false, isDown: true, isUp: false);
        _compositionController?.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        float localX = e.X - _viewportRectPx.Left;
        float localY = e.Y - _viewportRectPx.Top;

        if (e.Button == MouseButtons.Left)
        {
            _inputState.SetMouseButton(0, false);
            if (_controller.HandleViewportPointerUp(localX, localY, isLeftButton: true) && !_isCameraDragging)
            {
                Capture = false;
            }
        }
        if (e.Button == MouseButtons.Right)
        {
            _inputState.SetMouseButton(1, false);
            _controller.HandleViewportPointerUp(localX, localY, isLeftButton: false);
        }
        if (e.Button == MouseButtons.Middle) _inputState.SetMouseButton(2, false);

        if (!_inputState.RightMouseDown && !_inputState.MiddleMouseDown && _isCameraDragging)
        {
            _isCameraDragging = false;
            Capture = false;
        }

        ForwardMouseToWebView(e, isWheel: false, isDown: false, isUp: true);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_viewportVisible && !_uiBlockingViewport)
        {
            float localX = e.X - _viewportRectPx.Left;
            float localY = e.Y - _viewportRectPx.Top;
            bool gizmoOrTerrainConsumed = (!_isCameraDragging || _controller.ShouldSuspendCameraLook || _controller.IsLandscapeSculptMode)
                && _controller.HandleViewportPointerMove(localX, localY, _inputState.LeftMouseDown);

            if ((_isCameraDragging && !_controller.ShouldSuspendCameraLook) || (_inputState.LeftMouseDown && !gizmoOrTerrainConsumed))
            {
                float dx = e.X - _lastMousePoint.X;
                float dy = e.Y - _lastMousePoint.Y;
                _inputState.AddMouseDelta(dx, dy);
            }
        }
        _lastMousePoint = e.Location;

        if (!_isCameraDragging && !_controller.IsLandscapeSculpting)
        {
            ForwardMouseToWebView(e, isWheel: false, isDown: false, isUp: false);
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);

        bool inViewport = _viewportVisible && !_uiBlockingViewport && _viewportRectPx.Contains(e.Location);
        if (inViewport)
        {
            _inputState.SetViewportFocused(true);
            float wheelDelta = e.Delta / 120f;
            bool alt = (ModifierKeys & Keys.Alt) != 0;
            bool ctrl = (ModifierKeys & Keys.Control) != 0;
            if ((ModifierKeys & Keys.Shift)!=0 && _controller.FloraKey(false,wheelDelta)) return;
            if (!_controller.HandleViewportWheel(wheelDelta, alt, ctrl))
            {
                _inputState.AddWheelDelta(wheelDelta);
            }
        }
        else
        {
            ForwardMouseToWebView(e, isWheel: true, isDown: false, isUp: false);
        }
    }

    private void ForwardMouseToWebView(MouseEventArgs e, bool isWheel, bool isDown, bool isUp)
    {
        if (_compositionController is null) return;

        var vKeys = CoreWebView2MouseEventVirtualKeys.None;
        if ((ModifierKeys & Keys.Shift) != 0) vKeys |= CoreWebView2MouseEventVirtualKeys.Shift;
        if ((ModifierKeys & Keys.Control) != 0) vKeys |= CoreWebView2MouseEventVirtualKeys.Control;
        if ((MouseButtons & MouseButtons.Left) != 0) vKeys |= CoreWebView2MouseEventVirtualKeys.LeftButton;
        if ((MouseButtons & MouseButtons.Right) != 0) vKeys |= CoreWebView2MouseEventVirtualKeys.RightButton;
        if ((MouseButtons & MouseButtons.Middle) != 0) vKeys |= CoreWebView2MouseEventVirtualKeys.MiddleButton;

        CoreWebView2MouseEventKind kind;
        uint mouseData = 0;

        if (isWheel)
        {
            kind = CoreWebView2MouseEventKind.Wheel;
            mouseData = unchecked((uint)e.Delta);
        }
        else if (isDown)
        {
            kind = e.Button switch
            {
                MouseButtons.Left => CoreWebView2MouseEventKind.LeftButtonDown,
                MouseButtons.Right => CoreWebView2MouseEventKind.RightButtonDown,
                MouseButtons.Middle => CoreWebView2MouseEventKind.MiddleButtonDown,
                _ => CoreWebView2MouseEventKind.Move
            };
        }
        else if (isUp)
        {
            kind = e.Button switch
            {
                MouseButtons.Left => CoreWebView2MouseEventKind.LeftButtonUp,
                MouseButtons.Right => CoreWebView2MouseEventKind.RightButtonUp,
                MouseButtons.Middle => CoreWebView2MouseEventKind.MiddleButtonUp,
                _ => CoreWebView2MouseEventKind.Move
            };
        }
        else
        {
            kind = CoreWebView2MouseEventKind.Move;
        }

        _compositionController.SendMouseInput(kind, vKeys, mouseData, e.Location);
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg == WmKeyDown || m.Msg == WmSysKeyDown)
        {
            var key = (Keys)(int)m.WParam;
            bool ctrl = (ModifierKeys & Keys.Control) != 0;
            bool shift = (ModifierKeys & Keys.Shift) != 0;

            if(!ctrl && !_controller.Input.TextInputActive && _controller.Driving){
                if(key is Keys.H or Keys.Z or Keys.X or Keys.C or Keys.V or Keys.R or Keys.Escape){
                    if(((long)m.LParam & 0x40000000)==0)_controller.DriveKey(key.ToString());
                    return true;
                }
                if(key==Keys.Space){_inputState.OnKeyDown(EngineKey.Space);return true;}
            }
            if (ctrl && key == Keys.S && _controller.HasActiveProject)
            {
                _controller.SaveNow(captureThumbnail: true);
                return false;
            }
            if (ctrl && key == Keys.Z && !_controller.Input.TextInputActive && _controller.HasActiveProject)
            {
                if (shift) _controller.Redo();
                else _controller.Undo();
                return true;
            }
            if (ctrl && key == Keys.Y && !_controller.Input.TextInputActive && _controller.HasActiveProject)
            {
                _controller.Redo();
                return true;
            }

            if (key == Keys.Escape && (_controller.FloraKey(true)||_controller.CancelPlacementOrDrag()))
            {
                return true;
            }
            if (!_controller.Input.TextInputActive && _controller.IsLandscapeSculptMode && _controller.HasActiveProject)
            {
                if (key == Keys.OemOpenBrackets) { _controller.HandleLandscapeKeyBracket(increase: false); return true; }
                if (key == Keys.OemCloseBrackets) { _controller.HandleLandscapeKeyBracket(increase: true); return true; }
                if (key == Keys.Delete) { _controller.HandleLandscapeDeleteKey(); return true; }
            }
            if (!_controller.Input.TextInputActive && !_inputState.RightMouseDown && _controller.HasActiveProject)
            {
                if (key == Keys.D1) { _controller.SetGizmoModeFromShortcut(GizmoMode.Select); return true; }
                if (key == Keys.D2) { _controller.SetGizmoModeFromShortcut(GizmoMode.Translate); return true; }
                if (key == Keys.D3) { _controller.SetGizmoModeFromShortcut(GizmoMode.Rotate); return true; }
                if (key == Keys.D4) { _controller.SetGizmoModeFromShortcut(GizmoMode.Scale); return true; }
            }

            if (TryMapEngineKey(key, out var ek))
            {
                _inputState.OnKeyDown(ek);
            }
        }
        else if (m.Msg == WmKeyUp || m.Msg == WmSysKeyUp)
        {
            var key = (Keys)(int)m.WParam;
            if (key == Keys.Escape && (_controller.FloraKey(true)||_controller.CancelPlacementOrDrag()))
            {
                return true;
            }
            if (!_controller.Input.TextInputActive && _controller.IsLandscapeSculptMode && _controller.HasActiveProject)
            {
                if (key == Keys.OemOpenBrackets) { _controller.HandleLandscapeKeyBracket(increase: false); return true; }
                if (key == Keys.OemCloseBrackets) { _controller.HandleLandscapeKeyBracket(increase: true); return true; }
                if (key == Keys.Delete) { _controller.HandleLandscapeDeleteKey(); return true; }
            }
            if (!_controller.Input.TextInputActive && !_inputState.RightMouseDown && _controller.HasActiveProject)
            {
                if (key == Keys.D1) { _controller.SetGizmoModeFromShortcut(GizmoMode.Select); return true; }
                if (key == Keys.D2) { _controller.SetGizmoModeFromShortcut(GizmoMode.Translate); return true; }
                if (key == Keys.D3) { _controller.SetGizmoModeFromShortcut(GizmoMode.Rotate); return true; }
                if (key == Keys.D4) { _controller.SetGizmoModeFromShortcut(GizmoMode.Scale); return true; }
            }

            if (TryMapEngineKey(key, out var ek))
            {
                _inputState.OnKeyUp(ek);
            }
        }

        return false;
    }

    private static bool TryMapEngineKey(Keys key, out EngineKey engineKey)
    {
        switch (key)
        {
            case Keys.Space: engineKey = EngineKey.Space; return true;
            case Keys.W: engineKey = EngineKey.W; return true;
            case Keys.A: engineKey = EngineKey.A; return true;
            case Keys.S: engineKey = EngineKey.S; return true;
            case Keys.D: engineKey = EngineKey.D; return true;
            case Keys.Q: engineKey = EngineKey.Q; return true;
            case Keys.E: engineKey = EngineKey.E; return true;
            case Keys.F: engineKey = EngineKey.F; return true;
            case Keys.ShiftKey:
            case Keys.LShiftKey:
            case Keys.RShiftKey:
                engineKey = EngineKey.Shift; return true;
            case Keys.ControlKey:
            case Keys.LControlKey:
            case Keys.RControlKey:
                engineKey = EngineKey.Control; return true;
            case Keys.Menu:
            case Keys.LMenu:
            case Keys.RMenu:
                engineKey = EngineKey.Alt; return true;
            case Keys.OemOpenBrackets: engineKey = EngineKey.LeftBracket; return true;
            case Keys.OemCloseBrackets: engineKey = EngineKey.RightBracket; return true;
            case Keys.Delete: engineKey = EngineKey.Delete; return true;
            case Keys.Escape: engineKey = EngineKey.Escape; return true;
            default:
                engineKey = default;
                return false;
        }
    }

    // IHostPlatformServices
    public string? PickFolder(string initialDirectory, string title)
    {
        string? selected = null;
        void OpenDialog()
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = title,
                UseDescriptionForTitle = true,
                SelectedPath = Directory.Exists(initialDirectory) ? initialDirectory : EnginePaths.ProjectsDirectory,
                ShowNewFolderButton = true
            };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                selected = dlg.SelectedPath;
            }
        }

        if (InvokeRequired) Invoke(OpenDialog);
        else OpenDialog();

        return selected;
    }

    public string? PickFile(string filter, string title, string? initialDirectory = null)
    {
        string? selected = null;
        void OpenDialog()
        {
            using var dlg = new OpenFileDialog
            {
                Filter = filter,
                Title = title,
                InitialDirectory = Directory.Exists(initialDirectory) ? initialDirectory : EnginePaths.ProjectsDirectory
            };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                selected = dlg.FileName;
            }
        }
        if (InvokeRequired) Invoke(OpenDialog);
        else OpenDialog();
        return selected;
    }

    public string? SaveFile(string filter, string title, string defaultFileName, string? initialDirectory = null)
    {
        string? selected = null;
        void OpenDialog()
        {
            using var dlg = new SaveFileDialog
            {
                Filter = filter,
                Title = title,
                FileName = defaultFileName,
                InitialDirectory = Directory.Exists(initialDirectory) ? initialDirectory : EnginePaths.ProjectsDirectory
            };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                selected = dlg.FileName;
            }
        }
        if (InvokeRequired) Invoke(OpenDialog);
        else OpenDialog();
        return selected;
    }

    public void MinimizeWindow()
    {
        if (InvokeRequired) BeginInvoke(MinimizeWindow);
        else WindowState = FormWindowState.Minimized;
    }

    public void ToggleMaximizeWindow()
    {
        if (InvokeRequired) BeginInvoke(ToggleMaximizeWindow);
        else WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
    }

    public void CloseWindow()
    {
        if (InvokeRequired) BeginInvoke(CloseWindow);
        else Close();
    }

    public void SetViewportRect(double x, double y, double width, double height, bool visible, double dpr = 0)
    {
        void Apply()
        {
            double scale = dpr > 0.1 ? dpr : DeviceDpi / 96.0;
            int pxX = Math.Max(0, (int)Math.Round(x * scale));
            int pxY = Math.Max(0, (int)Math.Round(y * scale));
            int pxW = Math.Max(0, (int)Math.Round(width * scale));
            int pxH = Math.Max(0, (int)Math.Round(height * scale));

            _viewportVisible = visible && pxW >= 64 && pxH >= 64;
            _viewportRectPx = new Rectangle(pxX, pxY, pxW, pxH);

            if (_viewportVisible)
            {
                _controller.UpdateViewportDimensions(pxW, pxH);
                _renderer.Resize(pxW, pxH);
                _dcomp.UpdateViewportVisualBounds(pxX, pxY, pxW, pxH, true);
            }
            else
            {
                _dcomp.UpdateViewportVisualBounds(0, 0, 0, 0, false);
                _inputState.SetViewportFocused(false);
            }
        }

        if (InvokeRequired) BeginInvoke(Apply);
        else Apply();
    }

    public void SetTextInputActive(bool active)
    {
        _inputState.SetTextInputActive(active);
    }

    public void SetUiBlockingViewport(bool blocking)
    {
        _uiBlockingViewport = blocking;
        if (blocking)
        {
            _inputState.SetViewportFocused(false);
        }
    }
}
