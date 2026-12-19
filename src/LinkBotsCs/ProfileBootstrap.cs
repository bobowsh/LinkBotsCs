using System.Text.Json;

namespace LinkBotsCs;

/// <summary>
/// Creates the <c>linkbot</c> profile in a fresh DSH home. Same files the DSH app-boot
/// <c>initProfile</c> writes (manifest, empty patch layer, pnpm settings); existing files are
/// never touched. Without it a fresh install would stop at "profile linkbot does not exist".
/// </summary>
public static class ProfileBootstrap
{
    /// <summary>The bundles the linkbot profile starts with: DSH's core and DSH Web.</summary>
    public static readonly string[] Bundles = ["@deepseek-ai/dsh-base", "@deepseek-ai/dsh-web-app"];

    private const string PatchTemplate = "# Your patch layer for this dsh profile, applied after every bundle layer:\n# a top-level YAML array of loader patch entries.\n[]\n";

    private const string PnpmWorkspace = "packages:\n  - .\n\nnodeLinker: hoisted\nautoInstallPeers: false\n";

    /// <summary>
    /// Write the missing profile files under <paramref name="dshHome"/>; true when any was created.
    /// <paramref name="extraBundles"/> are the factory bundles (dsh-bots, dsh-screenshot, ...) put
    /// after the two core ones.
    /// </summary>
    public static bool Ensure(string dshHome, IEnumerable<string>? extraBundles = null)
    {
        var dir = ShellPaths.ProfileDir(dshHome);
        Directory.CreateDirectory(dir);
        var created = false;
        var bundles = new List<string>(Bundles);
        if (extraBundles is not null) bundles.AddRange(extraBundles.Where(b => !bundles.Contains(b)));

        var manifest = Path.Combine(dir, "package.json");
        if (!File.Exists(manifest))
        {
            var json = JsonSerializer.Serialize(new
            {
                name = $"dsh-profile-{ShellPaths.ProfileName}",
                @private = true,
                dependencies = new Dictionary<string, string>(),
                dsh = new { profile = new { bundles } },
            }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(manifest, json + "\n");
            created = true;
        }

        var patch = Path.Combine(dir, "cordis.patch.yml");
        if (!File.Exists(patch)) { File.WriteAllText(patch, PatchTemplate); created = true; }

        var workspace = Path.Combine(dir, "pnpm-workspace.yaml");
        if (!File.Exists(workspace)) { File.WriteAllText(workspace, PnpmWorkspace); created = true; }

        return created;
    }
}
