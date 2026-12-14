using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Emby.Server.Implementations.Library;
using Jellyfin.Data.Enums;
using Jellyfin.Extensions.Json;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Jellyfin.Server.Integration.Tests.Controllers;

public sealed class EpisodeReleasesControllerTests : IClassFixture<JellyfinApplicationFactory>
{
    private readonly JellyfinApplicationFactory _factory;

    public EpisodeReleasesControllerTests(JellyfinApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ReleaseCheck_PicksUpNewEpisodeFile_ThenWaitsBeforeCheckingAgain()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(await AuthHelper.CompleteStartupAsync(client));
        var services = _factory.Services;
        var libraryManager = services.GetRequiredService<ILibraryManager>();
        var (series, seasonPath) = await AddSeriesAsync(services, cancellationToken);
        Assert.Single(GetEpisodes(libraryManager, series));

        // An episode is released and its file is added, with no library scan since
        await File.WriteAllBytesAsync(Path.Combine(seasonPath, "Dandadan S01E02.mkv"), [], cancellationToken);
        var season = Assert.Single(libraryManager.GetItemList(new InternalItemsQuery
        {
            AncestorIds = [series.Id],
            IncludeItemTypes = [BaseItemKind.Season]
        }));

        // Opening the season checks its series
        var checkedSeason = await CheckAsync(client, season.Id, cancellationToken);
        Assert.Equal(EpisodeReleaseCheckResult.Changed, checkedSeason);

        var episodes = GetEpisodes(libraryManager, series);
        Assert.Equal([1, 2], episodes.Select(e => e.IndexNumber ?? 0).Order());
        Assert.All(episodes, e => Assert.False(e.IsVirtualItem));

        // Opening the series right after does not check it again
        Assert.Equal(EpisodeReleaseCheckResult.Skipped, await CheckAsync(client, series.Id, cancellationToken));

        // Unknown items are not found, and other item types are refused
        using var missing = await client.PostAsync($"Shows/{Guid.NewGuid()}/ReleaseCheck", null, cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        var user = await AuthHelper.GetUserDtoAsync(client);
        var root = await AuthHelper.GetRootFolderDtoAsync(client, user.Id);
        using var refused = await client.PostAsync($"Shows/{root.Id}/ReleaseCheck", null, cancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    private static async Task<EpisodeReleaseCheckResult> CheckAsync(System.Net.Http.HttpClient client, Guid itemId, CancellationToken cancellationToken)
    {
        using var response = await client.PostAsync($"Shows/{itemId}/ReleaseCheck", null, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<EpisodeReleaseCheckDto>(JsonDefaults.Options, cancellationToken);
        Assert.NotNull(result);
        return result.Result;
    }

    private static Episode[] GetEpisodes(ILibraryManager libraryManager, Series series)
        => libraryManager.GetItemList(new InternalItemsQuery
        {
            AncestorIds = [series.Id],
            IncludeItemTypes = [BaseItemKind.Episode]
        }).OfType<Episode>().ToArray();

    private static async Task<(Series Series, string SeasonPath)> AddSeriesAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var library = (LibraryManager)services.GetRequiredService<ILibraryManager>();
        var mediaPath = Path.Combine(services.GetRequiredService<IServerApplicationPaths>().ProgramDataPath, "episode-releases");
        var seriesPath = Path.Combine(mediaPath, "Dandadan");
        var seasonPath = Path.Combine(seriesPath, "Season 01");
        Directory.CreateDirectory(seasonPath);
        await File.WriteAllBytesAsync(Path.Combine(seasonPath, "Dandadan S01E01.mkv"), [], cancellationToken);
        await library.AddVirtualFolder(
            "Episode Releases",
            CollectionTypeOptions.tvshows,
            new LibraryOptions { PathInfos = [new MediaPathInfo(mediaPath)] },
            refreshLibrary: false);
        await library.ValidateMediaLibraryInternal(new Progress<double>(), cancellationToken);
        return (Assert.IsType<Series>(library.FindByPath(seriesPath, true)), seasonPath);
    }
}
