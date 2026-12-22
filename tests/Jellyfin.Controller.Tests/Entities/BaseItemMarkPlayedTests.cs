using System;
using System.Collections.Generic;
using System.Threading;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Moq;
using Xunit;

namespace Jellyfin.Controller.Tests.Entities;

/// <summary>
/// Marking an item played by hand is told apart from watching it, so statistics can skip it.
/// </summary>
[Collection("LibraryManagerTests")]
public sealed class BaseItemMarkPlayedTests : IDisposable
{
    private static readonly DateTime _watchedOn = new(2026, 3, 4, 20, 0, 0, DateTimeKind.Utc);

    private readonly ILibraryManager? _previousLibraryManager = BaseItem.LibraryManager;

    public BaseItemMarkPlayedTests()
    {
        // Resolves the (empty) alternate versions of the episode when its played state propagates
        BaseItem.LibraryManager = Mock.Of<ILibraryManager>();
    }

    public void Dispose()
    {
        BaseItem.LibraryManager = _previousLibraryManager!;
    }

    private static (List<UserItemData> Saved, User User) Arrange(UserItemData? existing)
    {
        var saved = new List<UserItemData>();
        var manager = new Mock<IUserDataManager>();
        manager.Setup(x => x.GetUserData(It.IsAny<User>(), It.IsAny<BaseItem>())).Returns(existing);
        manager
            .Setup(x => x.SaveUserData(It.IsAny<User>(), It.IsAny<BaseItem>(), It.IsAny<UserItemData>(), It.IsAny<UserDataSaveReason>(), It.IsAny<CancellationToken>()))
            .Callback<User, BaseItem, UserItemData, UserDataSaveReason, CancellationToken>((_, _, data, _, _) => saved.Add(data));
        BaseItem.UserDataManager = manager.Object;
        return (saved, new User("someone", "Default", "Default"));
    }

    [Fact]
    public void MarkPlayed_WithoutDate_OnUnwatchedItem_FlagsItAsMarked()
    {
        var (saved, user) = Arrange(new UserItemData { Key = "k" });

        new Episode().MarkPlayed(user, null, true);

        var data = Assert.Single(saved);
        Assert.True(data.Played);
        Assert.True(data.MarkedPlayed);
        Assert.NotNull(data.LastPlayedDate);
    }

    [Fact]
    public void MarkPlayed_WithDate_IsNotFlagged()
    {
        var (saved, user) = Arrange(new UserItemData { Key = "k" });

        new Episode().MarkPlayed(user, _watchedOn, true);

        var data = Assert.Single(saved);
        Assert.False(data.MarkedPlayed);
        Assert.Equal(_watchedOn, data.LastPlayedDate);
    }

    [Fact]
    public void MarkPlayed_WithoutDate_OnWatchedItem_KeepsItAsWatched()
    {
        var (saved, user) = Arrange(new UserItemData { Key = "k", Played = true, PlayCount = 1, LastPlayedDate = _watchedOn });

        new Episode().MarkPlayed(user, null, true);

        var data = Assert.Single(saved);
        Assert.False(data.MarkedPlayed);
        Assert.Equal(_watchedOn, data.LastPlayedDate);
    }

    [Fact]
    public void MarkPlayed_WithoutDate_OnItemAlreadyMarked_StaysMarked()
    {
        var (saved, user) = Arrange(new UserItemData { Key = "k", Played = true, MarkedPlayed = true, LastPlayedDate = _watchedOn });

        new Episode().MarkPlayed(user, null, true);

        Assert.True(Assert.Single(saved).MarkedPlayed);
    }

    [Fact]
    public void MarkUnplayed_ClearsTheFlag()
    {
        var (saved, user) = Arrange(new UserItemData { Key = "k", Played = true, MarkedPlayed = true, LastPlayedDate = _watchedOn });

        new Episode().MarkUnplayed(user);

        var data = Assert.Single(saved);
        Assert.False(data.Played);
        Assert.False(data.MarkedPlayed);
    }
}
