using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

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

    // JsonNode.ToJsonString needs a resolver on .NET 8: the reflection one, so the profile manifest
    // keeps its own shape (the shell reads it back with JsonDocument).
    private static readonly JsonSerializerOptions ManifestJson = new()
    {
        WriteIndented = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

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

    /// <summary>
    /// Add the factory bundles an existing profile does not list yet, keeping the ones it already has
    /// (and their order) and appending the new ones. A profile from an earlier build keeps its old
    /// bundle list — DSH writes it only into a new profile — so a factory plugin added to a later
    /// build (dsh-weknora-library) would otherwise never load on an upgraded install.
    /// </summary>
    /// <returns>true when the manifest was changed.</returns>
    public static bool MergeBundles(string dshHome, IEnumerable<string> bundles)
    {
        // Never let a manifest we cannot read or write stop the shell from starting: every failure
        // leaves the manifest exactly as it was and reports "nothing changed".
        try
        {
            var manifest = Path.Combine(ShellPaths.ProfileDir(dshHome), "package.json");
            if (!File.Exists(manifest)) return false;
            if (JsonNode.Parse(File.ReadAllText(manifest)) is not JsonObject root) return false;

            if (!root.TryGetPropertyValue("dsh", out var dshNode))
            {
                dshNode = new JsonObject();
                root["dsh"] = dshNode;
            }
            if (dshNode is not JsonObject dsh) return false;
            if (!dsh.TryGetPropertyValue("profile", out var profileNode))
            {
                profileNode = new JsonObject();
                dsh["profile"] = profileNode;
            }
            if (profileNode is not JsonObject profile) return false;

            var listed = new List<string>();
            if (profile.TryGetPropertyValue("bundles", out var bundlesNode))
            {
                if (bundlesNode is not JsonArray array) return false;
                foreach (var entry in array)
                {
                    // A bundle list we do not understand is left alone, not rewritten.
                    if (entry is not JsonValue value || !value.TryGetValue<string>(out var name)) return false;
                    if (name.Length > 0) listed.Add(name);
                }
            }

            var merged = new List<string>(listed);
            merged.AddRange(bundles.Where(name => !merged.Contains(name)));
            if (merged.SequenceEqual(listed)) return false;

            var next = new JsonArray();
            foreach (var name in merged) next.Add(name);
            profile["bundles"] = next;
            // Write beside it, then swap: a crash or a full disk mid-write must not leave DSH with a
            // half-written profile manifest.
            var temp = manifest + ".tmp";
            File.WriteAllText(temp, root.ToJsonString(ManifestJson) + "\n");
            File.Move(temp, manifest, overwrite: true);
            return true;
        }
        catch { return false; }
    }
}
