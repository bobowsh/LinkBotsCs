using System.Runtime.InteropServices;

namespace LinkBotsCs;

/// <summary>
/// The visible edge of the frameless window. The Electron shell gets it from the system: its
/// hidden-titlebar window on Windows 11 still has a 1px border, rounded corners and a drop shadow.
/// A WinForms FormBorderStyle.None window gets none of that, so its page meets the desktop with no
/// line at all; this adds the same look: a 1px border painted at the client edge, the Windows 11
/// rounded corners, and the system drop shadow (see MainForm.CreateParams).
/// </summary>
public static class WindowBorder
{
    /// <summary>The border is one pixel thick, like the system-drawn edge of the Electron window.</summary>
    public const int Thickness = 1;

    /// <summary>The neutral grey the Electron window edge shows in the light theme (sampled #B4B4B4).</summary>
    public static readonly Color BorderColor = Color.FromArgb(0xB4, 0xB4, 0xB4);

    /// <summary>CS_DROPSHADOW: the class drop shadow a top-level window can ask for.</summary>
    public const int ClassStyleDropShadow = 0x00020000;

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>The 1px ring at the edge of the client area (the form insets its children by Thickness).</summary>
    public static Rectangle BorderBounds(Size clientSize) =>
        new(0, 0, Math.Max(0, clientSize.Width - Thickness), Math.Max(0, clientSize.Height - Thickness));

    /// <summary>Paints the border around the client area; the form leaves the ring free via its Padding.</summary>
    public static void Paint(Graphics graphics, Size clientSize)
    {
        if (clientSize.Width < Thickness * 2 || clientSize.Height < Thickness * 2) return;
        using var pen = new Pen(BorderColor, Thickness);
        graphics.DrawRectangle(pen, BorderBounds(clientSize));
    }

    /// <summary>Asks the DWM for the Windows 11 rounded corners; quietly does nothing on older systems.</summary>
    public static void ApplyRoundedCorners(IntPtr hwnd)
    {
        try
        {
            var preference = DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
        }
        catch { }
    }
}
