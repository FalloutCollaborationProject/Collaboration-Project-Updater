using System.Net.Sockets;
using GuiProgram = FCPModUpdater.Gui.Program;

namespace FCPModUpdater.Tests.Gui;

public sealed class WaylandTests
{
    [Theory]
    [InlineData(null, "/tmp")]
    [InlineData("", "/tmp")]
    [InlineData("wayland-0", null)]
    [InlineData("wayland-0", "relative")]
    public void MissingDisplayUsesDefaultBackend(string? display, string? runtimeDir)
    {
        Assert.False(GuiProgram.CanUseWayland(display, runtimeDir, null));
    }

    [Fact]
    public void OnlyListeningSocketsEnableWaylandUnlessOverridden()
    {
        if (!OperatingSystem.IsLinux())
            return;

        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(path));
        Assert.False(GuiProgram.CanUseWayland(path, null, null));

        socket.Listen(4);
        Assert.True(GuiProgram.CanUseWayland(path, null, null));
        Assert.True(GuiProgram.CanUseWayland(Path.GetFileName(path), Path.GetDirectoryName(path), "0"));
        Assert.False(GuiProgram.CanUseWayland(path, null, "1"));
    }
}
