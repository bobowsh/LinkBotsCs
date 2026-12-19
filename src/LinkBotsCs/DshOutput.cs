using System.Text.RegularExpressions;

namespace LinkBotsCs;

/// <summary>Reading the DSH Host's output: its authenticated URL, and the token it must not leak.</summary>
public static partial class DshOutput
{
    /// <summary>
    /// The authenticated URL the web app prints once it is ready:
    /// <c>dsh web: http://127.0.0.1:&lt;p&gt;/?token=...</c>. Null for any other line.
    /// </summary>
    public static string? FindAuthenticatedUrl(string? line)
    {
        if (string.IsNullOrEmpty(line)) return null;
        var match = UrlLine().Match(line);
        return match.Success ? match.Groups[1].Value.TrimEnd() : null;
    }

    /// <summary>Whether a URL points at the local loopback interface only.</summary>
    public static bool IsLoopbackUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsLoopback;

    /// <summary>Hide the launch token (and any basic-auth user:pass) from anything that gets logged or shown.</summary>
    public static string Redact(string? text) =>
        string.IsNullOrEmpty(text)
            ? string.Empty
            : CredentialPattern().Replace(TokenPattern().Replace(text, "$1<hidden>"), "$1<hidden>@");

    [GeneratedRegex(@"dsh web:\s*(https?://\S+)")]
    private static partial Regex UrlLine();

    [GeneratedRegex(@"([?&]token=)[^&\s]+")]
    private static partial Regex TokenPattern();

    // https://user:pass@host -> https://<hidden>@host (same rule as the Electron shell's host-process.mjs).
    [GeneratedRegex(@"((?:https?|socks(?:4a?|5h?)?)://)[^/\s""'<>@]+@", RegexOptions.IgnoreCase)]
    private static partial Regex CredentialPattern();
}
