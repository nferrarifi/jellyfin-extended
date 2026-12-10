using System;
using System.Collections.Generic;
using System.Linq;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Model.Entities;
using MediaBrowser.Providers.Plugins.Tmdb.TV;
using TMDbLib.Objects.Search;
using TMDbLib.Objects.TvShows;
using Xunit;

namespace Jellyfin.Providers.Tests.Tmdb;

public class TmdbMissingEpisodeProviderTests
{
    private static readonly DateTime _today = new(2026, 6, 20, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    // No air date -> never imported, regardless of options.
    [InlineData(null, true, true, false, false, false)]
    [InlineData(null, false, false, false, false, false)]
    // Future (unaired) episodes are gated by the unaired option.
    [InlineData(5, true, false, false, false, true)]
    [InlineData(5, false, false, false, false, false)]
    [InlineData(5, false, true, false, false, false)]
    // Today counts as unaired.
    [InlineData(0, true, false, false, false, true)]
    [InlineData(0, false, false, false, false, false)]
    // Past (already aired) episodes are gated by the missing option.
    [InlineData(-5, false, true, false, false, true)]
    [InlineData(-5, false, false, false, false, false)]
    [InlineData(-5, true, false, false, false, false)]
    // Specials are never imported when the specials option is off, regardless of air date.
    [InlineData(5, true, false, true, false, false)]
    [InlineData(-5, false, true, true, false, false)]
    // Specials follow the normal air-date gating when the specials option is on.
    [InlineData(5, true, false, true, true, true)]
    [InlineData(5, false, false, true, true, false)]
    [InlineData(-5, false, true, true, true, true)]
    [InlineData(-5, false, false, true, true, false)]
    public void ShouldImportEpisode_RespectsAirDateAndOptions(int? dayOffset, bool importUnaired, bool importMissing, bool isSpecial, bool importSpecials, bool expected)
    {
        DateTime? premiere = dayOffset.HasValue ? _today.AddDays(dayOffset.Value) : null;

        Assert.Equal(expected, TmdbMissingEpisodeProvider.ShouldImportEpisode(premiere, _today, importUnaired, importMissing, isSpecial, importSpecials));
    }

    [Fact]
    public void ShouldPrune_AgedOutVirtualTmdbEpisode_ReturnsTrue()
    {
        var episode = VirtualEpisode(_today.AddDays(-1), withTmdbId: true);

        Assert.True(TmdbMissingEpisodeProvider.ShouldPrune(episode, pruneAgedOut: true, _today, gracePeriodDays: 0, importSpecials: true));
    }

    [Fact]
    public void ShouldPrune_NotInPruningMode_ReturnsFalse()
    {
        var episode = VirtualEpisode(_today.AddDays(-1), withTmdbId: true);

        Assert.False(TmdbMissingEpisodeProvider.ShouldPrune(episode, pruneAgedOut: false, _today, gracePeriodDays: 0, importSpecials: true));
    }

    [Fact]
    public void ShouldPrune_StillUpcoming_ReturnsFalse()
    {
        var episode = VirtualEpisode(_today.AddDays(1), withTmdbId: true);

        Assert.False(TmdbMissingEpisodeProvider.ShouldPrune(episode, pruneAgedOut: true, _today, gracePeriodDays: 0, importSpecials: true));
    }

    [Fact]
    public void ShouldPrune_VirtualEpisodeFromAnotherProvider_ReturnsFalse()
    {
        // No TMDb id -> not created by this provider (e.g. a TheTVDB plugin entry) -> left untouched.
        var episode = VirtualEpisode(_today.AddDays(-1), withTmdbId: false);

        Assert.False(TmdbMissingEpisodeProvider.ShouldPrune(episode, pruneAgedOut: true, _today, gracePeriodDays: 0, importSpecials: true));
    }

    [Fact]
    public void ShouldPrune_PhysicalEpisode_ReturnsFalse()
    {
        var episode = new Episode { Path = "/media/show/Season 01/s01e01.mkv", PremiereDate = _today.AddDays(-1) };
        episode.SetProviderId(MetadataProvider.Tmdb, "123");

        Assert.False(TmdbMissingEpisodeProvider.ShouldPrune(episode, pruneAgedOut: true, _today, gracePeriodDays: 0, importSpecials: true));
    }

    [Fact]
    public void ShouldPrune_AiredWithinGracePeriod_ReturnsFalse()
    {
        // Aired two days ago but the grace period keeps it around for the file to be added.
        var episode = VirtualEpisode(_today.AddDays(-2), withTmdbId: true);

        Assert.False(TmdbMissingEpisodeProvider.ShouldPrune(episode, pruneAgedOut: true, _today, gracePeriodDays: 7, importSpecials: true));
    }

    [Fact]
    public void ShouldPrune_AiredBeyondGracePeriod_ReturnsTrue()
    {
        var episode = VirtualEpisode(_today.AddDays(-10), withTmdbId: true);

        Assert.True(TmdbMissingEpisodeProvider.ShouldPrune(episode, pruneAgedOut: true, _today, gracePeriodDays: 7, importSpecials: true));
    }

    [Fact]
    public void ShouldPrune_SpecialWithSpecialsDisabled_ReturnsTrue()
    {
        // Specials are removed entirely when the specials option is off, even when not in pruning mode.
        var episode = VirtualEpisode(_today.AddDays(5), withTmdbId: true, seasonNumber: 0);

        Assert.True(TmdbMissingEpisodeProvider.ShouldPrune(episode, pruneAgedOut: false, _today, gracePeriodDays: 7, importSpecials: false));
    }

    [Fact]
    public void ShouldPrune_SpecialWithSpecialsEnabled_FollowsNormalRules()
    {
        // With specials enabled, an upcoming special is kept like any other upcoming episode.
        var episode = VirtualEpisode(_today.AddDays(5), withTmdbId: true, seasonNumber: 0);

        Assert.False(TmdbMissingEpisodeProvider.ShouldPrune(episode, pruneAgedOut: true, _today, gracePeriodDays: 7, importSpecials: true));
    }

    [Fact]
    public void GetPremiereDate_NullAirDate_ReturnsNull()
    {
        Assert.Null(TmdbMissingEpisodeProvider.GetPremiereDate(new TvSeasonEpisode { AirDate = null }));
    }

    [Fact]
    public void GetPremiereDate_AirDate_ReturnsUtc()
    {
        var airDate = new DateTime(2026, 7, 28);

        var result = TmdbMissingEpisodeProvider.GetPremiereDate(new TvSeasonEpisode { AirDate = airDate });

        Assert.NotNull(result);
        Assert.Equal(DateTimeKind.Utc, result!.Value.Kind);
        Assert.Equal(DateTime.SpecifyKind(airDate, DateTimeKind.Local).ToUniversalTime(), result.Value);
    }

    [Fact]
    public void UpdateVirtualEpisode_PlaceholderTitleReplaced_UpdatesAndReturnsTrue()
    {
        var episode = new Episode { Name = "Episode 14" };
        var tmdbEpisode = new TvSeasonEpisode { Name = "The Real Title" };

        Assert.True(TmdbMissingEpisodeProvider.UpdateVirtualEpisode(episode, tmdbEpisode, null));
        Assert.Equal("The Real Title", episode.Name);
    }

    [Fact]
    public void UpdateVirtualEpisode_NoChanges_ReturnsFalse()
    {
        var date = _today;
        var episode = new Episode { Name = "Same", Overview = "Description", PremiereDate = date };
        var tmdbEpisode = new TvSeasonEpisode { Name = "Same", Overview = "Description" };

        Assert.False(TmdbMissingEpisodeProvider.UpdateVirtualEpisode(episode, tmdbEpisode, date));
    }

    [Fact]
    public void UpdateVirtualEpisode_EmptyTmdbValues_DoNotOverwrite()
    {
        var episode = new Episode { Name = "Existing", Overview = "Existing overview" };
        var tmdbEpisode = new TvSeasonEpisode { Name = string.Empty, Overview = null };

        Assert.False(TmdbMissingEpisodeProvider.UpdateVirtualEpisode(episode, tmdbEpisode, null));
        Assert.Equal("Existing", episode.Name);
        Assert.Equal("Existing overview", episode.Overview);
    }

    [Fact]
    public void UpdateVirtualEpisode_RescheduledAirDate_UpdatesPremiereAndYear()
    {
        var episode = new Episode { Name = "X", PremiereDate = new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc) };
        var newAirDate = new DateTime(2026, 8, 15);
        var newPremiere = DateTime.SpecifyKind(newAirDate, DateTimeKind.Local).ToUniversalTime();
        var tmdbEpisode = new TvSeasonEpisode { Name = "X", AirDate = newAirDate };

        Assert.True(TmdbMissingEpisodeProvider.UpdateVirtualEpisode(episode, tmdbEpisode, newPremiere));
        Assert.Equal(newPremiere, episode.PremiereDate);
        Assert.Equal(2026, episode.ProductionYear);
    }

