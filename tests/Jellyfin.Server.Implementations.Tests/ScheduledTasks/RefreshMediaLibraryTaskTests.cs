using System;
using System.Linq;
using Emby.Server.Implementations.ScheduledTasks.Tasks;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Globalization;
using MediaBrowser.Model.Tasks;
using Moq;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.ScheduledTasks;

public class RefreshMediaLibraryTaskTests
{
    private readonly RefreshMediaLibraryTask _task = new(Mock.Of<ILibraryManager>(), Mock.Of<ILocalizationManager>());

    [Fact]
    public void GetDefaultTriggers_IncludesStartupTrigger()
    {
        Assert.Single(_task.GetDefaultTriggers(), t => t.Type == TaskTriggerInfoType.StartupTrigger);
    }

    [Fact]
    public void GetDefaultTriggers_KeepsTwelveHourInterval()
    {
        var interval = Assert.Single(_task.GetDefaultTriggers(), t => t.Type == TaskTriggerInfoType.IntervalTrigger);
        Assert.Equal(TimeSpan.FromHours(12).Ticks, interval.IntervalTicks);
    }

    [Fact]
    public void GetDefaultTriggers_HasNoOtherTriggers()
    {
        Assert.Equal(2, _task.GetDefaultTriggers().Count());
    }
}
