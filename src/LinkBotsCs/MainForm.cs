using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LinkBotsCs;

/// <summary>
/// The window: a WebView2 that shows DSH's own web interface, after the DSH Host has printed its
/// authenticated URL. There is no other UI beyond the small status line shown while it starts.
/// </summary>
public sealed class MainForm : Form
{
    private readonly WebView2 _webView = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly Label _status = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        Text = "正在启动 LinkBots DSH…",
    };

    private DshHost? _host;
    private bool _closing;
    private string? _appData;

    public MainForm()
    {
        Text = "LinkBots";
        Width = 1280;
        Height = 820;
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;
        // Frameless like the Electron shell: the DSH page draws the 40px caption band itself (see
        // PageInjection.FrameScript) and the caption buttons are its own, not the OS ones.
        FormBorderStyle = FormBorderStyle.None;
        MaximizedBounds = Screen.FromControl(this).WorkingArea;

        Controls.Add(_webView);
        Controls.Add(_status);

        Shown += async (_, _) => await StartAsync();
        FormClosing += (_, _) => { _closing = true; _host?.Dispose(); };
    }

    private async Task StartAsync()
    {
        try
        {
            var appDir = AppContext.BaseDirectory;
            Func<string, string?> env = name => Environment.GetEnvironmentVariable(name);
            var appData = ShellPaths.AppData(ShellPaths.FirstEnv(env, "LINKBOTS_CS_APP_DATA", "LINKBOT_USER_DATA"));
            _appData = appData;
            var dshHome = ShellPaths.DshHome(appData, ShellPaths.FirstEnv(env, "LINKBOTS_CS_DSH_HOME", "LINKBOT_DSH_HOME"));
            var workspace = ShellPaths.Workspace(dshHome, ShellPaths.FirstEnv(env, "LINKBOTS_CS_WORKSPACE", "LINKBOT_WORKSPACE"));

            var runtimeCandidates = new List<string?> { ShellPaths.FirstEnv(env, "LINKBOTS_CS_RUNTIME_DIR", "LINKBOT_RUNTIME_DIR") };
            runtimeCandidates.AddRange(ShellPaths.RuntimeCandidates(appDir));
            var runtimeDir = ShellPaths.FindRuntimeDir(runtimeCandidates);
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
            ProfileBootstrap.Ensure(dshHome);

            _status.Text = "正在启动 DSH…";
            var port = HostPort.Pick(Path.Combine(appData, "host-port.json"));

            _host = DshHost.Start(new DshHostOptions
            {
                NodeExe = nodeExe,
                CliJs = Path.Combine(runtimeDir, "node_modules", "@deepseek-ai", "dsh", "lib", "bin.js"),
                DshHome = dshHome,
                Workspace = workspace,
                Port = port,
                LogFile = Path.Combine(appData, "logs", "host.log"),
            });

            var url = await _host.Url.WaitAsync(TimeSpan.FromSeconds(180));
            if (_closing) return;
            try { await EnsureWebViewAsync(); }
            catch (Exception error)
            {
                throw new InvalidOperationException(
                    "无法初始化 WebView2（需要先安装 Microsoft Edge WebView2 Runtime）：" + error.Message, error);
            }
            if (_closing) return;
            _status.Visible = false;
            _webView.Visible = true;
            _webView.BringToFront();
            _webView.CoreWebView2.Navigate(url);
        }
        catch (Exception error)
        {
            if (!_closing) ShowFailure(error);
        }
    }

    private async Task EnsureWebViewAsync()
    {
        if (_webView.CoreWebView2 is not null) return;
        var folder = Path.Combine(_appData ?? ShellPaths.AppData(null), "WebView2");
        var environment = await CoreWebView2Environment.CreateAsync(null, folder);
        await _webView.EnsureCoreWebView2Async(environment);
        var core = _webView.CoreWebView2 ?? throw new InvalidOperationException("WebView2 未能初始化");
        core.NavigationStarting += OnNavigationStarting;
        core.NewWindowRequested += OnNewWindowRequested;
        core.WebMessageReceived += OnWebMessage;
        await core.AddScriptToExecuteOnDocumentCreatedAsync(PageInjection.InitScript);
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

    // The page's caption buttons and drag strip (PageInjection.FrameScript) post their actions here.
    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string message;
        try { message = e.TryGetWebMessageAsString(); } catch { return; }
        try
        {
            using var doc = JsonDocument.Parse(message);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("source", out var source) || source.GetString() != "linkbot-cs-caption"
                || !root.TryGetProperty("act", out var act)) return;
            switch (act.GetString())
            {
                case "min": WindowState = FormWindowState.Minimized; break;
                case "max": ToggleMaximize(); break;
                case "close": Close(); break;
                case "drag": BeginWindowDrag(); break;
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
        || (uri is not null && (uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase)
                               || uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)));

    private static void OpenExternal(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private void ShowFailure(Exception error)
    {
        if (IsDisposed || _status.IsDisposed) return;
        _status.Visible = true;
        _status.BringToFront();
        _status.Text = "启动失败：\n" + error.Message;
        if (_host is not null) _host.Stop();
    }
}
