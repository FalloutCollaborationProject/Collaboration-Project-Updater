using System.Net.Sockets;
using Avalonia;
using Velopack;

namespace FCPModUpdater.Gui;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Handles Velopack's install/update/uninstall hooks (it may exit here); does nothing in a portable copy.
        VelopackApp.Build().Run();
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    internal static bool UsingWayland { get; private set; }

    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>().UsePlatformDetect();
        UsingWayland = OperatingSystem.IsLinux() && CanUseWayland(
            Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"),
            Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"),
            Environment.GetEnvironmentVariable("FCP_FORCE_X11"));
        if (UsingWayland)
            builder.UseWayland();

        return builder.LogToTrace();
    }

    internal static bool CanUseWayland(string? display, string? runtimeDir, string? forceX11)
    {
        if (forceX11 == "1" || string.IsNullOrWhiteSpace(display))
            return false;

        if (!Path.IsPathFullyQualified(display))
        {
            if (string.IsNullOrWhiteSpace(runtimeDir) || !Path.IsPathFullyQualified(runtimeDir))
                return false;
            display = Path.Combine(runtimeDir, display);
        }

        // A stale socket can survive a compositor crash. Probe before Avalonia commits to a backend.
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.Connect(new UnixDomainSocketEndPoint(display));
            return true;
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException)
        {
            return false;
        }
    }
}
