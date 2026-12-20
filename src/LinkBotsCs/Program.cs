using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LinkBotsCs;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Single instance, like the Electron shell: a second launch brings the first window forward
        // instead of starting a second DSH Host (two Hosts would fight over host-port.json).
        using var mutex = new Mutex(true, @"Local\LinkBotsCs", out var createdNew);
        if (!createdNew)
        {
            BringExistingToFront();
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
    }

    private static void BringExistingToFront()
    {
        // Look the same image up by name (LinkBots), then keep only the one running this very exe
        // (same full path). The Electron LinkBots shell shares the name but lives elsewhere, so a
        // path check avoids raising the wrong window; nothing here hard-codes the exe name.
        var selfPath = Environment.ProcessPath;
        foreach (var process in Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName))
        {
            if (process.Id == Environment.ProcessId || process.MainWindowHandle == IntPtr.Zero) continue;
            if (selfPath is not null && !string.Equals(SafePath(process), selfPath, StringComparison.OrdinalIgnoreCase)) continue;
            ShowWindow(process.MainWindowHandle, SW_RESTORE);
            SetForegroundWindow(process.MainWindowHandle);
            return;
        }
    }

    private static string? SafePath(Process process)
    {
        try { return process.MainModule?.FileName; } catch { return null; }
    }

    private const int SW_RESTORE = 9;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
