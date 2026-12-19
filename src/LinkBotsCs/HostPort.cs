using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace LinkBotsCs;

/// <summary>
/// The loopback port the DSH Host listens on, kept across starts: the page keeps its storage per
/// origin, so the same port means the same storage. The file is the shell's own
/// (&lt;appData&gt;\host-port.json), not the Electron shell's.
/// </summary>
public static class HostPort
{
    /// <summary>The port in a {"port": N} file, or null when the file is missing or not usable.</summary>
    public static int? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("port", out var p) && p.TryGetInt32(out var port) && port > 0 && port < 65536)
                return port;
        }
        catch { }
        return null;
    }

    /// <summary>Whether 127.0.0.1:<paramref name="port"/> can be bound right now.</summary>
    public static bool IsFree(int port)
    {
        TcpListener? listener = null;
        try
        {
            listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            return true;
        }
        catch { return false; }
        finally { try { listener?.Stop(); } catch { } }
    }

    /// <summary>An OS-assigned free loopback port.</summary>
    public static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>
    /// The port saved in <paramref name="file"/> while it is free, otherwise a new free one, saved.
    /// </summary>
    public static int Pick(string file, Func<int, bool>? isFree = null, Func<int>? freePort = null)
    {
        isFree ??= IsFree;
        freePort ??= FreePort;
        int? kept = null;
        try { if (File.Exists(file)) kept = Parse(File.ReadAllText(file)); } catch { }
        var port = kept is int saved && isFree(saved) ? saved : freePort();
        if (port != kept)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, $"{{\"port\":{port}}}\n");
        }
        return port;
    }
}
