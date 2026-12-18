using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Emby.Naming.Common;
using Emby.Server.Implementations.Library.Resolvers.TV;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.Providers;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.Library
{
    public class SeriesResolverTests
    {
        private static readonly NamingOptions _namingOptions = new();
        private readonly SeriesResolver _resolver;
        private readonly Mock<ILibraryManager> _libraryManagerMock;

        public SeriesResolverTests()
        {
            _libraryManagerMock = new Mock<ILibraryManager>();
            // Return null so that configuredContentType != CollectionType.tvshows, allowing series resolution.
            _libraryManagerMock
                .Setup(m => m.GetConfiguredContentType(It.IsAny<string>()))
                .Returns((CollectionType?)null);

            _resolver = new SeriesResolver(Mock.Of<ILogger<SeriesResolver>>(), _namingOptions);
        }

        private MediaBrowser.Controller.Library.ItemResolveArgs MakeTvArgs(string path) =>
            new(Mock.Of<IServerApplicationPaths>(), _libraryManagerMock.Object)
            {
                CollectionType = CollectionType.tvshows,
                FileSystemChildren = [],
                FileInfo = new FileSystemMetadata
                {
                    FullName = path,
                    IsDirectory = true
                }
            };

        private MediaBrowser.Controller.Library.ItemResolveArgs MakeMixedArgs(string path)
        {
            var args = MakeTvArgs(path);
            args.CollectionType = null;
            return args;
        }

        private static FileSystemMetadata File(string folder, string name) =>
            new() { FullName = Path.Combine(folder, name), IsDirectory = false };

        [Theory]
        [InlineData("/media/Show [tvdbid=12345]", MetadataProvider.Tvdb, "12345")]
        [InlineData("/media/Show [tvdbid-12345]", MetadataProvider.Tvdb, "12345")]
        [InlineData("/media/Show (tvdbid=12345)", MetadataProvider.Tvdb, "12345")]
        [InlineData("/media/Show [tvmazeid=67890]", MetadataProvider.TvMaze, "67890")]
        [InlineData("/media/Show [tvmazeid-67890]", MetadataProvider.TvMaze, "67890")]
        [InlineData("/media/Show [tmdbid=99999]", MetadataProvider.Tmdb, "99999")]
        [InlineData("/media/Show [tmdbid-99999]", MetadataProvider.Tmdb, "99999")]
        [InlineData("/media/Show [imdbid=tt1234567]", MetadataProvider.Imdb, "tt1234567")]
        [InlineData("/media/Show [imdbid-tt1234567]", MetadataProvider.Imdb, "tt1234567")]
        public void ResolvePath_SeriesFolderWithProviderId_SetsProviderId(string path, MetadataProvider provider, string expectedId)
        {
            var series = _resolver.ResolvePath(MakeTvArgs(path)) as Series;

            Assert.NotNull(series);
            Assert.True(series.TryGetProviderId(provider, out var actualId));
            Assert.Equal(expectedId, actualId);
        }

        [Theory]
        [InlineData("/media/Show [anidbid=11111]", "AniDB", "11111")]
        [InlineData("/media/Show [anilistid=22222]", "AniList", "22222")]
        [InlineData("/media/Show [anisearchid=33333]", "AniSearch", "33333")]
        public void ResolvePath_SeriesFolderWithAniProviderId_SetsProviderId(string path, string providerKey, string expectedId)
        {
            var series = _resolver.ResolvePath(MakeTvArgs(path)) as Series;

            Assert.NotNull(series);
            Assert.True(series.TryGetProviderId(providerKey, out var actualId));
            Assert.Equal(expectedId, actualId);
        }

        [Fact]
        public void ResolvePath_SeriesFolderWithMultipleProviderIds_SetsAll()
        {
            var series = _resolver.ResolvePath(MakeTvArgs("/media/Show [tvdbid=12345][tmdbid=99999]")) as Series;

            Assert.NotNull(series);
            Assert.True(series.TryGetProviderId(MetadataProvider.Tvdb, out var tvdbId));
            Assert.Equal("12345", tvdbId);
            Assert.True(series.TryGetProviderId(MetadataProvider.Tmdb, out var tmdbId));
            Assert.Equal("99999", tmdbId);
        }

        [Fact]
        public void ResolvePath_SeriesFolderWithNoProviderId_HasNoProviderIds()
        {
            var series = _resolver.ResolvePath(MakeTvArgs("/media/Show")) as Series;

            Assert.NotNull(series);
            Assert.False(series.TryGetProviderId(MetadataProvider.Tvdb, out _));
            Assert.False(series.TryGetProviderId(MetadataProvider.TvMaze, out _));
            Assert.False(series.TryGetProviderId(MetadataProvider.Tmdb, out _));
            Assert.False(series.TryGetProviderId(MetadataProvider.Imdb, out _));
            Assert.False(series.TryGetProviderId("AniDB", out _));
            Assert.False(series.TryGetProviderId("AniList", out _));
            Assert.False(series.TryGetProviderId("AniSearch", out _));
        }

        [Fact]
        public void ResolvePath_SeriesFolderNotInTvShowsCollection_DoesNotResolve()
        {
            // Without CollectionType.tvshows, a plain folder with no tvshow.nfo and
            // no season/episode children should not resolve as a Series.
            var args = MakeMixedArgs("/media/Show [tvdbid=12345]");
            args.FileSystemChildren = [File(args.Path, "notes.txt")];

            Assert.Null(_resolver.ResolvePath(args));
        }

        [Theory]
        [InlineData("/media/Baccano!")]
        [InlineData("/media/Los Simuladores (2002)")]
        public void ResolvePath_EmptyFolderInMixedLibrary_ResolvesSeries(string path)
        {
            var args = MakeMixedArgs(path);
            args.FileSystemChildren = [];

            Assert.IsType<Series>(_resolver.ResolvePath(args));
        }

        [Fact]
        public void ResolvePath_EmptyFolderInMixedLibrary_KeepsNameAndYear()
        {
            var series = Assert.IsType<Series>(_resolver.ResolvePath(MakeMixedArgs("/media/Los Simuladores (2002)")));

            Assert.Equal("Los Simuladores", series.Name);
            Assert.Equal(2002, series.ProductionYear);
        }

        [Fact]
        public void ResolvePath_FolderWithOnlyArtwork_ResolvesSeries()
        {
            var args = MakeMixedArgs("/media/Baccano!");
            args.FileSystemChildren = [File(args.Path, "poster.jpg"), File(args.Path, "backdrop.PNG")];

            Assert.IsType<Series>(_resolver.ResolvePath(args));
        }

        [Theory]
        [InlineData("notes.txt")]
        [InlineData("Example Show S01E01.nfo")]
        [InlineData("movie.mkv")]
        [InlineData("cover.flac")]
        public void ResolvePath_FolderWithOtherFiles_DoesNotResolveAsEmptySeries(string filename)
        {
            var args = MakeMixedArgs("/media/Something");
            args.FileSystemChildren = [File(args.Path, filename)];

            Assert.Null(_resolver.ResolvePath(args));
        }

        [Fact]
        public void ResolvePath_FolderWithOnlyAnotherFolder_DoesNotResolveAsEmptySeries()
        {
            var args = MakeMixedArgs("/media/Something");
            args.FileSystemChildren = [new FileSystemMetadata { FullName = Path.Combine(args.Path, "Extras"), IsDirectory = true }];

            Assert.Null(_resolver.ResolvePath(args));
        }

        [Theory]
        [InlineData("/media/.hidden")]
        [InlineData("/media/@eaDir")]
        [InlineData("/media/$RECYCLE.BIN")]
        [InlineData("/media/#recycle")]
        public void ResolvePath_EmptySystemFolder_DoesNotResolve(string path)
        {
            Assert.Null(_resolver.ResolvePath(MakeMixedArgs(path)));
        }

        [Fact]
        public void ResolvePath_MixedFolderWithExplicitEpisode_ResolvesSeries()
        {
            var args = MakeTvArgs("/media/Example Show");
            args.CollectionType = null;
            args.FileSystemChildren = [Video(args.Path, "Example Show S01E08.mkv")];

            Assert.IsType<Series>(_resolver.ResolvePath(args));
        }

        [Fact]
        public void ResolvePath_MixedFolderWithNumbersInAncestor_RequiresMetadataCheck()
        {
            var args = MakeTvArgs("/media/123-45/Example Show");
            args.CollectionType = null;
            args.FileSystemChildren = [Video(args.Path, "[Group] Example Show - E03 [1080p][MultiSub].mkv")];

            Assert.Null(_resolver.ResolvePath(args));
        }

        [Fact]
        public void ResolvePath_MixedFolderWithEpisodeAmongOtherFiles_ResolvesSeries()
        {
            var args = MakeTvArgs("/media/Example Show");
            args.CollectionType = null;
            args.FileSystemChildren =
            [
                Video(args.Path, "folder.jpg"),
                Video(args.Path, "Example Show S01E01.srt"),
                Video(args.Path, "Example.Show.s02e05.avi")
            ];

            Assert.IsType<Series>(_resolver.ResolvePath(args));
        }

        // The series check must look at each child file's extension, not the folder's.
        // Episode-named non-video files must not make a folder a series, even if the folder name ends in a video extension.
        [Theory]
        [InlineData("/media/Example Show", "Example Show S01E01.nfo")]
        [InlineData("/media/Example Show", "Example Show S01E01.srt")]
        [InlineData("/media/Example Show.mkv", "Example Show S01E01.txt")]
        public void ResolvePath_MixedFolderWithEpisodeNamedNonVideoFile_DoesNotResolve(string path, string filename)
        {
            var args = MakeTvArgs(path);
            args.CollectionType = null;
            args.FileSystemChildren = [Video(path, filename)];

            Assert.Null(_resolver.ResolvePath(args));
        }

        [Theory]
        [InlineData("/media/Example Movie (2010)", "Example Movie (2010).mkv")]
        [InlineData("/media/Example Show", "Example Show - 01.mkv")]
        [InlineData("/media/Example Show", "Example.Show.E02.mkv")]
        public void ResolvePath_MixedFolderWithoutSeasonedEpisode_DoesNotResolve(string path, string filename)
        {
            var args = MakeTvArgs(path);
            args.CollectionType = null;
            args.FileSystemChildren = [Video(path, filename)];

            Assert.Null(_resolver.ResolvePath(args));
        }

        [Fact]
        public void AnalyzeFlatFolder_NumberedAnimeWithSeasonMarker_FindsSeries()
        {
            const string Path = "/media/Chi - Chikyuu no Undou ni Tsuite S01 1080p WEBRip AAC x265-EMBER";
            var candidate = _resolver.AnalyzeFlatFolder(
                Path,
                [
                    Video(Path, "[EMBER] Chi - Chikyuu no Undou ni Tsuite - 08.mkv"),
                    Video(Path, "[EMBER] Chi - Chikyuu no Undou ni Tsuite - 09.mkv")
                ]);

            Assert.NotNull(candidate);
            Assert.Equal("Chi - Chikyuu no Undou ni Tsuite", candidate.Value.Series.Name);
            Assert.True(candidate.Value.HasSeasonMarker);
        }

        [Fact]
        public void AnalyzeFlatFolder_NumberedMoviePack_DoesNotSuggestSeries()
        {
            const string Path = "/media/[Anime Time] Kara No Kyoukai - Full Series [All Movie][1080p]";
            var files = new[]
            {
                Video(Path, "01 Kara No Kyoukai - Fukan Fuukei-1.mkv"),
                Video(Path, "02 Kara No Kyoukai - Satsujin Kousatsu-2.mkv")
            };

            Assert.Null(_resolver.AnalyzeFlatFolder(Path, files));
        }

        [Fact]
        public void AnalyzeFlatFolder_TitleFollowedByReleaseYears_DoesNotSuggestSeries()
        {
            const string Path = "/media/Example Show";
            Assert.Null(_resolver.AnalyzeFlatFolder(Path, [Video(Path, "Example Show 1999.mkv"), Video(Path, "Example Show 2020.mkv")]));
        }

        [Fact]
        public void AnalyzeFlatFolder_EpisodeFirstNames_UsesFolderName()
        {
            const string Path = "/media/Psycho-pass";
            var candidate = _resolver.AnalyzeFlatFolder(
                Path,
                [
                    Video(Path, "ep.01 - Crime Coefficient.mkv"),
                    Video(Path, "ep.02 - Those Who Can See Well.mkv"),
                    Video(Path, "ep.22 - Perfect World.mkv")
                ]);

            Assert.NotNull(candidate);
            Assert.Equal("Psycho-pass", candidate.Value.Series.Name);
            Assert.Null(candidate.Value.EpisodeSeriesName);
            Assert.False(candidate.Value.HasSeasonMarker);
            Assert.Equal(22, candidate.Value.UnseasonedLastEpisode);
        }

        [Fact]
        public void AnalyzeFlatFolder_EpisodeFirstRange_CountsItsLastEpisode()
        {
            const string Path = "/media/Example Show";
            var candidate = _resolver.AnalyzeFlatFolder(
                Path,
                [Video(Path, "ep.01 - Pilot.mkv"), Video(Path, "ep.02-03 - Two Parter.mkv")]);

            Assert.NotNull(candidate);
            Assert.Equal(3, candidate.Value.UnseasonedLastEpisode);
        }

        [Fact]
        public void AnalyzeFlatFolder_NamedAndUnnamedEpisodes_KeepsTheFilesName()
        {
            const string Path = "/media/Witch Hat Atelier";
            var candidate = _resolver.AnalyzeFlatFolder(
                Path,
                [
                    Video(Path, "[Erai-raws] Tongari Boushi no Atelier - 02 [1080p].mkv"),
                    Video(Path, "ep.03 - Untitled.mkv")
                ]);

            Assert.NotNull(candidate);
            Assert.Equal("Tongari Boushi no Atelier", candidate.Value.EpisodeSeriesName);
        }

        [Fact]
        public void AnalyzeFlatFolder_FilesNamingDifferentSeries_DoesNotSuggestSeries()
        {
            const string Path = "/media/Mixed Bag";
            Assert.Null(_resolver.AnalyzeFlatFolder(
                Path,
                [
                    Video(Path, "[Group] First Show - 01.mkv"),
                    Video(Path, "[Group] Second Show - 02.mkv"),
                    Video(Path, "ep.03 - Untitled.mkv")
                ]));
        }

        [Theory]
        [InlineData("/media/Psycho-pass S02", "ep.01 - Enforcer.mkv")]
        [InlineData("/media/Psycho-pass", "Psycho-pass S01E01.mkv")]
        public void AnalyzeFlatFolder_WithAGivenSeason_HasNoUnseasonedEpisodes(string path, string filename)
        {
            var candidate = _resolver.AnalyzeFlatFolder(path, [Video(path, filename), Video(path, filename.Replace("01", "02", System.StringComparison.Ordinal))]);

            Assert.NotNull(candidate);
            Assert.Null(candidate.Value.UnseasonedLastEpisode);
        }

        [Fact]
        public void AnalyzeFlatFolder_NumberedMoviesWithoutPrefix_DoesNotSuggestSeries()
        {
            const string Path = "/media/Collection";
            Assert.Null(_resolver.AnalyzeFlatFolder(Path, [Video(Path, "01 - Opening.mkv"), Video(Path, "02 - Closing.mkv")]));
        }

        [Theory]
        [InlineData("[Reaktor] Serial Experiments Lain [1080p][x265][10-bit][Dual-Audio]", "[Reaktor] Serial Experiments Lain - E{0:00} [1080p][x265][10-bit][Dual-Audio].mkv", "Serial Experiments Lain", "Serial Experiments Lain")]
        [InlineData("Witch Hat Atelier", "[Erai-raws] Tongari Boushi no Atelier - {0:00} [1080p CR WEB-DL AVC AAC][MultiSub][9394EC98].mkv", "Witch Hat Atelier", "Tongari Boushi no Atelier")]
        [InlineData("Sousou no Frieren", "[Erai-raws] Sousou no Frieren 2nd Season - {0:00} [1080p CR WEBRip HEVC AAC][MultiSub][7DC8365B].mkv", "Sousou no Frieren", "Sousou no Frieren")]
        public void AnalyzeFlatFolder_ExtractsBothLookupTitles(string folder, string episodeFormat, string folderTitle, string episodeTitle)
        {
            var path = Path.Combine("/media", folder);
            var candidate = _resolver.AnalyzeFlatFolder(
                path,
                [
                    Video(path, string.Format(CultureInfo.InvariantCulture, episodeFormat, 2)),
                    Video(path, string.Format(CultureInfo.InvariantCulture, episodeFormat, 3)),
                    Video(path, "sample.mkv")
                ]);

            Assert.NotNull(candidate);
            Assert.Equal(folderTitle, candidate.Value.Series.Name);
            Assert.Equal(episodeTitle, candidate.Value.EpisodeSeriesName);
            Assert.False(candidate.Value.HasSeasonMarker);
        }

        [Fact]
        public async Task FindSeriesMetadataAsync_RequiresBothTitlesOnTheSameSeries()
        {
            var provider = new Mock<IRemoteMetadataProvider<Series, SeriesInfo>>();
            var folderOnly = CreateResult("Witch Hat Atelier", "123");
            var episodeOnly = CreateResult("Tongari Boushi no Atelier", "456");
            var match = CreateResult("Witch Hat Atelier", "789");
            match.AlternateSeriesTitles = ["Tongari Boushi no Atelier"];
            provider.SetupSequence(p => p.GetSearchResults(It.IsAny<SeriesInfo>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([folderOnly, episodeOnly])
                .ReturnsAsync([folderOnly, episodeOnly, match, match]);

            var lookup = new SeriesInfo { Name = "Witch Hat Atelier", EpisodeSeriesName = "Tongari Boushi no Atelier" };
            var cancellationToken = TestContext.Current.CancellationToken;

            Assert.Null(await _resolver.FindSeriesMetadataAsync(lookup, [provider.Object], cancellationToken));
            Assert.Same(match, await _resolver.FindSeriesMetadataAsync(lookup, [provider.Object], cancellationToken));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task FindSeriesMetadataAsync_ReturnsOnlyUniqueSeriesMatch(bool ambiguous)
        {
            const string Path = "/media/Example Show";
            var candidate = _resolver.AnalyzeFlatFolder(
                Path,
                [
                    Video(Path, "[Group] Example Show - 07.mkv"),
                    Video(Path, "[Group] Example Show - 08.mkv")
                ]);
            Assert.NotNull(candidate);
            Assert.False(candidate.Value.HasSeasonMarker);

            var firstProvider = new Mock<IRemoteMetadataProvider<Series, SeriesInfo>>();
            firstProvider.Setup(provider => provider.GetSearchResults(It.IsAny<SeriesInfo>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([CreateResult("Different Show", "123")]);

            var match = CreateResult("Example Show", "456");
            var secondProvider = new Mock<IRemoteMetadataProvider<Series, SeriesInfo>>();
            secondProvider.Setup(provider => provider.GetSearchResults(It.IsAny<SeriesInfo>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ambiguous ? [match, CreateResult("Example Show", "789")] : [match]);

            var result = await _resolver.FindSeriesMetadataAsync(
                new SeriesInfo { Name = candidate.Value.Series.Name, Path = Path },
                [firstProvider.Object, secondProvider.Object],
                TestContext.Current.CancellationToken);

            Assert.Same(ambiguous ? null : match, result);
        }

        private static FileSystemMetadata Video(string path, string filename)
            => new() { FullName = Path.Combine(path, filename), Name = filename };

        private static RemoteSearchResult CreateResult(string name, string id)
        {
            var result = new RemoteSearchResult { Name = name };
            result.SetProviderId(MetadataProvider.Tmdb, id);
            return result;
        }
    }
}
