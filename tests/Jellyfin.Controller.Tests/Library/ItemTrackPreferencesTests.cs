using System;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using Xunit;

namespace Jellyfin.Controller.Tests.Library;

public class ItemTrackPreferencesTests
{
    private static readonly Guid _seriesId = Guid.NewGuid();
    private static readonly Guid _seasonId = Guid.NewGuid();

    [Fact]
    public void SupportsPreference_SeriesSeasonsAndMovies()
    {
        Assert.True(ItemTrackPreferences.SupportsPreference(new Series()));
        Assert.True(ItemTrackPreferences.SupportsPreference(new Season()));
        Assert.True(ItemTrackPreferences.SupportsPreference(new Movie()));
        Assert.False(ItemTrackPreferences.SupportsPreference(new Episode()));
        Assert.False(ItemTrackPreferences.SupportsPreference(new MusicAlbum()));
    }

    [Fact]
    public void GetPreferenceItemIds_Episode_SeasonThenSeries()
    {
        var episode = new Episode { Id = Guid.NewGuid(), SeasonId = _seasonId, SeriesId = _seriesId };

        Assert.Equal([_seasonId, _seriesId], ItemTrackPreferences.GetPreferenceItemIds(episode));
    }

    [Fact]
    public void GetPreferenceItemIds_Season_ItselfThenSeries()
    {
        var season = new Season { Id = _seasonId, SeriesId = _seriesId };

        Assert.Equal([_seasonId, _seriesId], ItemTrackPreferences.GetPreferenceItemIds(season));
    }

    [Fact]
    public void GetPreferenceItemIds_MovieAndSeries_Themselves()
    {
        var movie = new Movie { Id = Guid.NewGuid() };
        var series = new Series { Id = _seriesId };

        Assert.Equal([movie.Id], ItemTrackPreferences.GetPreferenceItemIds(movie));
        Assert.Equal([_seriesId], ItemTrackPreferences.GetPreferenceItemIds(series));
    }

    [Fact]
    public void GetPreferenceItemIds_OtherItems_None()
    {
        Assert.Empty(ItemTrackPreferences.GetPreferenceItemIds(new MusicAlbum { Id = Guid.NewGuid() }));
    }

    [Fact]
    public void Combine_SeasonBeforeSeries()
    {
        var season = new ItemTrackPreferenceDto { AudioLanguage = "jpn", SubtitleLanguage = "spa" };
        var series = new ItemTrackPreferenceDto { AudioLanguage = "eng", SubtitleLanguage = "eng" };

        var combined = ItemTrackPreferences.Combine([season, series]);

        Assert.NotNull(combined);
        Assert.Equal("jpn", combined.AudioLanguage);
        Assert.Equal("spa", combined.SubtitleLanguage);
        Assert.False(combined.DisableSubtitles);
    }

    [Fact]
    public void Combine_EachLanguageFromTheFirstThatSetsIt()
    {
        var season = new ItemTrackPreferenceDto { AudioLanguage = "jpn" };
        var series = new ItemTrackPreferenceDto { AudioLanguage = "eng", SubtitleLanguage = "eng" };

        var combined = ItemTrackPreferences.Combine([season, series]);

        Assert.NotNull(combined);
        Assert.Equal("jpn", combined.AudioLanguage);
        Assert.Equal("eng", combined.SubtitleLanguage);
    }

    [Fact]
    public void Combine_SubtitlesOffOnSeason_OverridesSeriesLanguage()
    {
        var season = new ItemTrackPreferenceDto { DisableSubtitles = true };
        var series = new ItemTrackPreferenceDto { SubtitleLanguage = "eng" };

        var combined = ItemTrackPreferences.Combine([season, series]);

        Assert.NotNull(combined);
        Assert.True(combined.DisableSubtitles);
        Assert.Null(combined.SubtitleLanguage);
    }

    [Fact]
    public void Combine_SubtitleLanguageOnSeason_OverridesSeriesOff()
    {
        var season = new ItemTrackPreferenceDto { SubtitleLanguage = "eng" };
        var series = new ItemTrackPreferenceDto { DisableSubtitles = true };

        var combined = ItemTrackPreferences.Combine([season, series]);

        Assert.NotNull(combined);
        Assert.False(combined.DisableSubtitles);
        Assert.Equal("eng", combined.SubtitleLanguage);
    }

    [Fact]
    public void Combine_NothingSet_Null()
    {
        Assert.Null(ItemTrackPreferences.Combine([null, new ItemTrackPreferenceDto(), null]));
        Assert.Null(ItemTrackPreferences.Combine([]));
    }
}
