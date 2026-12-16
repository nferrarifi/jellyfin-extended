using System;

namespace Jellyfin.Server.Tray;

/// <summary>
/// The fade of the logo on the screen shown while Jellyfin is starting.
/// </summary>
internal static class Pulse
{
    /// <summary>
    /// How faint the logo gets.
    /// </summary>
    public const double MinimumOpacity = 0.3;

    /// <summary>
    /// How long one fade out and back in takes.
    /// </summary>
    public static readonly TimeSpan Period = TimeSpan.FromSeconds(1.8);

    /// <summary>
    /// Gets how opaque the logo is at a point of the pulse. It starts fully opaque and fades smoothly.
    /// </summary>
    /// <param name="elapsed">The time since the pulse started.</param>
    /// <returns>The opacity, from <see cref="MinimumOpacity"/> to 1.</returns>
    public static double GetOpacity(TimeSpan elapsed)
    {
        if (elapsed <= TimeSpan.Zero)
        {
            return 1;
        }

        var phase = (elapsed.Ticks % Period.Ticks) / (double)Period.Ticks;
        var wave = (Math.Cos(phase * 2 * Math.PI) + 1) / 2;
        return MinimumOpacity + ((1 - MinimumOpacity) * wave);
    }
}
