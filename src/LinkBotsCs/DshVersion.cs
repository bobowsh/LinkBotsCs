using System.Text.Json;

namespace LinkBotsCs;

/// <summary>
/// The DSH kernel version of the runtime this shell boots. It is read from the runtime on disk
/// (the shipped <c>@deepseek-ai/dsh</c> package, else the runtime's own <c>runtime.json</c>) rather
/// than baked into the shell, so the startup page always names the kernel it is actually starting.
/// </summary>
public static class DshVersion
{
    /// <summary>The kernel version of an unpacked DSH runtime, or null when it cannot be read.</summary>
    public static string? Read(string? runtimeDir)
    {
        if (string.IsNullOrWhiteSpace(runtimeDir)) return null;
        try
        {
            var fromPackage = ReadString(
                Path.Combine(runtimeDir, "node_modules", "@deepseek-ai", "dsh", "package.json"), "version");
            if (fromPackage is not null) return fromPackage;
        }
        catch { }
        try
        {
            return ReadString(Path.Combine(runtimeDir, "runtime.json"), "dsh");
        }
        catch { return null; }
    }

    /// <summary>The line the startup page shows under「正在启动」: always names the kernel.</summary>
    public static string Label(string? version) =>
        string.IsNullOrWhiteSpace(version) ? "dsh 内核" : "dsh 内核 " + version.Trim();

    /// <summary>A trimmed string property of a JSON file, or null when the file/property is missing.</summary>
    private static string? ReadString(string file, string property)
    {
        if (!File.Exists(file)) return null;
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        if (doc.RootElement.ValueKind != JsonValueKind.Object
            || !doc.RootElement.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.String) return null;
        var text = value.GetString()?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
