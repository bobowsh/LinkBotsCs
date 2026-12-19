using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LinkBotsCs;

public sealed class DshHostOptions
{
    public required string NodeExe { get; init; }

    /// <summary>&lt;runtime&gt;\node_modules\@deepseek-ai\dsh\lib\bin.js — the DSH CLI entry.</summary>
    public required string CliJs { get; init; }

    public required string DshHome { get; init; }
    public required string Workspace { get; init; }
    public required int Port { get; init; }
    public string Profile { get; init; } = ShellPaths.ProfileName;
    public string? LogFile { get; init; }

    /// <summary>app\officecli: the bundled OfficeCLI tool; its bin is put on PATH and OFFICECLI_BIN set.</summary>
    public string? OfficeCliDir { get; init; }
}

/// <summary>
/// The DSH Host: `node bin.js --profile linkbot --port &lt;p&gt; --no-open`, whose stdout prints the
/// authenticated URL once the web interface is ready. This is the same DSH boot the Electron shell
/// does through its host.mjs; the URL is read from stdout instead of an IPC channel.
/// </summary>
public sealed class DshHost : IDisposable
{
    private const int StderrTailChars = 8 * 1024;

    private static readonly Regex GitConfigKey = new(
        @"^GIT_CONFIG_(?:COUNT|PARAMETERS|(?:KEY|VALUE)_\d+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly Process _process;
    private readonly TaskCompletionSource<string> _url = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly StringBuilder _stderr = new();
    private readonly object _gate = new();
    private readonly string? _logFile;
    private bool _stopped;

    private DshHost(Process process, string? logFile)
    {
        _process = process;
        _logFile = logFile;
    }

    /// <summary>Completes with the Host's authenticated launch URL once it is ready.</summary>
    public Task<string> Url => _url.Task;

    public static DshHost Start(DshHostOptions options)
    {
        var psi = new ProcessStartInfo(options.NodeExe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = options.Workspace,
        };
        psi.ArgumentList.Add(options.CliJs);
        psi.ArgumentList.Add("--profile");
        psi.ArgumentList.Add(options.Profile);
        psi.ArgumentList.Add("--port");
        psi.ArgumentList.Add(options.Port.ToString(CultureInfo.InvariantCulture));
        psi.ArgumentList.Add("--no-open");

        psi.Environment["DSH_HOME"] = options.DshHome;
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DSH_TELEMETRY_DISABLED")))
            psi.Environment["DSH_TELEMETRY_DISABLED"] = "1";
        if (!string.IsNullOrEmpty(options.OfficeCliDir) && Directory.Exists(options.OfficeCliDir))
        {
            var officeCli = options.OfficeCliDir;
            var exe = Path.Combine(officeCli, "runtime", "officecli.exe");
            if (File.Exists(exe)) psi.Environment["OFFICECLI_BIN"] = exe;
            var bin = Path.Combine(officeCli, "bin");
            var oldPath = psi.Environment.TryGetValue("PATH", out var value) ? value : null;
            psi.Environment["PATH"] = string.IsNullOrEmpty(oldPath) ? bin : bin + Path.PathSeparator + oldPath;
        }
        // Command-line Git config inherited from a parent shell breaks DSH's terminal tool
        // (the same scrub the Electron shell's host-process.mjs does).
        foreach (var key in psi.Environment.Keys.Where(key => GitConfigKey.IsMatch(key)).ToList())
            psi.Environment.Remove(key);

        var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var host = new DshHost(process, options.LogFile);

        process.OutputDataReceived += (_, e) => host.OnStdout(e.Data);
        process.ErrorDataReceived += (_, e) => host.OnStderr(e.Data);
        process.Exited += (_, _) => host.OnExited();

        try
        {
            process.Start();
        }
        catch (Exception error)
        {
            host.Dispose();
            throw new InvalidOperationException($"启动 DSH Host 失败：{error.Message}", error);
        }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return host;
    }

    private void OnStdout(string? line)
    {
        if (line is null) return;
        Log("stdout: " + DshOutput.Redact(line));
        if (_url.Task.IsCompleted) return;
        var url = DshOutput.FindAuthenticatedUrl(line);
        if (url is not null && DshOutput.IsLoopbackUrl(url)) _url.TrySetResult(url);
    }

    private void OnStderr(string? line)
    {
        if (line is null) return;
        lock (_gate)
        {
            _stderr.AppendLine(line);
            if (_stderr.Length > StderrTailChars) _stderr.Remove(0, _stderr.Length - StderrTailChars);
        }
        Log("stderr: " + DshOutput.Redact(line));
    }

    private void OnExited()
    {
        if (_url.Task.IsCompleted) return;
        _url.TrySetException(new InvalidOperationException("DSH Host 在给出访问地址前就退出了。\n" + StderrTail()));
    }

    /// <summary>The Host's last stderr, with the launch token hidden.</summary>
    public string StderrTail()
    {
        lock (_gate) return DshOutput.Redact(_stderr.ToString()).Trim();
    }

    private const long MaxLogBytes = 8 * 1024 * 1024; // rotate host.log -> host.log.1 past this, as the Electron shell does

    private void Log(string text)
    {
        if (_logFile is null) return;
        // stdout/stderr arrive on thread-pool threads; one lock keeps the rotate + append together.
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_logFile)!);
                try
                {
                    if (File.Exists(_logFile) && new FileInfo(_logFile).Length > MaxLogBytes)
                        File.Move(_logFile, _logFile + ".1", overwrite: true);
                }
                catch { }
                File.AppendAllText(_logFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}\n");
            }
            catch { }
        }
    }

    /// <summary>End the Host and its child processes (DSH spawns tools of its own).</summary>
    public void Stop()
    {
        if (_stopped) return;
        _stopped = true;
        try { if (!_process.HasExited) _process.Kill(entireProcessTree: true); } catch { }
    }

    public void Dispose()
    {
        Stop();
        try { _process.Dispose(); } catch { }
    }
}
