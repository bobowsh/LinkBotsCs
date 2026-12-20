using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LinkBotsCs;

/// <summary>
/// The window: a WebView2 that shows DSH's own web interface, after the DSH Host has printed its
/// authenticated URL. While it starts the window shows the Electron LinkBots shell's boot page
/// (LB mark, LinkBot title, progress bar and failure block, see <see cref="BootPage"/>).
/// </summary>
public sealed class MainForm : Form
{
    private readonly WebView2 _webView = new() { Dock = DockStyle.Fill, Visible = false };
    // Only the WebView2-unavailable fallback (and the moment before the boot page loads): the boot
    // page's own colours and opening line, so the hand-over to it does not flash another look.
    private readonly Label _status = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        Text = "正在启动…",
        BackColor = Color.FromArgb(0x0F, 0x11, 0x15),
        ForeColor = Color.FromArgb(0x98, 0xA1, 0xB3),
    };

    private DshHost? _host;
    private bool _closing;
    private string? _appData;
    private string? _dshHome;
    private bool _showingBoot;
    private TaskCompletionSource<bool>? _bootNavigation;
    private readonly FlowLayoutPanel _failActions = new()
    {
        Dock = DockStyle.Bottom,
        Height = 48,
        Visible = false,
        FlowDirection = FlowDirection.LeftToRight,
        Padding = new Padding(8),
    };

    public MainForm()
    {
        Text = "LinkBots";
        BackColor = Color.FromArgb(0x0F, 0x11, 0x15); // the boot page's --bg, for the moment before it loads
        Icon = AppIcon.Load();
        Width = 1280;
        Height = 820;
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;
        // Frameless like the Electron shell: the DSH page draws the 40px caption band itself (see
        // PageInjection.FrameScript) and the caption buttons are its own, not the OS ones.
        FormBorderStyle = FormBorderStyle.None;
        MaximizedBounds = Screen.FromControl(this).WorkingArea;
        // ...but a FormBorderStyle.None window loses the system edge the Electron window still has.
        // WindowBorder paints a 1px border in this Padding ring (and adds Win11 rounded corners and
        // the drop shadow), so the window keeps a visible boundary like the Electron shell.
        Padding = new Padding(WindowBorder.Thickness);
        SetStyle(ControlStyles.ResizeRedraw, true);

        var retry = new Button { Text = "重试", AutoSize = true };
        retry.Click += async (_, _) => { _failActions.Visible = false; _status.Text = "正在重新启动 LinkBots DSH…"; await RestartAsync(); };
        var openLogs = new Button { Text = "打开日志目录", AutoSize = true };
        openLogs.Click += (_, _) => OpenPath(Path.Combine(_appData ?? ShellPaths.AppData(null), "logs"));
        var openData = new Button { Text = "打开数据目录", AutoSize = true };
        openData.Click += (_, _) => OpenPath(_dshHome ?? DefaultDshHome());
        var exitWindow = new Button { Text = "关闭窗口", AutoSize = true };
        exitWindow.Click += (_, _) => Close();
        _failActions.Controls.Add(retry);
        _failActions.Controls.Add(openLogs);
        _failActions.Controls.Add(openData);
        _failActions.Controls.Add(exitWindow);

        Controls.Add(_webView);
        Controls.Add(_status);
        Controls.Add(_failActions);

        Shown += async (_, _) => await StartAsync();
        FormClosing += (_, _) => { _closing = true; _host?.Dispose(); };
    }

    // CS_DROPSHADOW gives the frameless top-level window the system drop shadow the Electron
    // window has; the window already is a top-level popup (FormBorderStyle.None).
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= WindowBorder.ClassStyleDropShadow;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowBorder.ApplyRoundedCorners(Handle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        WindowBorder.Paint(e.Graphics, ClientSize);
    }

    private async Task StartAsync()
    {
        try
        {
            Func<string, string?> env = name => Environment.GetEnvironmentVariable(name);
            var appData = ShellPaths.AppData(ShellPaths.FirstEnv(env, "LINKBOTS_CS_APP_DATA", "LINKBOT_USER_DATA"));
            _appData = appData;

            // The startup page is the Electron LinkBots boot page, so the WebView2 comes up first:
            // it stays up while the Host starts and receives the progress lines.
            try { await EnsureWebViewAsync(); }
            catch (Exception error)
            {
                throw new InvalidOperationException(
                    "无法初始化 WebView2（需要先安装 Microsoft Edge WebView2 Runtime）：" + error.Message, error);
            }
            if (_closing) return;

            await ShowBootPageAsync();
            if (_closing) return;
            PostBootMessage(BootPage.StatusMessage("正在启动 DSH…"));

            var appDir = AppContext.BaseDirectory;
            var dshHome = ShellPaths.FirstEnv(env, "LINKBOTS_CS_DSH_HOME", "LINKBOT_DSH_HOME")
                ?? ShellPaths.DefaultDshHome(appDir, appData);
            _dshHome = dshHome;
            var workspace = ShellPaths.Workspace(dshHome, ShellPaths.FirstEnv(env, "LINKBOTS_CS_WORKSPACE", "LINKBOT_WORKSPACE"));

            var runtimeCandidates = new List<string?> { ShellPaths.FirstEnv(env, "LINKBOTS_CS_RUNTIME_DIR", "LINKBOT_RUNTIME_DIR") };
            runtimeCandidates.AddRange(ShellPaths.RuntimeCandidates(appDir));
            var runtimeDir = ShellPaths.FindRuntimeDir(runtimeCandidates);

            // Name the DSH kernel the window is starting, under the boot page's progress line. The
            // version comes from the runtime on disk, so a new runtime shows its own version; with
            // no runtime to read (a failure the page reports below) the line still says "dsh 内核".
            PostBootMessage(BootPage.KernelMessage(DshVersion.Label(DshVersion.Read(runtimeDir))));

            if (runtimeDir is null)
                throw new InvalidOperationException(
                    "找不到 DSH 运行时：把 dsh-runtime 放到程序目录的 runtime\\dsh-runtime 下，或设置 LINKBOTS_CS_RUNTIME_DIR（兼容 LINKBOT_RUNTIME_DIR）。");

            var nodeExe = ShellPaths.FirstEnv(env, "LINKBOTS_CS_NODE", "LINKBOT_NODE");
            if (string.IsNullOrWhiteSpace(nodeExe) || !File.Exists(nodeExe))
                nodeExe = ShellPaths.FindNodeExe(appDir, Environment.GetEnvironmentVariable("PATH"));
            if (nodeExe is null)
                throw new InvalidOperationException("找不到 node.exe：把 node.exe 放到 runtime\\ 下，或设置 LINKBOTS_CS_NODE。");

            Directory.CreateDirectory(dshHome);
            Directory.CreateDirectory(workspace);
            var factory = FactorySeed.Present(appDir);
            ProfileBootstrap.Ensure(dshHome, factory ? FactorySeed.Bundles : null);
            if (factory)
            {
                // Copy never overwrites, so an existing DSH home only gains what it lacks; the
                // bundle list is merged too, otherwise a factory plugin added in a later build
                // (dsh-weknora-library) would sit in node_modules and never load. A problem here
                // must not stop the shell: the old DSH home stays as it was.
                try
                {
                    FactorySeed.Copy(appDir, dshHome);
                    ProfileBootstrap.MergeBundles(dshHome, FactorySeed.Bundles);
                }
                catch { }
            }

            var port = HostPort.Pick(Path.Combine(appData, "host-port.json"));

            _host = DshHost.Start(new DshHostOptions
            {
                NodeExe = nodeExe,
                CliJs = Path.Combine(runtimeDir, "node_modules", "@deepseek-ai", "dsh", "lib", "bin.js"),
                DshHome = dshHome,
                Workspace = workspace,
                Port = port,
                LogFile = Path.Combine(appData, "logs", "host.log"),
                OfficeCliDir = Path.Combine(appDir, "officecli"),
            });

            var url = await _host.Url.WaitAsync(TimeSpan.FromSeconds(180));
            if (_closing) return;
            _showingBoot = false;
            _webView.CoreWebView2.Navigate(url);
        }
        catch (Exception error)
        {
            if (!_closing) ShowFailure(error);
        }
    }

    /// <summary>Put the boot page in the WebView2 and wait until it has loaded.</summary>
    private async Task ShowBootPageAsync()
    {
        var core = _webView.CoreWebView2 ?? throw new InvalidOperationException("WebView2 未初始化");
        var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _bootNavigation = loaded;
        _webView.Visible = true;
        _webView.BringToFront();
        core.Navigate(BootPage.Url);
        if (!await loaded.Task)
            throw new InvalidOperationException("无法加载启动页：" + BootPage.Url);
        _showingBoot = true;
        _status.Visible = false;
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        var pending = _bootNavigation;
        if (pending is null) return;
        _bootNavigation = null;
        pending.TrySetResult(e.IsSuccess);
    }

    private void PostBootMessage(string json)
    {
        try { _webView.CoreWebView2?.PostWebMessageAsJson(json); } catch { }
    }

    private async Task EnsureWebViewAsync()
    {
        if (_webView.CoreWebView2 is not null) return;
        var folder = Path.Combine(_appData ?? ShellPaths.AppData(null), "WebView2");
        var environment = await CoreWebView2Environment.CreateAsync(null, folder);
        await _webView.EnsureCoreWebView2Async(environment);
        var core = _webView.CoreWebView2 ?? throw new InvalidOperationException("WebView2 未能初始化");
        core.NavigationStarting += OnNavigationStarting;
        core.NavigationCompleted += OnNavigationCompleted;
        core.NewWindowRequested += OnNewWindowRequested;
        core.WebMessageReceived += OnWebMessage;
        core.SetVirtualHostNameToFolderMapping(BootPage.Host, BootPage.Folder(AppContext.BaseDirectory),
            CoreWebView2HostResourceAccessKind.Allow);
        HookAcceleratorKeys();
        await core.AddScriptToExecuteOnDocumentCreatedAsync(PageInjection.InitScript);
    }

    // The WinForms WebView2 control keeps its CoreWebView2Controller private and exposes no
    // AcceleratorKeyPressed event of its own; subscribe to the controller's event directly, so the
    // shell's shortcuts also work while the DSH page has focus.
    private void HookAcceleratorKeys()
    {
        try
        {
            var field = typeof(WebView2).GetField("_coreWebView2Controller", BindingFlags.NonPublic | BindingFlags.Instance);
            if (field?.GetValue(_webView) is CoreWebView2Controller controller)
                controller.AcceleratorKeyPressed += OnAcceleratorKeyPressed;
        }
        catch { }
    }

    // The window stays on the Host's loopback origin; a link to anywhere else is the user's browser.
    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (IsOwnAddress(e.Uri)) return;
        e.Cancel = true;
        OpenExternal(e.Uri);
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        var core = _webView.CoreWebView2;
        if (core is not null && IsOwnAddress(e.Uri)) { core.Navigate(e.Uri); return; }
        OpenExternal(e.Uri);
    }

    // The page's caption buttons and drag strip (PageInjection.FrameScript) and the boot page's
    // bridge (PageInjection.BootBridgeScript) post their actions here.
    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        // Only the shell's own pages may drive the window: the Host's loopback origin and the boot
        // page. A postMessage from any other document (an iframe, a page reached by a link) is ignored.
        if (!DshOutput.IsLoopbackUrl(e.Source) && !BootPage.IsBootUrl(e.Source)) return;
        string message;
        try { message = e.TryGetWebMessageAsString(); } catch { return; }
        try
        {
            using var doc = JsonDocument.Parse(message);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("source", out var source)) return;
            switch (source.GetString())
            {
                case "linkbot-cs-caption":
                    if (!root.TryGetProperty("act", out var act)) return;
                    switch (act.GetString())
                    {
                        case "min": WindowState = FormWindowState.Minimized; break;
                        case "max": ToggleMaximize(); break;
                        case "close": Close(); break;
                        case "drag": BeginWindowDrag(); break;
                    }
                    break;
                case "linkbot-cs-boot":
                    if (!root.TryGetProperty("cmd", out var cmd)) return;
                    switch (cmd.GetString())
                    {
                        case "retry": _ = RestartAsync(); break;
                        case "openPath":
                            var what = root.TryGetProperty("what", out var target) ? target.GetString() : null;
                            if (what == "logs") OpenPath(Path.Combine(_appData ?? ShellPaths.AppData(null), "logs"));
                            else if (what == "data") OpenPath(_dshHome ?? DefaultDshHome());
                            break;
                    }
                    break;
            }
        }
        catch { }
    }

    private void ToggleMaximize() =>
        WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;

    private const int WM_NCLBUTTONDOWN = 0xA1;
    private const int HTCAPTION = 2;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    private void BeginWindowDrag()
    {
        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
    }

    private static bool IsOwnAddress(string? uri) =>
        DshOutput.IsLoopbackUrl(uri)
        || BootPage.IsBootUrl(uri)
        || (uri is not null && (uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase)
                               || uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)));

    private static void OpenExternal(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private void ShowFailure(Exception error)
    {
        if (IsDisposed) return;
        if (_showingBoot)
        {
            // The boot page has the Electron shell's failure block (启动失败 + message + buttons).
            PostBootMessage(BootPage.ErrorMessage(error.Message));
        }
        else
        {
            // The boot page could not even be loaded (WebView2 missing): fall back to the label.
            if (_status.IsDisposed) return;
            _status.Visible = true;
            _status.BringToFront();
            _status.Text = "启动失败：\n" + error.Message;
            _failActions.Visible = true;
            _failActions.BringToFront();
        }
        if (_host is not null) { _host.Stop(); _host = null; }
    }

    private string DefaultDshHome()
    {
        Func<string, string?> env = name => Environment.GetEnvironmentVariable(name);
        var appData = ShellPaths.AppData(ShellPaths.FirstEnv(env, "LINKBOTS_CS_APP_DATA", "LINKBOT_USER_DATA"));
        return ShellPaths.FirstEnv(env, "LINKBOTS_CS_DSH_HOME", "LINKBOT_DSH_HOME")
            ?? ShellPaths.DefaultDshHome(AppContext.BaseDirectory, appData);
    }

    private static void OpenPath(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch { }
    }

    private async Task RestartAsync()
    {
        // Re-entry guard: a held/pressed-twice shortcut (or the retry button) must not start a
        // second Host while this one is still being replaced.
        if (_restarting) return;
        _restarting = true;
        try
        {
            _host?.Dispose();
            _host = null;
            await StartAsync();
        }
        catch { }
        finally { _restarting = false; }
    }

    private bool _restarting;
    private bool _fullScreen;

    private void ToggleFullScreen()
    {
        _fullScreen = !_fullScreen;
        MaximizedBounds = _fullScreen ? Screen.FromControl(this).Bounds : Screen.FromControl(this).WorkingArea;
        WindowState = _fullScreen ? FormWindowState.Maximized : FormWindowState.Normal;
    }

    // Same shortcuts the Electron shell's (invisible) application menu registers.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        HandleShortcut(keyData) || base.ProcessCmdKey(ref msg, keyData);

    // WebView2 has its own window/focus: WinForms' ProcessCmdKey does not see keys while the page
    // is focused. The control forwards CoreWebView2Controller.AcceleratorKeyPressed for those.
    private void OnAcceleratorKeyPressed(object? sender, CoreWebView2AcceleratorKeyPressedEventArgs e)
    {
        if (e.KeyEventKind is not (CoreWebView2KeyEventKind.KeyDown or CoreWebView2KeyEventKind.SystemKeyDown)) return;
        var keyData = (Keys)e.VirtualKey | Control.ModifierKeys;
        if (HandleShortcut(keyData)) e.Handled = true;
    }

    private bool HandleShortcut(Keys keyData)
    {
        var core = _webView.CoreWebView2;
        switch (keyData)
        {
            case Keys.Control | Keys.Shift | Keys.F5: _ = RestartAsync(); return true;
            case Keys.Control | Keys.Shift | Keys.D: OpenPath(_dshHome ?? DefaultDshHome()); return true;
            case Keys.Control | Keys.Shift | Keys.L: OpenPath(Path.Combine(_appData ?? ShellPaths.AppData(null), "logs")); return true;
            case Keys.Control | Keys.R: core?.Reload(); return true;
            case Keys.F12: core?.OpenDevToolsWindow(); return true;
            case Keys.Control | Keys.D0: _webView.ZoomFactor = 1.0; return true;
            case Keys.Control | Keys.Oemplus: _webView.ZoomFactor = Math.Min(3.0, _webView.ZoomFactor + 0.1); return true;
            case Keys.Control | Keys.Add: _webView.ZoomFactor = Math.Min(3.0, _webView.ZoomFactor + 0.1); return true;
            case Keys.Control | Keys.OemMinus: _webView.ZoomFactor = Math.Max(0.3, _webView.ZoomFactor - 0.1); return true;
            case Keys.Control | Keys.Subtract: _webView.ZoomFactor = Math.Max(0.3, _webView.ZoomFactor - 0.1); return true;
            case Keys.F11: ToggleFullScreen(); return true;
            case Keys.Control | Keys.Q: Close(); return true;
        }
        return false;
    }
}
