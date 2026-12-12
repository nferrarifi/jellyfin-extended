using System;
using System.IO;
using System.Net;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Emby.Server.Implementations.Library;
using Jellyfin.Extensions.Json;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Jellyfin.Server.Integration.Tests.Controllers;

public sealed class TrackPreferencesControllerTests : IClassFixture<JellyfinApplicationFactory>
{
    private readonly JellyfinApplicationFactory _factory;

    public TrackPreferencesControllerTests(JellyfinApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task TrackPreferences_AreSavedReadAndRemoved()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(await AuthHelper.CompleteStartupAsync(client));
        var user = await AuthHelper.GetUserDtoAsync(client);
        var services = _factory.Services;
        var userManager = services.GetRequiredService<IUserManager>();
        var userDataManager = services.GetRequiredService<IUserDataManager>();
        var movie = await AddMovieAsync(services, cancellationToken);
        var url = $"Items/{movie.Id}/TrackPreferences";

        // Nothing set yet
        var empty = await client.GetFromJsonAsync<ItemTrackPreferenceDto>(url, JsonDefaults.Options, cancellationToken);
        Assert.NotNull(empty);
        Assert.True(empty.IsEmpty);

        // Saving forgets the subtitle track picked while playing, and keeps the audio one as audio is not set
        var dbUser = userManager.GetUserById(user.Id)!;
        var userData = userDataManager.GetUserData(dbUser, movie)!;
        userData.AudioStreamIndex = 1;
        userData.SubtitleStreamIndex = 3;
        userDataManager.SaveUserData(dbUser, movie, userData, UserDataSaveReason.PlaybackProgress, cancellationToken);

        using (var saved = await client.PostAsJsonAsync(url, new ItemTrackPreferenceDto { SubtitleLanguage = "jpn" }, JsonDefaults.Options, cancellationToken))
        {
            Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        }

        var preference = await client.GetFromJsonAsync<ItemTrackPreferenceDto>(url, JsonDefaults.Options, cancellationToken);
        Assert.NotNull(preference);
        Assert.Equal("jpn", preference.SubtitleLanguage);
        Assert.Null(preference.AudioLanguage);
        Assert.False(preference.DisableSubtitles);

        // Read through the library, as playback does, which holds the copy the server updated
        var libraryManager = services.GetRequiredService<ILibraryManager>();
        var remembered = userDataManager.GetUserData(dbUser, libraryManager.GetItemById(movie.Id)!)!;
        Assert.Equal(1, remembered.AudioStreamIndex);
        Assert.Null(remembered.SubtitleStreamIndex);

        // Turning subtitles off replaces the language
        using (var off = await client.PostAsJsonAsync(url, new ItemTrackPreferenceDto { AudioLanguage = "jpn", SubtitleLanguage = "eng", DisableSubtitles = true }, JsonDefaults.Options, cancellationToken))
        {
            Assert.Equal(HttpStatusCode.NoContent, off.StatusCode);
        }

        preference = await client.GetFromJsonAsync<ItemTrackPreferenceDto>(url, JsonDefaults.Options, cancellationToken);
        Assert.NotNull(preference);
        Assert.Equal("jpn", preference.AudioLanguage);
        Assert.Null(preference.SubtitleLanguage);
        Assert.True(preference.DisableSubtitles);

        // Removing it leaves nothing set
        using (var deleted = await client.DeleteAsync(url, cancellationToken))
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        preference = await client.GetFromJsonAsync<ItemTrackPreferenceDto>(url, JsonDefaults.Options, cancellationToken);
        Assert.NotNull(preference);
        Assert.True(preference.IsEmpty);

        // Unknown items are not found, and other item types are refused
        using var missing = await client.GetAsync($"Items/{Guid.NewGuid()}/TrackPreferences", cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        var root = await AuthHelper.GetRootFolderDtoAsync(client, user.Id);
        using var refused = await client.GetAsync($"Items/{root.Id}/TrackPreferences", cancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    private static async Task<Movie> AddMovieAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var library = (LibraryManager)services.GetRequiredService<ILibraryManager>();
        var mediaPath = Path.Combine(services.GetRequiredService<IServerApplicationPaths>().ProgramDataPath, "track-preferences");
        var moviePath = Path.Combine(mediaPath, "Frieren Movie.mkv");
        Directory.CreateDirectory(mediaPath);
        await File.WriteAllBytesAsync(moviePath, [], cancellationToken);
        await library.AddVirtualFolder(
            "Track Preferences",
            CollectionTypeOptions.movies,
            new LibraryOptions { PathInfos = [new MediaPathInfo(mediaPath)] },
            refreshLibrary: false);
        await library.ValidateMediaLibraryInternal(new Progress<double>(), cancellationToken);
        return Assert.IsType<Movie>(library.FindByPath(moviePath, false));
    }
}
