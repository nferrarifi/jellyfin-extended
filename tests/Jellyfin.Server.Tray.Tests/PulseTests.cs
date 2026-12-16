using System;
using System.Linq;
using Xunit;

namespace Jellyfin.Server.Tray.Tests;

public class PulseTests
{
    [Fact]
    public void GetOpacity_StartsFullyOpaque()
    {
        Assert.Equal(1, Pulse.GetOpacity(TimeSpan.Zero), 6);
        Assert.Equal(1, Pulse.GetOpacity(TimeSpan.FromSeconds(-1)), 6);
    }

    [Fact]
    public void GetOpacity_IsFaintestHalfwayAndOpaqueAgainAfterAPeriod()
    {
        Assert.Equal(Pulse.MinimumOpacity, Pulse.GetOpacity(Pulse.Period / 2), 6);
        Assert.Equal(1, Pulse.GetOpacity(Pulse.Period), 6);
        Assert.Equal(Pulse.GetOpacity(Pulse.Period / 3), Pulse.GetOpacity((Pulse.Period * 5) + (Pulse.Period / 3)), 6);
    }

    [Fact]
    public void GetOpacity_StaysInRange()
    {
        var steps = Enumerable.Range(0, 500).Select(i => Pulse.GetOpacity(TimeSpan.FromMilliseconds(i * 17)));

        Assert.All(steps, opacity => Assert.InRange(opacity, Pulse.MinimumOpacity, 1));
    }

    [Fact]
    public void GetOpacity_ChangesSmoothlyAtThirtyFramesASecond()
    {
        var frame = TimeSpan.FromMilliseconds(33);
        var largestStep = Enumerable.Range(0, 200)
            .Select(i => Math.Abs(Pulse.GetOpacity(frame * (i + 1)) - Pulse.GetOpacity(frame * i)))
            .Max();

        // A full fade of 0.7 over half a period of 1.8 s is about 27 frames, so no frame jumps much
        Assert.True(largestStep < 0.05, $"Largest step was {largestStep}");
    }
}
