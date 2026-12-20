namespace LinkBotsCs;

/// <summary>
/// The factory payload the installer ships beside the app (<c>app\factory</c>): the plugin bundles
/// the LinkBots shell comes with (dsh-bots, dsh-screenshot, dsh-weknora-library, dshmarket, the
/// forge bundle) and the factory skills. A fresh DSH home gets them on first start through
/// ProfileBootstrap.Ensure + Copy; an existing DSH home only gets what it lacks (Copy never
/// overwrites, and MainForm merges the bundles its profile does not list yet).
/// </summary>
public static class FactorySeed
{
    /// <summary>The factory plugin bundles, after DSH's own dsh-base and dsh-web-app.</summary>
    public static readonly string[] Bundles =
    [
        "@kadaliao/dsh-bots", "dsh-screenshot", "dsh-weknora-library", "dshmarket",
        "@deepseek-ai/dsh-experimental-forge-bundle",
    ];

    /// <summary>Whether the install carries a factory payload (the installer stages it).</summary>
    public static bool Present(string appDir) => Directory.Exists(Path.Combine(appDir, "factory"));

    /// <summary>Copy the factory plugins (into the profile's node_modules) and skills (into dshHome\skills).</summary>
    public static bool Copy(string appDir, string dshHome)
    {
        var factory = Path.Combine(appDir, "factory");
        if (!Directory.Exists(factory)) return false;
        CopyDirectory(Path.Combine(factory, "plugins"), Path.Combine(ShellPaths.ProfileDir(dshHome), "node_modules"));
        CopyDirectory(Path.Combine(factory, "skills"), Path.Combine(dshHome, "skills"));
        return true;
    }

    /// <summary>Copy every file under <paramref name="from"/> into <paramref name="to"/>, merging; never overwrite.</summary>
    public static void CopyDirectory(string from, string to)
    {
        if (!Directory.Exists(from)) return;
        Directory.CreateDirectory(to);
        foreach (var dir in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, dir)));
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var dest = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            if (!File.Exists(dest)) File.Copy(file, dest);
        }
    }
}
