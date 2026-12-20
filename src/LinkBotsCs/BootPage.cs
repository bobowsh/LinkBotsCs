using System.Text.Json;

namespace LinkBotsCs;

/// <summary>
/// The startup page: the same page the Electron LinkBots shell shows while it starts
/// (<c>src/boot/boot.html</c>, <c>boot.css</c>, <c>boot.js</c>, copied verbatim into <c>boot\</c>
/// beside the exe): the LB mark, the LinkBot title, the progress bar and the failure block. It is
/// served to the WebView2 through a virtual host name, so the page's own CSP
/// (<c>default-src 'self'</c>) still admits the relative stylesheet and script.
/// </summary>
public static class BootPage
{
    /// <summary>The WebView2 virtual host name the <c>boot\</c> folder is mapped to.</summary>
    public const string Host = "linkbotcs.boot";

    /// <summary>The boot page's URL in the WebView2.</summary>
    public const string Url = "https://" + Host + "/boot.html";

    /// <summary>Where the boot page assets sit, given the exe's folder.</summary>
    public static string Folder(string appDir) => Path.Combine(appDir, "boot");

    /// <summary>Whether a URL is a document of the boot page (the virtual host).</summary>
    public static bool IsBootUrl(string? url) =>
        url is not null
        && Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host.Equals(Host, StringComparison.OrdinalIgnoreCase);

    /// <summary>The message the page's onStatus handler takes for a progress line ({text}).</summary>
    public static string StatusMessage(string text) => JsonSerializer.Serialize(new { text });

    /// <summary>The message the page's onStatus handler takes for a failure ({error}).</summary>
    public static string ErrorMessage(string message) => JsonSerializer.Serialize(new { error = message });

    /// <summary>
    /// The message the boot chrome's kernel line takes ({kernel}): the DSH kernel version the shell
    /// is starting, shown under the progress line (see <see cref="DshVersion.Label"/>). The
    /// <c>source</c> marks it as a shell message, so the bridge keeps it away from the boot page's
    /// own onStatus handler (that one would take it for a progress line and blank the status).
    /// </summary>
    public static string KernelMessage(string label) =>
        JsonSerializer.Serialize(new { source = "linkbot-cs-kernel", kernel = label });
}
