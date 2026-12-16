using Xunit;

namespace Jellyfin.Server.Implementations.Tests.Library
{
    public class LibraryManagerFlatSeasonTests
    {
        [Theory]
        [InlineData(22, 22, true)]
        [InlineData(1, 22, true)]
        [InlineData(23, 22, false)]
        [InlineData(null, 22, false)]
        [InlineData(22, null, false)]
        [InlineData(null, null, false)]
        public void FitsFirstSeason_OnlyWhenEveryEpisodeIsInSeasonOne(int? lastEpisode, int? firstSeasonCount, bool expected)
            => Assert.Equal(expected, Emby.Server.Implementations.Library.LibraryManager.FitsFirstSeason(lastEpisode, firstSeasonCount));
    }
}
