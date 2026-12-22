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

public sealed class ContinueWatchingControllerTests : IClassFixture<JellyfinApplicationFactory>
{
    private const long HalfwayTicks = 600_000_000;

    private readonly JellyfinApplicationFactory _factory;

    public ContinueWatchingControllerTests(JellyfinApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ContinueWatching_HidesOneItemUntilItIsPlayedAgainOrShown()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(await AuthHelper.CompleteStartupAsync(client));
        var user = await AuthHelper.GetUserDtoAsync(client);
        var services = _factory.Services;
        var dbUser = services.GetRequiredService<IUserManager>().GetUserById(user.Id)!;
        var userDataManager = services.GetRequiredService<IUserDataManager>();
        var episodes = await AddEpisodesAsync(services, cancellationToken);
        var (fourth, sixth, otherShow) = (episodes[0], episodes[1], episodes[2]);

        void Save(Episode episode, UserDataSaveReason reason, long? position = null)
        {
            var data = userDataManager.GetUserData(dbUser, episode)!;
            if (position.HasValue)
            {
                data.PlaybackPositionTicks = position.Value;
            }

            userDataManager.SaveUserData(dbUser, episode, data, reason, cancellationToken);
        }

        // Two shows have an episode in progress
        Save(fourth, UserDataSaveReason.PlaybackProgress, HalfwayTicks);
        Save(otherShow, UserDataSaveReason.PlaybackProgress, HalfwayTicks);
        Assert.Equal(Sorted(fourth, otherShow), await GetResumeIdsAsync(client, cancellationToken));

        // Removing the episode leaves the rest of the list as it was, and keeps the position
        await AssertStatusAsync(HttpStatusCode.NoContent, client.PostAsync($"UserItems/{fourth.Id}/ContinueWatching", null, cancellationToken));
        Assert.Equal(Sorted(otherShow), await GetResumeIdsAsync(client, cancellationToken));
        Assert.Equal(HalfwayTicks, userDataManager.GetUserData(dbUser, fourth)!.PlaybackPositionTicks);

        // Removing it again changes nothing
        await AssertStatusAsync(HttpStatusCode.NoContent, client.PostAsync($"UserItems/{fourth.Id}/ContinueWatching", null, cancellationToken));

        // Progress alone does not bring it back, as a client keeps reporting it for the video it is playing
        Save(fourth, UserDataSaveReason.PlaybackProgress);
        Assert.Equal(Sorted(otherShow), await GetResumeIdsAsync(client, cancellationToken));

        // Another episode of the same show shows up, and the removed one stays out
        Save(sixth, UserDataSaveReason.PlaybackStart, HalfwayTicks);
        Assert.Equal(Sorted(sixth, otherShow), await GetResumeIdsAsync(client, cancellationToken));

        // Playing the removed episode again and leaving it halfway puts it back
        Save(fourth, UserDataSaveReason.PlaybackStart);
        Save(fourth, UserDataSaveReason.PlaybackProgress, HalfwayTicks + 1);
        Assert.Equal(Sorted(fourth, sixth, otherShow), await GetResumeIdsAsync(client, cancellationToken));

        // Showing it again by hand works too, and showing an item that is not removed is fine
        await AssertStatusAsync(HttpStatusCode.NoContent, client.PostAsync($"UserItems/{sixth.Id}/ContinueWatching", null, cancellationToken));
        Assert.Equal(Sorted(fourth, otherShow), await GetResumeIdsAsync(client, cancellationToken));

        await AssertStatusAsync(HttpStatusCode.NoContent, client.DeleteAsync($"UserItems/{sixth.Id}/ContinueWatching", cancellationToken));
        Assert.Equal(Sorted(fourth, sixth, otherShow), await GetResumeIdsAsync(client, cancellationToken));
        await AssertStatusAsync(HttpStatusCode.NoContent, client.DeleteAsync($"UserItems/{sixth.Id}/ContinueWatching", cancellationToken));

        // Unknown items are not found, folders and other users are refused
        await AssertStatusAsync(HttpStatusCode.NotFound, client.PostAsync($"UserItems/{Guid.NewGuid()}/ContinueWatching", null, cancellationToken));
        await AssertStatusAsync(HttpStatusCode.BadRequest, client.PostAsync($"UserItems/{fourth.SeriesId}/ContinueWatching", null, cancellationToken));
        await AssertStatusAsync(HttpStatusCode.NotFound, client.PostAsync($"UserItems/{fourth.Id}/ContinueWatching?userId={Guid.NewGuid()}", null, cancellationToken));
    }

    private static Guid[] Sorted(params Episode[] episodes) => episodes.Select(e => e.Id).Order().ToArray();

    private static async Task AssertStatusAsync(HttpStatusCode expected, Task<HttpResponseMessage> request)
    {
        using var response = await request;
        Assert.Equal(expected, response.StatusCode);
    }

    private static async Task<Guid[]> GetResumeIdsAsync(HttpClient client, CancellationToken cancellationToken)
    {
        var result = await client.GetFromJsonAsync<QueryResult<BaseItemDto>>("UserItems/Resume?mediaTypes=Video", JsonDefaults.Options, cancellationToken);
        Assert.NotNull(result);
        return result.Items.Select(i => i.Id).Order().ToArray();
    }

    private static async Task<Episode[]> AddEpisodesAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var library = (LibraryManager)services.GetRequiredService<ILibraryManager>();
        var mediaPath = Path.Combine(services.GetRequiredService<IServerApplicationPaths>().ProgramDataPath, "continue-watching");
        var files = new[]
        {
            Path.Combine(mediaPath, "Hidden Show", "Season 1", "Hidden Show - S01E04.mkv"),
            Path.Combine(mediaPath, "Hidden Show", "Season 1", "Hidden Show - S01E06.mkv"),
            Path.Combine(mediaPath, "Other Show", "Season 1", "Other Show - S01E01.mkv")
        };
        foreach (var file in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllBytesAsync(file, [], cancellationToken);
        }

        await library.AddVirtualFolder(
            "Continue Watching",
            CollectionTypeOptions.tvshows,
            new LibraryOptions { PathInfos = [new MediaPathInfo(mediaPath)] },
            refreshLibrary: false);
        await library.ValidateMediaLibraryInternal(new Progress<double>(), cancellationToken);

        return files.Select(f => Assert.IsType<Episode>(library.FindByPath(f, false))).ToArray();
    }
}
