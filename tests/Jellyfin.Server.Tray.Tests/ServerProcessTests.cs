using System;
using System.IO;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Xunit;

namespace Jellyfin.Server.Tray.Tests;

[SupportedOSPlatform("windows")]
public class ServerProcessTests
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(20);

    public static bool IsWindows => OperatingSystem.IsWindows();

    [Fact(Skip = "The tray app only runs on Windows", SkipUnless = nameof(IsWindows))]
    public async Task StopAsync_StopsTheProgramWithCtrlC_EveryTimeItIsStarted()
    {
        // Runs until it gets Ctrl+C
        var ping = Path.Combine(Environment.SystemDirectory, "ping.exe");
        using var server = new ServerProcess(ping, ["-t", "127.0.0.1"]);

        // The second time checks that it does not inherit that this process ignored the first Ctrl+C
        for (var i = 0; i < 2; i++)
        {
            var output = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            server.OutputReceived = _ => output.TrySetResult();
            server.Exited = () => exited.TrySetResult();

            server.Start();
            Assert.True(server.IsRunning);
            await output.Task.WaitAsync(_timeout, TestContext.Current.CancellationToken);

            Assert.True(await server.StopAsync(_timeout));
            await exited.Task.WaitAsync(_timeout, TestContext.Current.CancellationToken);
            Assert.False(server.IsRunning);
        }
    }

    [Fact(Skip = "The tray app only runs on Windows", SkipUnless = nameof(IsWindows))]
    public async Task StopAsync_WhenNotRunning_DoesNothing()
    {
        using var server = new ServerProcess("missing.exe", []);

        Assert.True(await server.StopAsync(_timeout));
    }
}
