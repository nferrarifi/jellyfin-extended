using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Emby.Server.Implementations.Library;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Jellyfin.Server.Integration.Tests;

public sealed class FlatSeriesScanTests : IClassFixture<JellyfinApplicationFactory>
{
    private readonly JellyfinApplicationFactory _factory;

    public FlatSeriesScanTests(JellyfinApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ScanFlatSeries_ReplacesExistingMovieEntries()
    {
        const string ProviderName = "Test series catalog";
        using var client = _factory.CreateClient();
        await AuthHelper.CompleteStartupAsync(client);
        var cancellationToken = TestContext.Current.CancellationToken;
        var provider = new Mock<IRemoteMetadataProvider<Series, SeriesInfo>>();
        provider.SetupGet(p => p.Name).Returns(ProviderName);
        var witchHat = new RemoteSearchResult
        {
            Name = "Witch Hat Atelier",
            AlternateSeriesTitles = ["Tongari Boushi no Atelier"],
            HasOnlySeasonOne = true
        };
        witchHat.SetProviderId(MetadataProvider.Tmdb, "12345");
        provider.Setup(p => p.GetSearchResults(
                It.Is<SeriesInfo>(info => info.Name == "Witch Hat Atelier" && info.EpisodeSeriesName == "Tongari Boushi no Atelier"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([witchHat]);
        var frieren = new RemoteSearchResult { Name = "Frieren: Beyond Journey's End", AlternateSeriesTitles = ["Sousou no Frieren"] };
        frieren.SetProviderId(MetadataProvider.Tmdb, "23456");
        provider.Setup(p => p.GetSearchResults(
                It.Is<SeriesInfo>(info => info.Name == "Sousou no Frieren" && info.EpisodeSeriesName == "Sousou no Frieren"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([frieren]);
        // Found only once "[1080p][Multiple Subtitle]" is stripped from the folder name
        var babylonia = new RemoteSearchResult
        {
            Name = "Fate/Grand Order Absolute Demonic Front: Babylonia",
            AlternateSeriesTitles = ["Fate/Grand Order: Zettai Majuu Sensen Babylonia"],
            HasOnlySeasonOne = true
        };
        babylonia.SetProviderId(MetadataProvider.Tmdb, "90677");
        provider.Setup(p => p.GetSearchResults(
                It.Is<SeriesInfo>(info => info.Name == "Fate Grand Order - Zettai Majuu Sensen Babylonia"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([babylonia]);
        // Several seasons in the catalog, and the files give neither a season nor the series' name
        var psychoPass = new RemoteSearchResult { Name = "Psycho-Pass", FirstSeasonEpisodeCount = 22 };
        psychoPass.SetProviderId(MetadataProvider.Tmdb, "43865");
        provider.Setup(p => p.GetSearchResults(
                It.Is<SeriesInfo>(info => info.Name == "Psycho-pass" && info.EpisodeSeriesName == "Psycho-pass"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([psychoPass]);
        var longShow = new RemoteSearchResult { Name = "Long Show", FirstSeasonEpisodeCount = 22 };
        longShow.SetProviderId(MetadataProvider.Tmdb, "34567");
        provider.Setup(p => p.GetSearchResults(
                It.Is<SeriesInfo>(info => info.Name == "Long Show"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([longShow]);
        provider.Setup(p => p.GetMetadata(It.IsAny<SeriesInfo>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MetadataResult<Series>());
        var appHost = _factory.Services.GetRequiredService<IServerApplicationHost>();
        _factory.Services.GetRequiredService<IProviderManager>().AddParts([], appHost.GetExports<IMetadataService>(), [provider.Object], [], [], []);

        var appPaths = _factory.Services.GetRequiredService<IServerApplicationPaths>();
        var mediaPath = Path.Combine(appPaths.ProgramDataPath, "scan-media");
        var seriesPath = Path.Combine(mediaPath, "Chi - Chikyuu no Undou ni Tsuite S01 1080p WEBRip AAC x265-EMBER");
        Directory.CreateDirectory(mediaPath);
        await File.WriteAllBytesAsync(Path.Combine(mediaPath, "Unrelated movie.mkv"), [], cancellationToken);

        var libraryManager = (LibraryManager)_factory.Services.GetRequiredService<ILibraryManager>();
        var options = new LibraryOptions
        {
            PathInfos = [new MediaPathInfo(mediaPath)],
            TypeOptions =
            [
                new TypeOptions { Type = "Movie" },
                new TypeOptions { Type = "Series", MetadataFetchers = [ProviderName] },
                new TypeOptions { Type = "Episode" },
                new TypeOptions { Type = "Season" }
            ]
        };
        await libraryManager.AddVirtualFolder("Mixed", null, options, refreshLibrary: false);
        await libraryManager.ValidateMediaLibraryInternal(new Progress<double>(), cancellationToken);
        var library = Assert.IsType<Folder>(libraryManager.FindByPath(mediaPath, true));

        Directory.CreateDirectory(seriesPath);
        var firstPath = Path.Combine(seriesPath, "[EMBER] Chi - Chikyuu no Undou ni Tsuite - 08.mkv");
        var secondPath = Path.Combine(seriesPath, "[EMBER] Chi - Chikyuu no Undou ni Tsuite - 09.mkv");
        await File.WriteAllBytesAsync(firstPath, [], cancellationToken);
        await File.WriteAllBytesAsync(secondPath, [], cancellationToken);
        var catalogSeriesPath = Path.Combine(mediaPath, "Witch Hat Atelier");
        Directory.CreateDirectory(catalogSeriesPath);
        var catalogEpisodePath = Path.Combine(catalogSeriesPath, "[Erai-raws] Tongari Boushi no Atelier - E03 [1080p][MultiSub].mkv");
        await File.WriteAllBytesAsync(catalogEpisodePath, [], cancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(catalogSeriesPath, "[Erai-raws] Tongari Boushi no Atelier - E04 [1080p][MultiSub].mkv"), [], cancellationToken);
        var frierenPath = Path.Combine(mediaPath, "Sousou no Frieren");
        Directory.CreateDirectory(frierenPath);
        var frierenSecondSeasonPath = Path.Combine(frierenPath, "[Erai-raws] Sousou no Frieren 2nd Season - 02 [1080p CR WEBRip HEVC AAC][MultiSub][7DC8365B].mkv");
        var frierenUnspecifiedSeasonPath = Path.Combine(frierenPath, "[Erai-raws] Sousou no Frieren - 03 [1080p][MultiSub].mkv");
        await File.WriteAllBytesAsync(frierenSecondSeasonPath, [], cancellationToken);
        await File.WriteAllBytesAsync(frierenUnspecifiedSeasonPath, [], cancellationToken);

        var babyloniaPath = Path.Combine(mediaPath, "[Erai-raws] Fate Grand Order - Zettai Majuu Sensen Babylonia [1080p][Multiple Subtitle]");
        Directory.CreateDirectory(babyloniaPath);
        var babyloniaEpisodePath = Path.Combine(babyloniaPath, "[Erai-raws] Fate Grand Order - Zettai Majuu Sensen Babylonia - 01 [1080p][Multiple Subtitle].mkv");
        await File.WriteAllBytesAsync(babyloniaEpisodePath, [], cancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(babyloniaPath, "[Erai-raws] Fate Grand Order - Zettai Majuu Sensen Babylonia - 02 [1080p][Multiple Subtitle].mkv"), [], cancellationToken);

        var psychoPassPath = Path.Combine(mediaPath, "Psycho-pass");
        Directory.CreateDirectory(psychoPassPath);
        var psychoPassFirstPath = Path.Combine(psychoPassPath, "ep.01 - Crime Coefficient.mkv");
        var psychoPassLastPath = Path.Combine(psychoPassPath, "ep.22 - Perfect World.mkv");
        await File.WriteAllBytesAsync(psychoPassFirstPath, [], cancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(psychoPassPath, "ep.02 - Those Who Can See Well.mkv"), [], cancellationToken);
        await File.WriteAllBytesAsync(psychoPassLastPath, [], cancellationToken);

        var longShowPath = Path.Combine(mediaPath, "Long Show");
        Directory.CreateDirectory(longShowPath);
        var longShowFirstPath = Path.Combine(longShowPath, "ep.01 - Start.mkv");
        await File.WriteAllBytesAsync(longShowFirstPath, [], cancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(longShowPath, "ep.23 - Past The First Season.mkv"), [], cancellationToken);

        var directoryService = _factory.Services.GetRequiredService<IDirectoryService>();
        directoryService.Invalidate(seriesPath);
        var oldFolder = new Folder { Path = seriesPath };
        var movie = new Movie { Path = firstPath };
        Assert.True(ResolverHelper.SetInitialItemValues(oldFolder, library, libraryManager, directoryService));
        libraryManager.CreateItems([oldFolder], library, cancellationToken);
        Assert.True(ResolverHelper.SetInitialItemValues(movie, oldFolder, libraryManager, directoryService));
        libraryManager.CreateItems([movie], oldFolder, cancellationToken);

        await libraryManager.ValidateMediaLibraryInternal(new Progress<double>(), cancellationToken);

        var series = Assert.IsType<Series>(libraryManager.FindByPath(seriesPath, true));
        var first = Assert.IsType<Episode>(libraryManager.FindByPath(firstPath, false));
        var second = Assert.IsType<Episode>(libraryManager.FindByPath(secondPath, false));
        Assert.Equal(series.Id, first.SeriesId);
        Assert.Equal(series.Id, second.SeriesId);
        Assert.Equal(1, first.ParentIndexNumber);
        Assert.Equal(8, first.IndexNumber);
        Assert.Equal(9, second.IndexNumber);
        Assert.Null(libraryManager.GetItemById(movie.Id));

        provider.Verify(
            p => p.GetSearchResults(It.Is<SeriesInfo>(info => info.Name == "Witch Hat Atelier" && info.EpisodeSeriesName == "Tongari Boushi no Atelier"), It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
        var catalogSeries = Assert.IsType<Series>(libraryManager.FindByPath(catalogSeriesPath, true));
        Assert.Equal("12345", catalogSeries.GetProviderId(MetadataProvider.Tmdb));
        var catalogEpisode = Assert.IsType<Episode>(libraryManager.FindByPath(catalogEpisodePath, false));
        Assert.Equal(catalogSeries.Id, catalogEpisode.SeriesId);
        Assert.Equal(1, catalogEpisode.ParentIndexNumber);
        Assert.Equal(3, catalogEpisode.IndexNumber);

        var frierenSeries = Assert.IsType<Series>(libraryManager.FindByPath(frierenPath, true));
        Assert.Equal("23456", frierenSeries.GetProviderId(MetadataProvider.Tmdb));
        var secondSeasonEpisode = Assert.IsType<Episode>(libraryManager.FindByPath(frierenSecondSeasonPath, false));
        Assert.Equal(frierenSeries.Id, secondSeasonEpisode.SeriesId);
        Assert.Equal(2, secondSeasonEpisode.ParentIndexNumber);
        Assert.Equal(2, secondSeasonEpisode.IndexNumber);
        var unspecifiedSeasonEpisode = Assert.IsType<Episode>(libraryManager.FindByPath(frierenUnspecifiedSeasonPath, false));
        Assert.Equal(3, unspecifiedSeasonEpisode.IndexNumber);
        Assert.Null(unspecifiedSeasonEpisode.ParentIndexNumber);

        // The first try searches with the tags left in the name, the fallback without them
        provider.Verify(
            p => p.GetSearchResults(It.Is<SeriesInfo>(info => info.Name == "Fate Grand Order - Zettai Majuu Sensen Babylonia [1080p][Multiple Subtitle]"), It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
        var babyloniaSeries = Assert.IsType<Series>(libraryManager.FindByPath(babyloniaPath, true));
        Assert.Equal("90677", babyloniaSeries.GetProviderId(MetadataProvider.Tmdb));
        var babyloniaEpisode = Assert.IsType<Episode>(libraryManager.FindByPath(babyloniaEpisodePath, false));
        Assert.Equal(babyloniaSeries.Id, babyloniaEpisode.SeriesId);
        Assert.Equal(1, babyloniaEpisode.ParentIndexNumber);
        Assert.Equal(1, babyloniaEpisode.IndexNumber);

        var psychoPassSeries = Assert.IsType<Series>(libraryManager.FindByPath(psychoPassPath, true));
        Assert.Equal("43865", psychoPassSeries.GetProviderId(MetadataProvider.Tmdb));
        Assert.False(psychoPassSeries.RequireExplicitEpisodeSeason);
        var psychoPassFirst = Assert.IsType<Episode>(libraryManager.FindByPath(psychoPassFirstPath, false));
        var psychoPassLast = Assert.IsType<Episode>(libraryManager.FindByPath(psychoPassLastPath, false));
        Assert.Equal(psychoPassSeries.Id, psychoPassFirst.SeriesId);
        Assert.Equal(1, psychoPassFirst.ParentIndexNumber);
        Assert.Equal(1, psychoPassFirst.IndexNumber);
        Assert.Equal(1, psychoPassLast.ParentIndexNumber);
        Assert.Equal(22, psychoPassLast.IndexNumber);

        // Episode 23 is past the catalog's season one, so the season is not guessed
        var longShowSeries = Assert.IsType<Series>(libraryManager.FindByPath(longShowPath, true));
        Assert.True(longShowSeries.RequireExplicitEpisodeSeason);
        var longShowFirst = Assert.IsType<Episode>(libraryManager.FindByPath(longShowFirstPath, false));
        Assert.Equal(longShowSeries.Id, longShowFirst.SeriesId);
        Assert.Null(longShowFirst.ParentIndexNumber);
    }
}
