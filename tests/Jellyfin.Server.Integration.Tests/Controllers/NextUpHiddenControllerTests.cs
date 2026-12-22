using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Emby.Server.Implementations.Library;
using Jellyfin.Extensions.Json;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Jellyfin.Server.Integration.Tests.Controllers;

public sealed class NextUpHiddenControllerTests : IClassFixture<JellyfinApplicationFactory>
{
    private readonly JellyfinApplicationFactory _factory;

    public NextUpHiddenControllerTests(JellyfinApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task NextUp_LeavesOutASeriesWhoseNextEpisodeWasRemovedUntilItChanges()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(await AuthHelper.CompleteStartupAsync(client));
        var user = await AuthHelper.GetUserDtoAsync(client);
        var services = _factory.Services;
        var dbUser = services.GetRequiredService<IUserManager>().GetUserById(user.Id)!;
        var userDataManager = services.GetRequiredService<IUserDataManager>();
        var episodes = await AddEpisodesAsync(services, cancellationToken);
        var (first, second, third, otherFirst, otherSecond) = (episodes[0], episodes[1], episodes[2], episodes[3], episodes[4]);

        void Watch(Episode episode)
        {
            var data = userDataManager.GetUserData(dbUser, episode)!;
            data.Played = true;
            data.LastPlayedDate = DateTime.UtcNow;
            userDataManager.SaveUserData(dbUser, episode, data, UserDataSaveReason.PlaybackStart, cancellationToken);
            userDataManager.SaveUserData(dbUser, episode, data, UserDataSaveReason.PlaybackFinished, cancellationToken);
        }

        // The first episode of each show was watched, so the second is next
        Watch(first);
        Watch(otherFirst);
        Assert.Equal(Sorted(second, otherSecond), await GetNextUpIdsAsync(client, null, cancellationToken));

        // Removing a next episode leaves that series out of the list, and not the following episode in its place
        await AssertStatusAsync(HttpStatusCode.NoContent, client.PostAsync($"UserItems/{second.Id}/NextUp", null, cancellationToken));
        Assert.Equal(Sorted(otherSecond), await GetNextUpIdsAsync(client, null, cancellationToken));

        // Removing it again changes nothing, and the series' own page still gets its next episode
        await AssertStatusAsync(HttpStatusCode.NoContent, client.PostAsync($"UserItems/{second.Id}/NextUp", null, cancellationToken));
        Assert.Equal(Sorted(second), await GetNextUpIdsAsync(client, second.SeriesId, cancellationToken));

        // Removing it from Continue Watching is a separate list, so that does not touch Next Up
        await AssertStatusAsync(HttpStatusCode.NoContent, client.PostAsync($"UserItems/{otherSecond.Id}/ContinueWatching", null, cancellationToken));
        Assert.Equal(Sorted(otherSecond), await GetNextUpIdsAsync(client, null, cancellationToken));

        // Watching the removed episode moves the series on, and the following episode shows
        Watch(second);
        Assert.Equal(Sorted(third, otherSecond), await GetNextUpIdsAsync(client, null, cancellationToken));

        // Showing it again by hand works, for an episode that is next
        await AssertStatusAsync(HttpStatusCode.NoContent, client.PostAsync($"UserItems/{third.Id}/NextUp", null, cancellationToken));
        Assert.Equal(Sorted(otherSecond), await GetNextUpIdsAsync(client, null, cancellationToken));
        await AssertStatusAsync(HttpStatusCode.NoContent, client.DeleteAsync($"UserItems/{third.Id}/NextUp", cancellationToken));
        Assert.Equal(Sorted(third, otherSecond), await GetNextUpIdsAsync(client, null, cancellationToken));
        await AssertStatusAsync(HttpStatusCode.NoContent, client.DeleteAsync($"UserItems/{third.Id}/NextUp", cancellationToken));

        // Unknown items are not found, other item types are refused, and so are other users
        await AssertStatusAsync(HttpStatusCode.NotFound, client.PostAsync($"UserItems/{Guid.NewGuid()}/NextUp", null, cancellationToken));
        await AssertStatusAsync(HttpStatusCode.BadRequest, client.PostAsync($"UserItems/{second.SeriesId}/NextUp", null, cancellationToken));
        await AssertStatusAsync(HttpStatusCode.NotFound, client.PostAsync($"UserItems/{third.Id}/NextUp?userId={Guid.NewGuid()}", null, cancellationToken));
    }

    private static Guid[] Sorted(params Episode[] episodes) => episodes.Select(e => e.Id).Order().ToArray();

    private static async Task AssertStatusAsync(HttpStatusCode expected, Task<HttpResponseMessage> request)
    {
        using var response = await request;
        Assert.Equal(expected, response.StatusCode);
    }

    private static async Task<Guid[]> GetNextUpIdsAsync(HttpClient client, Guid? seriesId, CancellationToken cancellationToken)
    {
        var url = seriesId.HasValue ? $"Shows/NextUp?seriesId={seriesId}" : "Shows/NextUp";
        var result = await client.GetFromJsonAsync<QueryResult<BaseItemDto>>(url, JsonDefaults.Options, cancellationToken);
        Assert.NotNull(result);
        return result.Items.Select(i => i.Id).Order().ToArray();
    }

    private static async Task<Episode[]> AddEpisodesAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var library = (LibraryManager)services.GetRequiredService<ILibraryManager>();
        var mediaPath = Path.Combine(services.GetRequiredService<IServerApplicationPaths>().ProgramDataPath, "next-up-hidden");
        var files = new[]
        {
            Path.Combine(mediaPath, "Up Show", "Season 1", "Up Show - S01E01.mkv"),
            Path.Combine(mediaPath, "Up Show", "Season 1", "Up Show - S01E02.mkv"),
            Path.Combine(mediaPath, "Up Show", "Season 1", "Up Show - S01E03.mkv"),
            Path.Combine(mediaPath, "Next Show", "Season 1", "Next Show - S01E01.mkv"),
            Path.Combine(mediaPath, "Next Show", "Season 1", "Next Show - S01E02.mkv")
        };
        foreach (var file in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllBytesAsync(file, [], cancellationToken);
        }

        await library.AddVirtualFolder(
            "Next Up Hidden",
            CollectionTypeOptions.tvshows,
            new LibraryOptions { PathInfos = [new MediaPathInfo(mediaPath)] },
            refreshLibrary: false);
        await library.ValidateMediaLibraryInternal(new Progress<double>(), cancellationToken);

        return files.Select(f => Assert.IsType<Episode>(library.FindByPath(f, false))).ToArray();
    }
}
