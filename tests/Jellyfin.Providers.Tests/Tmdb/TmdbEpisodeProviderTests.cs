using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Model.Entities;
using MediaBrowser.Providers.Plugins.Tmdb;
using MediaBrowser.Providers.Plugins.Tmdb.TV;
using Xunit;

namespace Jellyfin.Providers.Tests.Tmdb;

public class TmdbEpisodeProviderTests
{
    private static Series GroupedSeries()
    {
        var series = new Series();
        series.SetProviderId(MetadataProvider.Tmdb, "209867");
        series.SetProviderId(TmdbEpisodeGroupId.ProviderKey, "679231eba8ce3489ceb57efc");
        return series;
    }

    [Fact]
    public void NeedsEpisodeGroupLookup_UnidentifiedEpisodeOfGroupedSeries_IsTrue()
    {
        // Frieren S02E06, refreshed before the group was set: only OMDb found it.
        var episode = new Episode { ParentIndexNumber = 2, IndexNumber = 6 };
        episode.SetProviderId(MetadataProvider.Imdb, "tt0000000");

        Assert.True(TmdbEpisodeProvider.NeedsEpisodeGroupLookup(episode, GroupedSeries()));
    }

    [Fact]
    public void NeedsEpisodeGroupLookup_IdentifiedEpisode_IsFalse()
    {
        var episode = new Episode();
        episode.SetProviderId(MetadataProvider.Tmdb, "6855839");

        Assert.False(TmdbEpisodeProvider.NeedsEpisodeGroupLookup(episode, GroupedSeries()));
    }

    [Fact]
    public void NeedsEpisodeGroupLookup_SeriesWithoutGroup_IsFalse()
    {
        var series = new Series();
        series.SetProviderId(MetadataProvider.Tmdb, "209867");

        Assert.False(TmdbEpisodeProvider.NeedsEpisodeGroupLookup(new Episode(), series));
        Assert.False(TmdbEpisodeProvider.NeedsEpisodeGroupLookup(new Episode(), null));
    }

    [Fact]
    public void NeedsEpisodeGroupLookup_VirtualEpisode_IsFalse()
    {
        var episode = new Episode { IsVirtualItem = true };

        Assert.False(TmdbEpisodeProvider.NeedsEpisodeGroupLookup(episode, GroupedSeries()));
    }
}
