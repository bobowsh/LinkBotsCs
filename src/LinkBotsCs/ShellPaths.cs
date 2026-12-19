namespace LinkBotsCs;

/// <summary>
/// Where LinkBotsCs keeps its files and how it finds the DSH runtime it ships.
/// The shell is self-contained: the runtime (node.exe + dsh-runtime) sits next to the exe under
/// runtime\, and its own state under %APPDATA%\LinkBotsCs.
/// </summary>
public static class ShellPaths
{
    /// <summary>The DSH profile this shell boots; the same name the Electron LinkBots shell uses.</summary>
    public const string ProfileName = "linkbot";

    /// <summary>True when <paramref name="dir"/> holds an unpacked DSH installation.</summary>
    public static bool IsRuntimeDir(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return false;
        try { return File.Exists(Path.Combine(dir, "node_modules", "@deepseek-ai", "dsh", "package.json")); }
        catch { return false; }
    }

    /// <summary>The first candidate that holds an unpacked DSH installation, or null.</summary>
    public static string? FindRuntimeDir(IEnumerable<string?> candidates)
    {
        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            string full;
            try { full = Path.GetFullPath(candidate); } catch { continue; }
            if (IsRuntimeDir(full)) return full;
        }
        return null;
    }

    /// <summary>Where the runtime may be, most specific first: next to the exe, then the runtime\ folder.</summary>
    public static IEnumerable<string> RuntimeCandidates(string appDir)
    {
        yield return Path.Combine(appDir, "runtime", "dsh-runtime");
        yield return Path.Combine(appDir, "runtime");
    }

    /// <summary>A node.exe next to the runtime first, then a node on PATH.</summary>
    public static string? FindNodeExe(string appDir, string? pathEnv)
    {
        var bundled = Path.Combine(appDir, "runtime", "node.exe");
        if (File.Exists(bundled)) return bundled;
        foreach (var dir in (pathEnv ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim().Trim('"'), "node.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch { }
        }
        return null;
    }

    /// <summary>The DSH home of this shell: LINKBOTS_CS_DSH_HOME, else &lt;appData&gt;\data.</summary>
    public static string DshHome(string appData, string? envValue) =>
        string.IsNullOrWhiteSpace(envValue) ? Path.Combine(appData, "data") : envValue;

    /// <summary>
    /// The default DSH home of an installed shell: the <c>data</c> folder beside <c>app</c> — an
    /// exe in <c>D:\LinkBots\app</c> gets <c>D:\LinkBots\data</c>. Anywhere else (a dev run) it is
    /// &lt;appData&gt;\data.
    /// </summary>
    public static string DefaultDshHome(string appDir, string appData)
    {
        var trimmed = appDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.Equals(Path.GetFileName(trimmed), "app", StringComparison.OrdinalIgnoreCase))
        {
            var parent = Path.GetDirectoryName(trimmed);
            if (!string.IsNullOrEmpty(parent)) return Path.Combine(parent, "data");
        }
        return Path.Combine(appData, "data");
    }

    /// <summary>The default workspace: LINKBOTS_CS_WORKSPACE, else &lt;dshHome&gt;\workspace.</summary>
    public static string Workspace(string dshHome, string? envValue) =>
        string.IsNullOrWhiteSpace(envValue) ? Path.Combine(dshHome, "workspace") : envValue;

    /// <summary>The shell's own state folder: LINKBOTS_CS_APP_DATA, else %APPDATA%\LinkBotsCs.</summary>
    public static string AppData(string? envValue = null) =>
        string.IsNullOrWhiteSpace(envValue)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LinkBotsCs")
            : envValue;

    /// <summary>The profile directory of the booted profile under a DSH home.</summary>
    public static string ProfileDir(string dshHome) => Path.Combine(dshHome, "profiles", ProfileName);

    /// <summary>
    /// The first non-empty value among the environment variable <paramref name="names"/>: the
    /// LINKBOTS_CS_* name first, then the Electron LinkBots name it replaces (LINKBOT_DSH_HOME,
    /// LINKBOT_WORKSPACE, LINKBOT_NODE, LINKBOT_RUNTIME_DIR, LINKBOT_USER_DATA), so a script
    /// written for the Electron shell keeps working here too.
    /// </summary>
    public static string? FirstEnv(Func<string, string?> read, params string[] names)
    {
        foreach (var name in names)
        {
            var value = read(name);
            if (!string.IsNullOrWhiteSpace(value)) return value;
        }
        return null;
    }
}