    [Fact]
    public void BuildSeasonSortNameTemplate_NoNameSortedPhysicalSeason_ReturnsNull()
    {
        // No physical season carries a forced (name-based) sort name -> virtual seasons keep their
        // bare-index sort, so no template is produced.
        var seasons = new[]
        {
            PhysicalSeason(1, forcedSortName: null),
            VirtualSeason(3),
        };

        Assert.Null(TmdbMissingEpisodeProvider.BuildSeasonSortNameTemplate(seasons));
    }

    [Fact]
    public void BuildSeasonSortNameTemplate_MirrorsSiblingConventionAndSwapsNumber()
    {
        var template = TmdbMissingEpisodeProvider.BuildSeasonSortNameTemplate(new[]
        {
            PhysicalSeason(1, forcedSortName: "Season 01"),
            VirtualSeason(3),
        });

        Assert.NotNull(template);
        // Keeps the sibling's text token and zero-padding width, swapping in the target number.
        Assert.Equal("Season 03", template!(3));
        Assert.Equal("Season 12", template(12));
    }

    [Fact]
    public void BuildSeasonSortNameTemplate_PreservesNonEnglishToken()
    {
        var template = TmdbMissingEpisodeProvider.BuildSeasonSortNameTemplate(new[]
        {
            PhysicalSeason(1, forcedSortName: "Staffel 1"),
            VirtualSeason(2),
        });

        Assert.NotNull(template);
        Assert.Equal("Staffel 2", template!(2));
    }

