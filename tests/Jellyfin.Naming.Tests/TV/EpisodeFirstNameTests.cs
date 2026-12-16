using Emby.Naming.Common;
using Emby.Naming.TV;
using Xunit;

namespace Jellyfin.Naming.Tests.TV
{
    public class EpisodeFirstNameTests
    {
        private readonly EpisodePathParser _parser = new(new NamingOptions());

        [Theory]
        [InlineData("/media/Psycho-Pass/ep.01 - Crime Coefficient.mkv", 1, null)]
        [InlineData("/media/Psycho-Pass/ep.22 - Perfect World.mkv", 22, null)]
        [InlineData("/media/Show/Ep 05 - A Title.mkv", 5, null)]
        [InlineData("/media/Show/Ep05.mkv", 5, null)]
        [InlineData("/media/Show/E07 - Title.mkv", 7, null)]
        [InlineData("/media/Show/e_08.mkv", 8, null)]
        [InlineData("/media/Show/Episode 12 - Title - With Dashes.mkv", 12, null)]
        [InlineData("/media/Show/episode.003.mkv", 3, null)]
        [InlineData("/media/Show/ep.01-02 - Two Parter.mkv", 1, 2)]
        [InlineData("/media/Show/E01-E02.mkv", 1, 2)]
        [InlineData(@"D:\media\Psycho-Pass\ep.10 - Methuselah's Game.mkv", 10, null)]
        public void Parse_EpisodeFirstName_InFlatFolder_FindsEpisode(string path, int episode, int? endingEpisode)
        {
            var result = _parser.Parse(path, false, allowFlatEpisodeNames: true);

            Assert.True(result.Success);
            Assert.Null(result.SeriesName);
            Assert.Null(result.SeasonNumber);
            Assert.Equal(episode, result.EpisodeNumber);
            Assert.Equal(endingEpisode, result.EndingEpisodeNumber);
        }

        [Fact]
        public void Parse_EpisodeFirstName_OutsideFlatFolder_IsUnchanged()
        {
            var result = _parser.Parse("/media/Psycho-Pass/ep.01 - Crime Coefficient.mkv", false, allowFlatEpisodeNames: false);

            Assert.False(result.Success && result.EpisodeNumber.HasValue);
        }

        [Theory]
        [InlineData("/media/Movies/01 - Opening.mkv")]
        [InlineData("/media/Movies/01 Kara No Kyoukai - Fukan Fuukei-1.mkv")]
        [InlineData("/media/Movies/Example Movie (2010).mkv")]
        [InlineData("/media/Movies/Epic Movie.mkv")]
        [InlineData("/media/Movies/E.T. the Extra-Terrestrial.mkv")]
        [InlineData("/media/Movies/E3 2019 Showcase.mkv")]
        [InlineData("/media/Movies/Episode One Remastered.mkv")]
        [InlineData("/media/Movies/Ep 2 Behind The Scenes.mkv")]
        public void Parse_NamesThatAreNotEpisodeFirst_AreNotMatched(string path)
        {
            var result = _parser.Parse(path, false, allowFlatEpisodeNames: true);

            Assert.False(result.Success && result.SeriesName is null && result.EpisodeNumber.HasValue);
        }
    }
}
