using System;
using System.Collections.Generic;
using System.Linq;
using Emby.Server.Implementations.Library;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Globalization;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.MediaInfo;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.Library;

public sealed class MediaSourceManagerTrackPreferenceTests : IDisposable
{
    private static readonly Guid _seriesId = Guid.NewGuid();
    private static readonly Guid _seasonId = Guid.NewGuid();

    private readonly Dictionary<Guid, ItemTrackPreferenceDto> _preferences = [];
    private readonly Mock<IUserDataManager> _userDataManager = new();
    private readonly MediaSourceManager _manager;
    private readonly User _user;
    private readonly Episode _episode;

    public MediaSourceManagerTrackPreferenceTests()
    {
        // Without language info, each language is matched by its own code
        var localization = new Mock<ILocalizationManager>();

        var preferenceRepository = new Mock<IItemTrackPreferenceRepository>();
        preferenceRepository
            .Setup(r => r.GetPreferences(It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<Guid>>()))
            .Returns((Guid _, IReadOnlyCollection<Guid> ids) => ids
                .Where(_preferences.ContainsKey)
                .ToDictionary(id => id, id => _preferences[id]));

        _manager = new MediaSourceManager(
            Mock.Of<IServerApplicationHost>(),
            Mock.Of<IItemRepository>(),
            Mock.Of<IApplicationPaths>(),
            localization.Object,
            Mock.Of<IUserManager>(),
            Mock.Of<ILibraryManager>(),
            NullLogger<MediaSourceManager>.Instance,
            Mock.Of<IFileSystem>(),
            _userDataManager.Object,
            Mock.Of<IMediaEncoder>(),
            Mock.Of<IDirectoryService>(),
            Mock.Of<IMediaStreamRepository>(),
            Mock.Of<IMediaAttachmentRepository>(),
            preferenceRepository.Object);

        _user = new User("user", "auth", "reset")
        {
            AudioLanguagePreference = "eng",
            SubtitleLanguagePreference = "eng",
            SubtitleMode = SubtitlePlaybackMode.Default,
            RememberAudioSelections = true,
            RememberSubtitleSelections = true
        };
        // With its own original language, the episode does not look up its series, which needs the library
        _episode = new Episode { Id = Guid.NewGuid(), SeasonId = _seasonId, SeriesId = _seriesId, OriginalLanguage = "jpn" };
        SetRememberedStreams(null, null);
    }

    public void Dispose() => _manager.Dispose();

    private static MediaSourceInfo CreateSource() => new()
    {
        MediaStreams =
        [
            new MediaStream { Index = 0, Type = MediaStreamType.Video },
            new MediaStream { Index = 1, Type = MediaStreamType.Audio, Language = "eng", IsDefault = true },
            new MediaStream { Index = 2, Type = MediaStreamType.Audio, Language = "jpn" },
            new MediaStream { Index = 3, Type = MediaStreamType.Subtitle, Language = "eng" },
            new MediaStream { Index = 4, Type = MediaStreamType.Subtitle, Language = "spa", IsForced = true },
            new MediaStream { Index = 5, Type = MediaStreamType.Subtitle, Language = "spa" }
        ]
    };

    private void SetRememberedStreams(int? audioIndex, int? subtitleIndex)
        => _userDataManager
            .Setup(m => m.GetUserData(It.IsAny<User>(), It.IsAny<BaseItem>()))
            .Returns(new UserItemData { Key = "key", AudioStreamIndex = audioIndex, SubtitleStreamIndex = subtitleIndex });

    private MediaSourceInfo SelectTracks()
    {
        var source = CreateSource();
        _manager.SetDefaultAudioAndSubtitleStreamIndices(_episode, source, _user);
        return source;
    }

    [Fact]
    public void NoPreference_UsesUserSettings()
    {
        var source = SelectTracks();

        Assert.Equal(1, source.DefaultAudioStreamIndex);
    }

    [Fact]
    public void SeriesPreference_ComesBeforeUserSettings()
    {
        _preferences[_seriesId] = new ItemTrackPreferenceDto { AudioLanguage = "jpn", SubtitleLanguage = "spa" };

        var source = SelectTracks();

        Assert.Equal(2, source.DefaultAudioStreamIndex);
        Assert.Equal(AudioIndexSource.User, source.DefaultAudioIndexSource);
        // The full track, not the forced one
        Assert.Equal(5, source.DefaultSubtitleStreamIndex);
    }

    [Fact]
    public void SeasonPreference_ComesBeforeSeriesPreference()
    {
        _preferences[_seriesId] = new ItemTrackPreferenceDto { AudioLanguage = "eng", SubtitleLanguage = "eng" };
        _preferences[_seasonId] = new ItemTrackPreferenceDto { AudioLanguage = "jpn" };

        var source = SelectTracks();

        Assert.Equal(2, source.DefaultAudioStreamIndex);
        // Not set on the season, so it comes from the series
        Assert.Equal(3, source.DefaultSubtitleStreamIndex);
    }

    [Fact]
    public void SubtitlesOff_NoSubtitleTrack()
    {
        _preferences[_seasonId] = new ItemTrackPreferenceDto { DisableSubtitles = true };

        var source = SelectTracks();

        Assert.Equal(-1, source.DefaultSubtitleStreamIndex);
    }

    [Fact]
    public void LanguageMissingFromEpisode_FallsBackToUserSettings()
    {
        _preferences[_seriesId] = new ItemTrackPreferenceDto { AudioLanguage = "fre", SubtitleLanguage = "fre" };

        var source = SelectTracks();

        Assert.Equal(1, source.DefaultAudioStreamIndex);
        Assert.NotEqual(AudioIndexSource.User, source.DefaultAudioIndexSource);
    }

    [Fact]
    public void ForcedSubtitleOnly_FallsBackToUserSettings()
    {
        MediaSourceInfo SelectWithoutFullSpanishTrack()
        {
            var source = CreateSource();
            source.MediaStreams = source.MediaStreams.Where(s => s.Index != 5).ToList();
            _manager.SetDefaultAudioAndSubtitleStreamIndices(_episode, source, _user);
            return source;
        }

        var withoutPreference = SelectWithoutFullSpanishTrack();
        _preferences[_seriesId] = new ItemTrackPreferenceDto { SubtitleLanguage = "spa" };

        var withPreference = SelectWithoutFullSpanishTrack();

        // Only a forced track is in the language, so the user's own settings decide
        Assert.Equal(withoutPreference.DefaultSubtitleStreamIndex, withPreference.DefaultSubtitleStreamIndex);
    }

    [Fact]
    public void RememberedTracks_StillComeFirst()
    {
        SetRememberedStreams(1, 3);
        _preferences[_seriesId] = new ItemTrackPreferenceDto { AudioLanguage = "jpn", SubtitleLanguage = "spa" };

        var source = SelectTracks();

        Assert.Equal(1, source.DefaultAudioStreamIndex);
        Assert.Equal(3, source.DefaultSubtitleStreamIndex);
    }
}