    [Fact]
    public void BuildSeasonSortNameTemplate_SiblingWithoutDigits_ReturnsNull()
    {
        var template = TmdbMissingEpisodeProvider.BuildSeasonSortNameTemplate(new[]
        {
            PhysicalSeason(1, forcedSortName: "Miniseries"),
            VirtualSeason(2),
        });

        Assert.Null(template);
    }

    [Fact]
    public void BuildSeasonSortNameTemplate_IgnoresVirtualSeasonsAsReference()
    {
        // A virtual season's own forced sort name must not be used as the convention source.
        var virtualWithForced = VirtualSeason(3);
        virtualWithForced.ForcedSortName = "Season 03";

        Assert.Null(TmdbMissingEpisodeProvider.BuildSeasonSortNameTemplate(new[]
        {
            PhysicalSeason(1, forcedSortName: null),
            virtualWithForced,
        }));
    }

    private static Season PhysicalSeason(int indexNumber, string? forcedSortName)
    {
        var season = new Season { IndexNumber = indexNumber, Path = $"/media/show/Season {indexNumber:00}" };
        if (!string.IsNullOrEmpty(forcedSortName))
        {
            season.ForcedSortName = forcedSortName;
        }

        return season;
    }

    // The layout of TMDb's "Seasons" group for a show TMDb keeps as one 35-episode season (Oshi no Ko):
    // three group seasons over TMDb 1x01-1x35, plus two specials.
    private static TvGroupCollection AbsoluteShowSeasonsGroup()
    {
        TvGroup Season(int order, string name, int seasonNumber, int firstEpisode, int count) => new()
        {
            Order = order,
            Name = name,
            Episodes = Enumerable.Range(0, count).Select(i => new TvGroupEpisode
            {
                Order = i,
                Id = (seasonNumber * 1000) + firstEpisode + i,
                SeasonNumber = seasonNumber,
                EpisodeNumber = firstEpisode + i,
                Name = $"TMDb {seasonNumber}x{firstEpisode + i}",
                AirDate = new DateTime(2023, 4, 12, 0, 0, 0, DateTimeKind.Unspecified).AddDays(7 * (firstEpisode + i - 1))
            }).ToList()
        };

        return new TvGroupCollection
        {
            Groups =
            [
                Season(3, "Season3", 1, 25, 11),
                Season(1, "Season1", 1, 1, 11),
                Season(0, "Specials", 0, 1, 2),
                Season(2, "Season2", 1, 12, 13)
            ]
        };
    }

