using MediaBrowser.Providers.Plugins.Tmdb;
using TMDbLib.Objects.General;
using Xunit;

namespace Jellyfin.Providers.Tests.Tmdb;

public static class TmdbAlternateTitlesTests
{
    [Fact]
    public static void MapAlternateTitles_NotReturned_IsNull()
    {
        Assert.Null(TmdbUtils.MapAlternateTitles(null));
    }

    [Fact]
    public static void MapAlternateTitles_Empty_IsEmpty()
    {
        var titles = TmdbUtils.MapAlternateTitles([]);

        Assert.NotNull(titles);
        Assert.Empty(titles);
    }

    [Fact]
    public static void MapAlternateTitles_MapsTitleCountryAndType()
    {
        var titles = TmdbUtils.MapAlternateTitles(
        [
            new AlternativeTitle { Title = " Sousou no Frieren ", Iso_3166_1 = "JP", Type = "Romaji" },
            new AlternativeTitle { Title = "Frieren", Iso_3166_1 = " ", Type = string.Empty }
        ]);

        Assert.NotNull(titles);
        Assert.Collection(
            titles,
            first =>
            {
                Assert.Equal("Sousou no Frieren", first.Title);
                Assert.Equal("JP", first.CountryCode);
                Assert.Equal("Romaji", first.Type);
            },
            second =>
            {
                Assert.Equal("Frieren", second.Title);
                Assert.Null(second.CountryCode);
                Assert.Null(second.Type);
            });
    }

    [Fact]
    public static void MapAlternateTitles_SkipsBlankAndRepeatedTitles()
    {
        var titles = TmdbUtils.MapAlternateTitles(
        [
            new AlternativeTitle { Title = "Sousou no Frieren", Iso_3166_1 = "JP" },
            new AlternativeTitle { Title = "  " },
            new AlternativeTitle { Title = "Sousou no Frieren", Iso_3166_1 = "US" }
        ]);

        Assert.NotNull(titles);
        var title = Assert.Single(titles);
        Assert.Equal("JP", title.CountryCode);
    }
}
