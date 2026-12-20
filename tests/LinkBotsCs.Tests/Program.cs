using System.Text.Json;
using LinkBotsCs;

// A tiny self-contained test runner: no test framework packages, so it builds and runs offline
// with just the .NET SDK (dotnet run --project tests/LinkBotsCs.Tests).

var passed = 0;
var failures = new List<string>();

void Check(bool condition, string name)
{
    if (condition) { passed++; }
    else { failures.Add(name); Console.WriteLine($"FAIL: {name}"); }
}

var temp = Path.Combine(Path.GetTempPath(), "linkbotscs-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);

try
{
    // ---- DshOutput.FindAuthenticatedUrl ----
    Check(DshOutput.FindAuthenticatedUrl("dsh web: http://127.0.0.1:3600/?token=abc") == "http://127.0.0.1:3600/?token=abc",
        "FindAuthenticatedUrl parses the dsh web URL line");
    Check(DshOutput.FindAuthenticatedUrl("some prefix dsh web: http://127.0.0.1:3600/?token=abc") == "http://127.0.0.1:3600/?token=abc",
        "FindAuthenticatedUrl finds the URL after a prefix");
    Check(DshOutput.FindAuthenticatedUrl("dsh web: http://127.0.0.1:3600/?token=abc   ") == "http://127.0.0.1:3600/?token=abc",
        "FindAuthenticatedUrl drops trailing whitespace");
    Check(DshOutput.FindAuthenticatedUrl("nothing to see here") is null, "FindAuthenticatedUrl ignores other lines");
    Check(DshOutput.FindAuthenticatedUrl("") is null, "FindAuthenticatedUrl ignores an empty line");
    Check(DshOutput.FindAuthenticatedUrl(null) is null, "FindAuthenticatedUrl tolerates null");

    // ---- DshOutput.IsLoopbackUrl ----
    Check(DshOutput.IsLoopbackUrl("http://127.0.0.1:3600/?token=x"), "IsLoopbackUrl accepts 127.0.0.1");
    Check(DshOutput.IsLoopbackUrl("http://localhost:3600/"), "IsLoopbackUrl accepts localhost");
    Check(!DshOutput.IsLoopbackUrl("https://example.com/"), "IsLoopbackUrl rejects a remote URL");
    Check(!DshOutput.IsLoopbackUrl("not a url"), "IsLoopbackUrl rejects a non-URL");
    Check(!DshOutput.IsLoopbackUrl(null), "IsLoopbackUrl rejects null");

    // ---- DshOutput.Redact ----
    Check(DshOutput.Redact("dsh web: http://127.0.0.1:3600/?token=secret123") == "dsh web: http://127.0.0.1:3600/?token=<hidden>",
        "Redact hides the token");
    Check(DshOutput.Redact("no token here") == "no token here", "Redact leaves other text alone");
    Check(DshOutput.Redact(null) == "", "Redact tolerates null");
    Check(DshOutput.Redact("http://user:pass@example.com/x") == "http://<hidden>@example.com/x",
        "Redact hides basic-auth credentials");

    // ---- HostPort.Parse ----
    Check(HostPort.Parse("{\"port\":3600}") == 3600, "HostPort.Parse reads the port");
    Check(HostPort.Parse("{\"port\":0}") is null, "HostPort.Parse rejects 0");
    Check(HostPort.Parse("{\"port\":70000}") is null, "HostPort.Parse rejects out of range");
    Check(HostPort.Parse("{}") is null, "HostPort.Parse misses a missing port");
    Check(HostPort.Parse("not json") is null, "HostPort.Parse tolerates junk");
    Check(HostPort.Parse(null) is null, "HostPort.Parse tolerates null");

    // ---- HostPort.Pick ----
    var portFile = Path.Combine(temp, "host-port.json");
    File.WriteAllText(portFile, "{\"port\":12345}\n");
    var pickedSame = HostPort.Pick(portFile, p => p == 12345, () => 23456);
    Check(pickedSame == 12345, "HostPort.Pick reuses a saved free port");
    Check(HostPort.Parse(File.ReadAllText(portFile)) == 12345, "HostPort.Pick leaves the file when the port is reused");
    var pickedNew = HostPort.Pick(portFile, _ => false, () => 23456);
    Check(pickedNew == 23456, "HostPort.Pick takes a new port when the saved one is busy");
    Check(HostPort.Parse(File.ReadAllText(portFile)) == 23456, "HostPort.Pick saves the new port");
    var freshFile = Path.Combine(temp, "sub", "host-port.json");
    Check(HostPort.Pick(freshFile, _ => false, () => 30000) == 30000, "HostPort.Pick writes a missing port file");
    Check(File.Exists(freshFile), "HostPort.Pick creates the folder for the port file");

    // ---- ShellPaths ----
    var rt = Path.Combine(temp, "rt");
    Directory.CreateDirectory(Path.Combine(rt, "node_modules", "@deepseek-ai", "dsh"));
    File.WriteAllText(Path.Combine(rt, "node_modules", "@deepseek-ai", "dsh", "package.json"), "{}");
    Check(ShellPaths.IsRuntimeDir(rt), "IsRuntimeDir finds an unpacked DSH runtime");
    Check(!ShellPaths.IsRuntimeDir(temp), "IsRuntimeDir rejects a folder without the runtime");
    Check(ShellPaths.FindRuntimeDir(new[] { Path.Combine(temp, "nope"), rt }) == Path.GetFullPath(rt),
        "FindRuntimeDir returns the first candidate that is a runtime");
    Check(ShellPaths.FindRuntimeDir(new[] { Path.Combine(temp, "nope") }) is null, "FindRuntimeDir returns null when nothing matches");

    Check(ShellPaths.DshHome("C:\\appdata", null) == Path.Combine("C:\\appdata", "data"), "DshHome defaults under appData");
    Check(ShellPaths.DshHome("C:\\appdata", "D:\\mydsh") == "D:\\mydsh", "DshHome honours the override");
    Check(ShellPaths.DefaultDshHome("D:\\LinkBots\\app", "C:\\appdata") == "D:\\LinkBots\\data",
        "DefaultDshHome: the app folder gets its data sibling");
    Check(ShellPaths.DefaultDshHome("D:\\LinkBots\\app\\", "C:\\appdata") == "D:\\LinkBots\\data",
        "DefaultDshHome tolerates a trailing separator");
    Check(ShellPaths.DefaultDshHome("C:\\dev\\dist", "C:\\appdata") == Path.Combine("C:\\appdata", "data"),
        "DefaultDshHome falls back to appData for a non-app folder");
    Check(ShellPaths.Workspace("D:\\mydsh", null) == Path.Combine("D:\\mydsh", "workspace"), "Workspace defaults under the DSH home");
    Check(ShellPaths.Workspace("D:\\mydsh", "E:\\ws") == "E:\\ws", "Workspace honours the override");
    Check(ShellPaths.AppData("E:\\state") == "E:\\state", "AppData honours the override");

    var nodeDir = Path.Combine(temp, "app");
    Directory.CreateDirectory(Path.Combine(nodeDir, "runtime"));
    File.WriteAllText(Path.Combine(nodeDir, "runtime", "node.exe"), "");
    Check(ShellPaths.FindNodeExe(nodeDir, "") == Path.Combine(nodeDir, "runtime", "node.exe"),
        "FindNodeExe finds the bundled node.exe first");
    var pathDir = Path.Combine(temp, "onpath");
    Directory.CreateDirectory(pathDir);
    File.WriteAllText(Path.Combine(pathDir, "node.exe"), "");
    Check(ShellPaths.FindNodeExe(Path.Combine(temp, "emptyapp"), pathDir) == Path.Combine(pathDir, "node.exe"),
        "FindNodeExe falls back to node.exe on PATH");
    Check(ShellPaths.FindNodeExe(Path.Combine(temp, "emptyapp"), "") is null, "FindNodeExe returns null when there is none");

    // ---- ProfileBootstrap ----
    var home = Path.Combine(temp, "dshhome");
    Check(ProfileBootstrap.Ensure(home), "ProfileBootstrap writes a missing profile");
    var manifestText = File.ReadAllText(Path.Combine(home, "profiles", "linkbot", "package.json"));
    Check(manifestText.Contains("@deepseek-ai/dsh-base") && manifestText.Contains("@deepseek-ai/dsh-web-app"),
        "ProfileBootstrap manifest carries the base and web-app bundles");
    Check(File.Exists(Path.Combine(home, "profiles", "linkbot", "cordis.patch.yml")), "ProfileBootstrap writes the patch layer");
    Check(File.Exists(Path.Combine(home, "profiles", "linkbot", "pnpm-workspace.yaml")), "ProfileBootstrap writes pnpm-workspace.yaml");
    Check(!ProfileBootstrap.Ensure(home), "ProfileBootstrap is a no-op on an existing profile");

    // ---- factory seed: extra bundles in the manifest, plugin/skill copy ----
    Check(FactorySeed.Bundles.Contains("@kadaliao/dsh-bots") && FactorySeed.Bundles.Contains("dsh-screenshot")
        && FactorySeed.Bundles.Contains("dshmarket"), "FactorySeed.Bundles carries the LinkBots factory bundles");
    Check(FactorySeed.Bundles.Contains("dsh-weknora-library"),
        "FactorySeed.Bundles carries the weknora library plugin (its sidebar entry)");
    Check(Array.IndexOf(FactorySeed.Bundles, "dsh-weknora-library") >= 0
        && Array.IndexOf(FactorySeed.Bundles, "dsh-weknora-library") < Array.IndexOf(FactorySeed.Bundles, "dshmarket")
        && FactorySeed.Bundles.Contains("dsh-screenshot") && FactorySeed.Bundles.Contains("dshmarket"),
        "FactorySeed.Bundles lists weknora before dshmarket (stable factory order)");
    var home2 = Path.Combine(temp, "dshhome2");
    Check(ProfileBootstrap.Ensure(home2, FactorySeed.Bundles), "ProfileBootstrap accepts factory bundles");
    var manifest2 = File.ReadAllText(Path.Combine(home2, "profiles", "linkbot", "package.json"));
    Check(manifest2.Contains("@kadaliao/dsh-bots") && manifest2.Contains("@deepseek-ai/dsh-base"),
        "ProfileBootstrap manifest carries the factory bundles after the core ones");
    Check(manifest2.Contains("dsh-weknora-library"), "ProfileBootstrap manifest lists the weknora library bundle");

    // ---- ProfileBootstrap.MergeBundles: an upgraded install gains a factory bundle it lacks ----
    var home3 = Path.Combine(temp, "dshhome3");
    Check(ProfileBootstrap.Ensure(home3, new[] { "@kadaliao/dsh-bots", "dshmarket" }),
        "ProfileBootstrap writes a profile from an earlier build");
    var manifest3 = Path.Combine(home3, "profiles", "linkbot", "package.json");
    var before3 = File.ReadAllText(manifest3);
    Check(!before3.Contains("dsh-weknora-library"), "the earlier-build profile does not list weknora yet");
    Check(ProfileBootstrap.MergeBundles(home3, FactorySeed.Bundles), "MergeBundles adds the missing factory bundles");
    var merged3 = File.ReadAllText(manifest3);
    Check(merged3.Contains("dsh-weknora-library"), "MergeBundles writes the weknora library bundle");
    using (var mergedJson = JsonDocument.Parse(merged3))
    {
        var bundles = mergedJson.RootElement.GetProperty("dsh").GetProperty("profile").GetProperty("bundles")
            .EnumerateArray().Select(entry => entry.GetString()!).ToList();
        Check(bundles.SequenceEqual(new[]
            {
                "@deepseek-ai/dsh-base", "@deepseek-ai/dsh-web-app", "@kadaliao/dsh-bots", "dshmarket",
                "dsh-screenshot", "dsh-weknora-library", "@deepseek-ai/dsh-experimental-forge-bundle",
            }),
            "MergeBundles keeps the listed order and appends exactly the missing factory bundles");
        Check(bundles.Distinct().Count() == bundles.Count, "MergeBundles adds no duplicate bundle");
    }
    Check(!ProfileBootstrap.MergeBundles(home3, FactorySeed.Bundles), "MergeBundles is a no-op once every bundle is listed");
    Check(!ProfileBootstrap.MergeBundles(Path.Combine(temp, "nomerged"), FactorySeed.Bundles),
        "MergeBundles does nothing without a profile manifest");

    // MergeBundles keeps everything else in a real manifest: dependencies, other dsh fields, extras.
    var home4 = Path.Combine(temp, "dshhome4");
    Directory.CreateDirectory(Path.Combine(home4, "profiles", "linkbot"));
    var manifest4 = Path.Combine(home4, "profiles", "linkbot", "package.json");
    var seed4 = """
        {
          "name": "dsh-profile-linkbot",
          "private": true,
          "version": "9.9.9",
          "dependencies": { "dsh-screenshot": "link:D:/x/dsh-screenshot" },
          "extra": { "keep": [1, 2], "note": "user data" },
          "dsh": { "profile": { "bundles": ["@deepseek-ai/dsh-base"] }, "other": { "a": true } }
        }
        """;
    File.WriteAllText(manifest4, seed4);
    Check(ProfileBootstrap.MergeBundles(home4, FactorySeed.Bundles), "MergeBundles adds bundles to a profile with other fields");
    using (var kept = JsonDocument.Parse(File.ReadAllText(manifest4)))
    {
        var root4 = kept.RootElement;
        Check(root4.GetProperty("name").GetString() == "dsh-profile-linkbot"
            && root4.GetProperty("private").GetBoolean()
            && root4.GetProperty("version").GetString() == "9.9.9",
            "MergeBundles keeps the manifest's name/private/version");
        Check(root4.GetProperty("dependencies").GetProperty("dsh-screenshot").GetString() == "link:D:/x/dsh-screenshot",
            "MergeBundles keeps the manifest's dependencies");
        Check(root4.GetProperty("extra").GetProperty("note").GetString() == "user data"
            && root4.GetProperty("extra").GetProperty("keep").GetArrayLength() == 2,
            "MergeBundles keeps unknown extra fields");
        Check(root4.GetProperty("dsh").GetProperty("other").GetProperty("a").GetBoolean(),
            "MergeBundles keeps the other dsh fields");
        var bundles4 = root4.GetProperty("dsh").GetProperty("profile").GetProperty("bundles")
            .EnumerateArray().Select(entry => entry.GetString()!).ToList();
        Check(bundles4.SequenceEqual(new[] { "@deepseek-ai/dsh-base" }.Concat(FactorySeed.Bundles)),
            "MergeBundles appends the factory bundles after the one the profile had");
    }

    // A manifest MergeBundles cannot understand is left byte-for-byte alone.
    var brokenHome = Path.Combine(temp, "dshhome-broken");
    Directory.CreateDirectory(Path.Combine(brokenHome, "profiles", "linkbot"));
    var brokenManifest = Path.Combine(brokenHome, "profiles", "linkbot", "package.json");
    File.WriteAllText(brokenManifest, "not json");
    Check(!ProfileBootstrap.MergeBundles(brokenHome, FactorySeed.Bundles),
        "MergeBundles leaves an unreadable manifest alone");
    Check(File.ReadAllText(brokenManifest) == "not json",
        "MergeBundles does not rewrite an unreadable manifest");

    var oddHome = Path.Combine(temp, "dshhome-odd");
    Directory.CreateDirectory(Path.Combine(oddHome, "profiles", "linkbot"));
    var oddManifest = Path.Combine(oddHome, "profiles", "linkbot", "package.json");
    foreach (var odd in new[]
             {
                 "[]", "\"a string\"", "{\"dsh\":\"text\"}", "{\"dsh\":{\"profile\":\"text\"}}",
                 "{\"dsh\":{\"profile\":{\"bundles\":\"x\"}}}",
                 "{\"dsh\":{\"profile\":{\"bundles\":[\"a\",5]}}}",
                 "{\"dsh\":{\"profile\":{\"bundles\":[null]}}}",
             })
    {
        File.WriteAllText(oddManifest, odd);
        Check(!ProfileBootstrap.MergeBundles(oddHome, FactorySeed.Bundles), "MergeBundles leaves a manifest it cannot read alone: " + odd);
        Check(File.ReadAllText(oddManifest) == odd, "MergeBundles does not rewrite that manifest: " + odd);
        Check(!File.Exists(oddManifest + ".tmp"), "MergeBundles leaves no temp file behind: " + odd);
    }

    // A manifest that cannot be written (read-only file) must not throw out of MergeBundles.
    var roHome = Path.Combine(temp, "dshhome-readonly");
    Directory.CreateDirectory(Path.Combine(roHome, "profiles", "linkbot"));
    var roManifest = Path.Combine(roHome, "profiles", "linkbot", "package.json");
    File.WriteAllText(roManifest, "{\"dsh\":{\"profile\":{\"bundles\":[\"@deepseek-ai/dsh-base\"]}}}");
    File.SetAttributes(roManifest, FileAttributes.ReadOnly);
    bool roThrew = false;
    try { ProfileBootstrap.MergeBundles(roHome, FactorySeed.Bundles); }
    catch { roThrew = true; }
    finally { File.SetAttributes(roManifest, FileAttributes.Normal); }
    Check(!roThrew, "MergeBundles swallows a write failure instead of breaking startup");
    Check(!File.ReadAllText(roManifest).Contains("dsh-weknora-library"),
        "a read-only manifest is left as it was");

    // The write is atomic: the manifest is replaced from a sibling temp file, so no half-written
    // profile is ever left behind (and no .tmp survives a successful merge).
    var atomicHome = Path.Combine(temp, "dshhome-atomic");
    Directory.CreateDirectory(Path.Combine(atomicHome, "profiles", "linkbot"));
    var atomicManifest = Path.Combine(atomicHome, "profiles", "linkbot", "package.json");
    File.WriteAllText(atomicManifest, "{\"dsh\":{\"profile\":{\"bundles\":[\"@deepseek-ai/dsh-base\"]}}}");
    Check(ProfileBootstrap.MergeBundles(atomicHome, FactorySeed.Bundles), "MergeBundles writes the atomic manifest");
    Check(File.Exists(atomicManifest) && !File.Exists(atomicManifest + ".tmp"),
        "MergeBundles leaves no .tmp file after a successful merge");
    using (var atomicJson = JsonDocument.Parse(File.ReadAllText(atomicManifest)))
        Check(atomicJson.RootElement.GetProperty("dsh").GetProperty("profile").GetProperty("bundles")
                .EnumerateArray().Any(entry => entry.GetString() == "dsh-weknora-library"),
            "the atomic manifest carries the merged bundles");

    var appDir = Path.Combine(temp, "app");
    Directory.CreateDirectory(Path.Combine(appDir, "factory", "plugins", "demo-plugin"));
    File.WriteAllText(Path.Combine(appDir, "factory", "plugins", "demo-plugin", "package.json"), "{}");
    Directory.CreateDirectory(Path.Combine(appDir, "factory", "skills", "demo-skill"));
    File.WriteAllText(Path.Combine(appDir, "factory", "skills", "demo-skill", "SKILL.md"), "# demo");
    Check(FactorySeed.Present(appDir), "FactorySeed.Present sees the factory folder");
    Check(FactorySeed.Copy(appDir, home2), "FactorySeed.Copy copies the factory payload");
    Check(File.Exists(Path.Combine(home2, "profiles", "linkbot", "node_modules", "demo-plugin", "package.json")),
        "FactorySeed.Copy puts factory plugins into the profile node_modules");
    Check(File.Exists(Path.Combine(home2, "skills", "demo-skill", "SKILL.md")),
        "FactorySeed.Copy puts factory skills into dshHome\\skills");
    Check(!FactorySeed.Present(Path.Combine(temp, "noapp")), "FactorySeed.Present is false without a factory folder");

    // ---- ShellPaths.FirstEnv: LINKBOTS_CS_* name first, then the Electron LINKBOT_* name ----
    var envMap = new Dictionary<string, string?>
    {
        ["LINKBOT_DSH_HOME"] = "D:\\old-home",
        ["LINKBOTS_CS_DSH_HOME"] = "E:\\new-home",
        ["LINKBOT_WORKSPACE"] = "D:\\old-ws",
        ["EMPTY_VAR"] = "   ",
    };
    string? Read(string name) => envMap.TryGetValue(name, out var v) ? v : null;
    Check(ShellPaths.FirstEnv(Read, "LINKBOTS_CS_DSH_HOME", "LINKBOT_DSH_HOME") == "E:\\new-home",
        "FirstEnv prefers the LINKBOTS_CS_* name");
    Check(ShellPaths.FirstEnv(Read, "LINKBOTS_CS_WORKSPACE", "LINKBOT_WORKSPACE") == "D:\\old-ws",
        "FirstEnv falls back to the Electron LINKBOT_* name");
    Check(ShellPaths.FirstEnv(Read, "LINKBOTS_CS_NODE", "LINKBOT_NODE") is null,
        "FirstEnv returns null when none is set");
    Check(ShellPaths.FirstEnv(Read, "EMPTY_VAR", "LINKBOT_WORKSPACE") == "D:\\old-ws",
        "FirstEnv skips a blank value");

    // ---- PageInjection ----
    Check(PageInjection.InitScript.Contains("dshDesktop"), "PageInjection sets the dshDesktop marker");
    Check(PageInjection.HideOfficialEntriesScript.Contains("dsw-icon-user-outline-medium")
        && PageInjection.HideOfficialEntriesScript.Contains("dsw-icon-paper-plane-outline-medium"),
        "PageInjection hides the sign-in and feedback menu items by icon");
    Check(PageInjection.HideOfficialEntriesScript.Contains("role=\"menu\"")
        && PageInjection.HideOfficialEntriesScript.Contains("role=\"menuitem\""),
        "PageInjection scopes the hiding rules to menu items");
    Check(PageInjection.FrameScript.Contains("data-windows-titlebar"), "PageInjection marks the windows titlebar band");
    Check(PageInjection.FrameScript.Contains("linkbot-cs-caption"), "PageInjection adds the caption buttons");

    // ---- WindowBorder ----
    Check(WindowBorder.Thickness == 1, "WindowBorder is one pixel thick");
    Check(WindowBorder.BorderBounds(new Size(800, 600)) == new Rectangle(0, 0, 799, 599),
        "WindowBorder.BorderBounds is the client edge ring");
    Check(WindowBorder.BorderColor == Color.FromArgb(0xB4, 0xB4, 0xB4), "WindowBorder uses the Electron edge grey");
    Check(WindowBorder.ClassStyleDropShadow == 0x00020000, "WindowBorder asks for the system drop shadow");
    using (var bmp = new Bitmap(20, 12))
    using (var g = Graphics.FromImage(bmp))
    {
        g.Clear(Color.White);
        WindowBorder.Paint(g, new Size(20, 12));
        Check(bmp.GetPixel(0, 0) == WindowBorder.BorderColor, "WindowBorder.Paint paints the top-left edge");
        Check(bmp.GetPixel(19, 6) == WindowBorder.BorderColor, "WindowBorder.Paint paints the right edge");
        Check(bmp.GetPixel(10, 6).ToArgb() == Color.FromArgb(255, 255, 255, 255).ToArgb(),
            "WindowBorder.Paint leaves the middle alone");
    }
    using (var tiny = new Bitmap(2, 2))
    using (var tg = Graphics.FromImage(tiny))
    {
        WindowBorder.Paint(tg, new Size(1, 1)); // too small for a ring: must not throw
        Check(true, "WindowBorder.Paint tolerates a tiny client area");
    }

    // ---- BootPage: the Electron LinkBots boot page served over a virtual host ----
    Check(BootPage.Url == "https://linkbotcs.boot/boot.html", "BootPage.Url is the virtual-host boot page");
    Check(BootPage.IsBootUrl(BootPage.Url), "BootPage.IsBootUrl accepts the boot page");
    Check(BootPage.IsBootUrl("https://linkbotcs.boot/boot.css"), "BootPage.IsBootUrl accepts a boot asset");
    Check(!BootPage.IsBootUrl("https://example.com/boot.html"), "BootPage.IsBootUrl rejects another host");
    Check(!BootPage.IsBootUrl("http://linkbotcs.boot/boot.html"), "BootPage.IsBootUrl rejects plain http");
    Check(!BootPage.IsBootUrl("http://127.0.0.1:3600/?token=x"), "BootPage.IsBootUrl rejects a loopback URL");
    Check(!BootPage.IsBootUrl(null), "BootPage.IsBootUrl rejects null");
    using (var bootStatus = JsonDocument.Parse(BootPage.StatusMessage("正在启动 DSH…")))
        Check(bootStatus.RootElement.GetProperty("text").GetString() == "正在启动 DSH…",
            "BootPage.StatusMessage carries the progress text");
    using (var bootError = JsonDocument.Parse(BootPage.ErrorMessage("boom")))
        Check(bootError.RootElement.GetProperty("error").GetString() == "boom",
            "BootPage.ErrorMessage carries the failure text");
    using (var bootKernel = JsonDocument.Parse(BootPage.KernelMessage("dsh 内核 0.2.2-rc.5")))
        Check(bootKernel.RootElement.GetProperty("kernel").GetString() == "dsh 内核 0.2.2-rc.5"
            && bootKernel.RootElement.GetProperty("source").GetString() == "linkbot-cs-kernel",
            "BootPage.KernelMessage carries the kernel line and marks it a shell message");

    // ---- DshVersion: the kernel version of the runtime on disk, never a constant ----
    var versionRt = Path.Combine(temp, "version-rt");
    var dshPkgDir = Path.Combine(versionRt, "node_modules", "@deepseek-ai", "dsh");
    Directory.CreateDirectory(dshPkgDir);
    File.WriteAllText(Path.Combine(dshPkgDir, "package.json"),
        "{\"name\":\"@deepseek-ai/dsh\",\"version\":\"0.2.2-rc.5\"}");
    Check(DshVersion.Read(versionRt) == "0.2.2-rc.5", "DshVersion reads the shipped dsh package version");
    Check(DshVersion.Label("0.2.2-rc.5") == "dsh 内核 0.2.2-rc.5", "DshVersion.Label names the kernel and its version");
    File.WriteAllText(Path.Combine(versionRt, "runtime.json"), "{\"dsh\":\"9.9.9\"}");
    Check(DshVersion.Read(versionRt) == "0.2.2-rc.5", "DshVersion prefers the package over runtime.json");

    var fallbackRt = Path.Combine(temp, "version-fallback");
    Directory.CreateDirectory(fallbackRt);
    File.WriteAllText(Path.Combine(fallbackRt, "runtime.json"), "{\"dsh\":\"0.3.0\"}");
    Check(DshVersion.Read(fallbackRt) == "0.3.0", "DshVersion falls back to runtime.json without the package");

    var noVersionRt = Path.Combine(temp, "version-none");
    Directory.CreateDirectory(Path.Combine(noVersionRt, "node_modules", "@deepseek-ai", "dsh"));
    File.WriteAllText(Path.Combine(noVersionRt, "node_modules", "@deepseek-ai", "dsh", "package.json"), "{}");
    Check(DshVersion.Read(noVersionRt) is null, "DshVersion returns null when the version is missing");
    Check(DshVersion.Read(Path.Combine(temp, "no-runtime")) is null, "DshVersion tolerates a missing runtime");
    Check(DshVersion.Read(null) is null, "DshVersion tolerates null");
    Check(DshVersion.Label(null) == "dsh 内核", "DshVersion.Label still names the kernel without a version");
    Check(DshVersion.Label("  ") == "dsh 内核", "DshVersion.Label ignores a blank version");
    Check(DshVersion.Label(" 1.2.3 ") == "dsh 内核 1.2.3", "DshVersion.Label trims the version");

    File.WriteAllText(Path.Combine(versionRt, "runtime.json"), "not json");
    Check(DshVersion.Read(versionRt) == "0.2.2-rc.5", "DshVersion tolerates a broken runtime.json when the package has it");
    File.WriteAllText(Path.Combine(fallbackRt, "runtime.json"), "not json");
    Check(DshVersion.Read(fallbackRt) is null, "DshVersion tolerates a broken runtime.json");
    Check(PageInjection.BootBridgeScript.Contains("window.linkbot"), "BootBridgeScript defines window.linkbot");
    Check(PageInjection.BootBridgeScript.Contains("onStatus") && PageInjection.BootBridgeScript.Contains("retry")
        && PageInjection.BootBridgeScript.Contains("openPath"), "BootBridgeScript exposes onStatus/retry/openPath");
    Check(PageInjection.InitScript.Contains("window.linkbot"), "InitScript includes the boot bridge");
    Check(PageInjection.BootChromeScript.Contains("linkbot-cs-caption") && PageInjection.BootChromeScript.Contains("boot-chrome.css"),
        "BootChromeScript adds the caption buttons over the boot page via boot-chrome.css");
    Check(PageInjection.BootChromeScript.Contains("linkbot-cs-kernel") && PageInjection.BootChromeScript.Contains("payload.kernel")
        && PageInjection.BootChromeScript.Contains("line.textContent = kernel")
        && !PageInjection.BootChromeScript.Contains("innerHTML = kernel"),
        "BootChromeScript adds the DSH kernel line and fills it as text (never as HTML)");
    Check(PageInjection.BootBridgeScript.Contains("payload.source) return"),
        "BootBridgeScript keeps shell-only messages away from the page's onStatus listeners");
    Check(PageInjection.BootChromeScript.Contains("payload.source !== 'linkbot-cs-kernel'"),
        "BootChromeScript only takes kernel messages marked as its own");
    Check(PageInjection.FrameScript.Contains("location.hostname === 'linkbotcs.boot'"),
        "FrameScript leaves the boot page to BootChromeScript (its CSP blocks an injected style)");

    // ---- BotsStartupScript: enter the Bots view if dsh-bots' own startup entry missed it ----
    Check(PageInjection.InitScript.Contains("button[aria-label=\"Bots\"]"),
        "InitScript carries the Bots startup fallback");
    Check(PageInjection.BotsStartupScript.Contains("location.hostname === 'linkbotcs.boot'"),
        "BotsStartupScript leaves the boot page alone");
    Check(PageInjection.BotsStartupScript.Contains("[data-global-panel]"),
        "BotsStartupScript checks whether a central panel is already shown");
    Check(PageInjection.BotsStartupScript.Contains("nav.click()"),
        "BotsStartupScript clicks the sidebar Bots entry when no panel opened");
    Check(PageInjection.BotsStartupScript.Contains("GRACE_MS") && PageInjection.BotsStartupScript.Contains("TIMEOUT_MS"),
        "BotsStartupScript waits a grace period and gives up after a timeout");
    Check(PageInjection.BotsStartupScript.Contains("pointerdown") && PageInjection.BotsStartupScript.Contains("keydown"),
        "BotsStartupScript leaves a page the person is already using alone");

    // The three boot page files ship verbatim beside the exe: same bytes as the Electron shell's.
    var bootDir = BootPage.Folder(AppContext.BaseDirectory);
    Check(File.Exists(Path.Combine(bootDir, "boot.html")) && File.Exists(Path.Combine(bootDir, "boot.css"))
        && File.Exists(Path.Combine(bootDir, "boot.js")) && File.Exists(Path.Combine(bootDir, "boot-chrome.css")),
        "the boot page assets are copied to the output");
    if (File.Exists(Path.Combine(bootDir, "boot.html")))
    {
        var bootHtml = File.ReadAllText(Path.Combine(bootDir, "boot.html"));
        Check(bootHtml.Contains("class=\"mark\"") && bootHtml.Contains(">LB<") && bootHtml.Contains("<h1>LinkBot</h1>")
            && bootHtml.Contains("role=\"progressbar\"") && bootHtml.Contains("启动失败"),
            "boot.html is the Electron boot page (LB mark, LinkBot title, progress bar, failure block)");
    }
    var bootChromeCss = Path.Combine(bootDir, "boot-chrome.css");
    if (File.Exists(bootChromeCss))
        Check(File.ReadAllText(bootChromeCss).Contains("#linkbot-cs-kernel"),
            "boot-chrome.css styles the DSH kernel line");
    // ---- AppIcon: the multi-size .ico is embedded in the LinkBotsCs assembly ----
    using (var iconStream = typeof(AppIcon).Assembly.GetManifestResourceStream(AppIcon.ResourceName))
    {
        Check(iconStream is not null, "AppIcon: the icon is embedded in the LinkBotsCs assembly");
        if (iconStream is not null)
        {
            using var buffer = new MemoryStream();
            iconStream.CopyTo(buffer);
            var ico = buffer.ToArray();
            Check(ico.Length >= 6 && ico[0] == 0 && ico[1] == 0 && ico[2] == 1 && ico[3] == 0,
                "AppIcon: the embedded resource is an ICO (ICONDIR header)");
            var sizes = IcoSizes(ico);
            Check(sizes.Contains(16) && sizes.Contains(32) && sizes.Contains(48) && sizes.Contains(256),
                "AppIcon: the .ico carries 16, 32, 48 and 256 px images");
            Check(sizes.SequenceEqual(new[] { 16, 24, 32, 48, 64, 128, 256 }),
                "AppIcon: the .ico carries the full 16..256 size ladder");
        }
    }
    using (var icon = AppIcon.Load())
        Check(icon is not null && icon.Width > 0 && icon.Height > 0, "AppIcon.Load returns an Icon");

    // ---- The shell's produced executable is LinkBots.exe (the request), not LinkBotsCs.exe ----
    // The AssemblyName drives the output file name; keep it pinned so a revert cannot slip through.
    var shellAssembly = typeof(AppIcon).Assembly;
    Check(string.Equals(shellAssembly.GetName().Name, "LinkBots", StringComparison.Ordinal),
        $"the shell assembly is named LinkBots (so it builds LinkBots.exe), got '{shellAssembly.GetName().Name}'");
    Check(string.Equals(Path.GetFileNameWithoutExtension(shellAssembly.Location), "LinkBots", StringComparison.OrdinalIgnoreCase),
        $"the shell output next to the tests is LinkBots, got '{Path.GetFileName(shellAssembly.Location)}'");

    // ---- The installer must launch the same exe name, and keep its UTF-8 BOM ----
    // The NSIS script carries Chinese strings (e.g. "正在解压…"), so makensis needs the BOM to read it
    // as UTF-8; without it the build fails with "Bad text encoding".
    var nsiPath = FindRepoFile("installer", "LinkBotsCs.nsi");
    Check(nsiPath is not null, "installer/LinkBotsCs.nsi is reachable from the test output");
    if (nsiPath is not null)
    {
        var nsiBytes = File.ReadAllBytes(nsiPath);
        var nsi = System.Text.Encoding.UTF8.GetString(nsiBytes);
        Check(nsiBytes.Length >= 3 && nsiBytes[0] == 0xEF && nsiBytes[1] == 0xBB && nsiBytes[2] == 0xBF,
            "installer keeps its UTF-8 BOM (makensis reads the Chinese strings as UTF-8 only then)");
        Check(nsi.Contains(@"app\LinkBots.exe"), "installer refers to app\\LinkBots.exe");
        Check(!nsi.Contains("LinkBotsCs.exe"), "installer no longer refers to LinkBotsCs.exe");
        Check(nsi.Contains(@"$INSTDIR\app\LinkBots.exe") && nsi.Contains("DisplayIcon"),
            "installer's shortcuts/DisplayIcon use LinkBots.exe");
        Check(nsi.Contains(@"$APPDATA\LinkBotsCs*"), "uninstall also matches WebView2 children under %APPDATA%\\LinkBotsCs");

        // The uninstall command sits in a single-quoted NSIS string: a bare '' ends the string instead
        // of escaping a quote, so the command is silently truncated at the first one (makensis still
        // exits 0). Quotes inside must be $\' - pinned here because the breakage is invisible at build.
        var uninstallLine = nsi.Split('\n').FirstOrDefault(l => l.Contains("Get-CimInstance")) ?? string.Empty;
        Check(uninstallLine.Contains(@"$\'"), "the uninstall command escapes its single quotes as $\\' (not '')");
        Check(!uninstallLine.Contains("''"), "the uninstall command has no bare '' (it would truncate the command)");
        Check(uninstallLine.Contains("Where-Object") && uninstallLine.Contains("Stop-Process"),
            "the uninstall command still carries the whole filter and the Stop-Process action");
    }
}
finally
{
    try { Directory.Delete(temp, recursive: true); } catch { }
}

Console.WriteLine($"{passed} passed, {failures.Count} failed");
return failures.Count == 0 ? 0 : 1;

// The sizes an .ico carries: one ICONDIRENTRY per image (16 bytes each at offset 6); a width or
// height byte of 0 stands for 256.
static List<int> IcoSizes(byte[] ico)
{
    var sizes = new List<int>();
    if (ico.Length < 6) return sizes;
    int count = BitConverter.ToUInt16(ico, 4);
    for (var i = 0; i < count; i++)
    {
        var at = 6 + i * 16;
        if (at + 16 > ico.Length) break;
        int width = ico[at] == 0 ? 256 : ico[at];
        int height = ico[at + 1] == 0 ? 256 : ico[at + 1];
        if (width == height) sizes.Add(width);
    }
    return sizes;
}

// Walk up from the test output to the repository root and return <repo>\<parts>, or null.
static string? FindRepoFile(params string[] parts)
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null)
    {
        var candidate = Path.Combine(new[] { dir.FullName }.Concat(parts).ToArray());
        if (File.Exists(candidate)) return candidate;
        dir = dir.Parent;
    }
    return null;
}
