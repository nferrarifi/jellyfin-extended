using System.Collections.Generic;
using System.Linq;
using MediaBrowser.Providers.Plugins.Tmdb.TV;
using TMDbLib.Objects.TvShows;
using Xunit;

namespace Jellyfin.Providers.Tests.Tmdb;

public class TmdbEpisodeGroupSelectorTests
{
    // Oshi no Ko on TMDb, as of December 2026: one 35-episode season plus two specials, and episode groups
    // that split it into the three seasons it aired in.
    private static readonly Dictionary<int, int> _aired = new() { [0] = 2, [1] = 35 };
    private static readonly Dictionary<int, int> _seasons = new() { [0] = 2, [1] = 11, [2] = 13, [3] = 11 };
    private static readonly Dictionary<int, int> _crunchyroll = new() { [1] = 11, [2] = 13, [3] = 11 };
    private static readonly Dictionary<int, int> _emptyGroup = [];

    private static List<(int Season, int Episode)> Season3Files()
        => Enumerable.Range(7, 5).Select(e => (3, e)).ToList();

    private static IEnumerable<(string Id, TvGroupType Type, IReadOnlyDictionary<int, int> Layout)> OshiNoKoGroups() =>
    [
        ("temporadas", TvGroupType.Production, _emptyGroup),
        ("crunchyroll", TvGroupType.Production, _crunchyroll),
        ("seasons", TvGroupType.Production, _seasons)
    ];

    [Fact]
    public void Fits_SeasonThreeFilesDoNotFitSingleSeason()
    {
        Assert.False(TmdbEpisodeGroupSelector.Fits(Season3Files(), _aired));
        Assert.True(TmdbEpisodeGroupSelector.Fits(Season3Files(), _seasons));
    }

    [Theory]
    [InlineData(1, 35, true)]
    [InlineData(1, 36, false)]
    [InlineData(1, 0, false)]
    [InlineData(2, 1, false)]
    public void Fits_ChecksSeasonAndEpisodeCount(int season, int episode, bool expected)
    {
        Assert.Equal(expected, TmdbEpisodeGroupSelector.Fits([(season, episode)], _aired));
    }

    [Fact]
    public void ChooseGroup_AgreeingGroups_PicksTheOneWithMoreEpisodes()
    {
        // "Seasons" and "Crunchyroll" lay out the regular seasons the same way; "Seasons" also has the specials.
        Assert.Equal("seasons", TmdbEpisodeGroupSelector.ChooseGroup(Season3Files(), OshiNoKoGroups()));
    }

    [Fact]
    public void ChooseGroup_EqualTotals_KeepsTmdbOrder()
    {
        (string, TvGroupType, IReadOnlyDictionary<int, int>)[] groups = [("first", TvGroupType.Production, _crunchyroll), ("second", TvGroupType.Production, new Dictionary<int, int>(_crunchyroll))];

        Assert.Equal("first", TmdbEpisodeGroupSelector.ChooseGroup(Season3Files(), groups));
    }

    [Fact]
    public void ChooseGroup_FittingGroupsDisagree_ChoosesNothing()
    {
        // A group that splits season 3 into two cours still fits S03E07-E11, but numbers the show differently.
        var split = new Dictionary<int, int> { [1] = 11, [2] = 13, [3] = 11, [4] = 12 };
        (string, TvGroupType, IReadOnlyDictionary<int, int>)[] groups = [("seasons", TvGroupType.Production, _seasons), ("split", TvGroupType.Production, split)];

        Assert.Null(TmdbEpisodeGroupSelector.ChooseGroup(Season3Files(), groups));
    }

    [Fact]
    public void ChooseGroup_NoGroupFits_ChoosesNothing()
    {
        (string, TvGroupType, IReadOnlyDictionary<int, int>)[] groups = [("temporadas", TvGroupType.Production, _emptyGroup), ("aired", TvGroupType.OriginalAirDate, _aired)];

        Assert.Null(TmdbEpisodeGroupSelector.ChooseGroup(Season3Files(), groups));
    }

    [Fact]
    public void ChooseGroup_NoLocalEpisodes_ChoosesNothing()
    {
        Assert.Null(TmdbEpisodeGroupSelector.ChooseGroup([], OshiNoKoGroups()));
    }

    [Fact]
    public void ChooseGroup_PrefersProductionOverStoryArc()
    {
        // JUJUTSU KAISEN: a story-arc group listed first, with as many episodes as the production seasons.
        var storyArc = new Dictionary<int, int> { [0] = 10, [1] = 24, [2] = 23, [3] = 12 };
        var production = new Dictionary<int, int> { [0] = 10, [1] = 24, [2] = 23, [3] = 12 };
        (string, TvGroupType, IReadOnlyDictionary<int, int>)[] groups =
        [
            ("saga", TvGroupType.StoryArc, storyArc),
            ("seasons", TvGroupType.Production, production)
        ];

        Assert.Equal("seasons", TmdbEpisodeGroupSelector.ChooseGroup(Season3Files(), groups));
    }

    [Fact]
    public void ChooseGroup_LowerTypeThatDisagrees_DoesNotBlockPreferredType()
    {
        // Frieren: the production seasons fit, and so does a TV "cours" group that numbers the show differently.
        var seasons = new Dictionary<int, int> { [1] = 28, [2] = 10 };
        var cours = new Dictionary<int, int> { [1] = 16, [2] = 12, [3] = 10 };
        (string, TvGroupType, IReadOnlyDictionary<int, int>)[] groups =
        [
            ("absolute", TvGroupType.Absolute, seasons),
            ("cours", TvGroupType.TV, cours),
            ("seasons", TvGroupType.Production, seasons)
        ];

        Assert.Equal("seasons", TmdbEpisodeGroupSelector.ChooseGroup([(2, 2), (2, 10)], groups));
    }

    [Fact]
    public void ChooseGroup_PreferredTypeDoesNotFit_FallsBackToNextType()
    {
        (string, TvGroupType, IReadOnlyDictionary<int, int>)[] groups =
        [
            ("production", TvGroupType.Production, _aired),
            ("digital", TvGroupType.Digital, _crunchyroll),
            ("arc", TvGroupType.StoryArc, _seasons)
        ];

        Assert.Equal("digital", TmdbEpisodeGroupSelector.ChooseGroup(Season3Files(), groups));
    }
}