    [Fact]
    public void BuildGroupListings_NumbersEpisodesWithinTheirGroupSeason()
    {
        var listings = TmdbMissingEpisodeProvider.BuildGroupListings(AbsoluteShowSeasonsGroup());

        Assert.Equal([0, 1, 2, 3], listings.Select(l => l.SeasonNumber));
        Assert.Equal([2, 11, 13, 11], listings.Select(l => l.Episodes.Count));

        var season3 = listings.Single(l => l.SeasonNumber == 3);
        Assert.Equal("Season3", season3.Name);
        Assert.Equal(Enumerable.Range(1, 11), season3.Episodes.Select(e => (int)e.EpisodeNumber));
        Assert.All(season3.Episodes, e => Assert.Equal(3, e.SeasonNumber));

        // Season 3, episode 1 is TMDb's 1x25: it keeps that episode's id, title and air date.
        var first = season3.Episodes[0];
        Assert.Equal(1025, first.Id);
        Assert.Equal("TMDb 1x25", first.Name);
        Assert.Equal(new DateTime(2023, 4, 12, 0, 0, 0, DateTimeKind.Unspecified).AddDays(7 * 24), first.AirDate);
    }

    [Fact]
    public void BuildGroupListings_OrdersEpisodesByPosition()
    {
        var group = AbsoluteShowSeasonsGroup();
        var season1 = group.Groups!.Single(g => g.Order == 1);
        season1.Episodes!.Reverse();

        var listing = TmdbMissingEpisodeProvider.BuildGroupListings(group).Single(l => l.SeasonNumber == 1);

        Assert.Equal(Enumerable.Range(1, 11), listing.Episodes.Select(e => (int)e.EpisodeNumber));
        Assert.Equal(Enumerable.Range(1001, 11), listing.Episodes.Select(e => e.Id));
    }

    [Fact]
    public void BuildGroupListings_DuplicateSeasonOrderKeepsFirst()
    {
        var group = AbsoluteShowSeasonsGroup();
        group.Groups!.Add(new TvGroup { Order = 3, Name = "Duplicate", Episodes = [] });

        var listings = TmdbMissingEpisodeProvider.BuildGroupListings(group);

        Assert.Equal("Season3", Assert.Single(listings, l => l.SeasonNumber == 3).Name);
    }

    [Fact]
    public void BuildGroupListings_MissingEpisodesOrGroups_YieldsEmptyListings()
    {
        Assert.Empty(TmdbMissingEpisodeProvider.BuildGroupListings(new TvGroupCollection { Groups = null }));

        var listing = Assert.Single(TmdbMissingEpisodeProvider.BuildGroupListings(
            new TvGroupCollection { Groups = [new TvGroup { Order = 1, Episodes = null }] }));
        Assert.Empty(listing.Episodes);
    }

    [Fact]
    public void FindStalePlaceholders_SwitchingToGroup_RemovesOldAbsoluteNumbers()
    {
        // Placeholders made from TMDb's single season, before the series was given its episode group.
        var oldAbsolute = VirtualEpisode(_today.AddDays(-30), true, 1);
        var oldAbsoluteHigh = VirtualEpisode(_today.AddDays(-30), true, 1);
        var current = VirtualEpisode(_today.AddDays(-30), true, 3);
        var placeholders = new Dictionary<(int Season, int Episode), Episode>
        {
            [(1, 25)] = oldAbsolute,
            [(1, 31)] = oldAbsoluteHigh,
            [(3, 1)] = current
        };
        var listedKeys = TmdbMissingEpisodeProvider.BuildGroupListings(AbsoluteShowSeasonsGroup())
            .SelectMany(l => l.Episodes.Select(e => (l.SeasonNumber, (int)e.EpisodeNumber)))
            .ToHashSet();

        var stale = TmdbMissingEpisodeProvider.FindStalePlaceholders(placeholders, listedKeys);

        Assert.Equal(2, stale.Count());
        Assert.Contains(oldAbsolute, stale);
        Assert.Contains(oldAbsoluteHigh, stale);
    }

    private static Season VirtualSeason(int indexNumber)
        => new Season { IndexNumber = indexNumber, IsVirtualItem = true };

    private static Episode VirtualEpisode(DateTime premiereDate, bool withTmdbId, int? seasonNumber = null)
    {
        var episode = new Episode { PremiereDate = premiereDate, IsVirtualItem = true, ParentIndexNumber = seasonNumber };
        if (withTmdbId)
        {
            episode.SetProviderId(MetadataProvider.Tmdb, "123");
        }

        return episode;
    }
}
