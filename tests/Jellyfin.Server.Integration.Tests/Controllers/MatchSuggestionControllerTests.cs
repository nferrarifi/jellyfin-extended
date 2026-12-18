using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Emby.Server.Implementations.Library;
using Jellyfin.Extensions.Json;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Jellyfin.Server.Integration.Tests.Controllers;

public sealed class MatchSuggestionControllerTests : IClassFixture<JellyfinApplicationFactory>
{
    private readonly JellyfinApplicationFactory _factory;
    private static string? _accessToken;

    public MatchSuggestionControllerTests(JellyfinApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task MatchSuggestion_IsReadAndDismissed_WhenACandidateWasApplied()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(_accessToken ??= await AuthHelper.CompleteStartupAsync(client));
        var services = _factory.Services;
        var repository = services.GetRequiredService<IItemMatchSuggestionRepository>();
        var movie = await AddMovieAsync(services, "tied", cancellationToken);
        var url = $"Items/{movie.Id}/MatchSuggestion";

        using (var none = await client.GetAsync(url, cancellationToken))
        {
            Assert.Equal(HttpStatusCode.NotFound, none.StatusCode);
        }

        repository.Save(Suggestion(movie.Id, MatchSuggestionReason.Tied));

        var suggestion = await client.GetFromJsonAsync<MatchSuggestionDto>(url, JsonDefaults.Options, cancellationToken);
        Assert.NotNull(suggestion);
        Assert.Equal(MatchSuggestionReason.Tied, suggestion.Reason);
        Assert.Equal(["332", "62302"], suggestion.Candidates.Select(c => c.ProviderIds["Tmdb"]));
        Assert.Equal(["AR"], suggestion.Candidates[0].OriginCountries!);
        Assert.Equal(13, suggestion.Candidates[0].SeasonEpisodeCounts![1]);

        // Keeping the match removes the mark for good: the item has a match, so no lookup marks it again
        using (var dismissed = await client.DeleteAsync(url, cancellationToken))
        {
            Assert.Equal(HttpStatusCode.NoContent, dismissed.StatusCode);
        }

        using var gone = await client.GetAsync(url, cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Fact]
    public async Task MatchSuggestion_DismissedWithoutAMatch_IsNotMarkedAgain()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(_accessToken ??= await AuthHelper.CompleteStartupAsync(client));
        var repository = _factory.Services.GetRequiredService<IItemMatchSuggestionRepository>();
        var movie = await AddMovieAsync(_factory.Services, "undecided", cancellationToken);
        var url = $"Items/{movie.Id}/MatchSuggestion";

        repository.Save(Suggestion(movie.Id, MatchSuggestionReason.Undecided));
        Assert.NotNull(repository.Get(movie.Id));

        using (var dismissed = await client.DeleteAsync(url, cancellationToken))
        {
            Assert.Equal(HttpStatusCode.NoContent, dismissed.StatusCode);
        }

        // The next scan finds it ambiguous again, which must not bring the mark back
        repository.Save(Suggestion(movie.Id, MatchSuggestionReason.Undecided));
        Assert.Null(repository.Get(movie.Id));

        // Identifying the item clears even a dismissed mark, so a later ambiguity is reported again
        repository.Remove(movie.Id);
        repository.Save(Suggestion(movie.Id, MatchSuggestionReason.Undecided));
        Assert.NotNull(repository.Get(movie.Id));
    }

    [Fact]
    public async Task MatchSuggestion_UndecidedIsClearedOnceALaterLookupFindsAMatch_ButATiedOneIsKept()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var repository = _factory.Services.GetRequiredService<IItemMatchSuggestionRepository>();
        var undecided = await AddMovieAsync(_factory.Services, "cleared", cancellationToken);
        var tied = await AddMovieAsync(_factory.Services, "kept", cancellationToken);

        repository.Save(Suggestion(undecided.Id, MatchSuggestionReason.Undecided));
        repository.Save(Suggestion(tied.Id, MatchSuggestionReason.Tied));

        repository.RemoveUndecided(undecided.Id);
        repository.RemoveUndecided(tied.Id);

        Assert.Null(repository.Get(undecided.Id));
        Assert.NotNull(repository.Get(tied.Id));
    }

    [Fact]
    public async Task MatchSuggestion_UnknownItem_IsNotFound()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(_accessToken ??= await AuthHelper.CompleteStartupAsync(client));
        var url = $"Items/{Guid.NewGuid()}/MatchSuggestion";

        using var read = await client.GetAsync(url, cancellationToken);
        using var dismissed = await client.DeleteAsync(url, cancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, dismissed.StatusCode);
    }

    private static MatchSuggestionDto Suggestion(Guid itemId, MatchSuggestionReason reason)
    {
        var original = new RemoteSearchResult
        {
            Name = "Los simuladores",
            ProductionYear = 2002,
            OriginCountries = ["AR"],
            SeasonEpisodeCounts = new() { [1] = 13, [2] = 11 }
        };
        original.ProviderIds["Tmdb"] = "332";
        var remake = new RemoteSearchResult { Name = "The Simulators", ProductionYear = 2008, OriginCountries = ["MX"] };
        remake.ProviderIds["Tmdb"] = "62302";

        return new MatchSuggestionDto { ItemId = itemId, Reason = reason, Candidates = [original, remake], DateCreated = DateTime.UtcNow };
    }

    private static async Task<Movie> AddMovieAsync(IServiceProvider services, string name, CancellationToken cancellationToken)
    {
        var library = (LibraryManager)services.GetRequiredService<ILibraryManager>();
        var mediaPath = Path.Combine(services.GetRequiredService<IServerApplicationPaths>().ProgramDataPath, "match-suggestions-" + name);
        var moviePath = Path.Combine(mediaPath, "Frieren Movie " + name + ".mkv");
        Directory.CreateDirectory(mediaPath);
        await File.WriteAllBytesAsync(moviePath, [], cancellationToken);
        await library.AddVirtualFolder(
            "Match Suggestions " + name,
            CollectionTypeOptions.movies,
            new LibraryOptions { PathInfos = [new MediaPathInfo(mediaPath)] },
            refreshLibrary: false);
        await library.ValidateMediaLibraryInternal(new Progress<double>(), cancellationToken);
        return Assert.IsType<Movie>(library.FindByPath(moviePath, false));
    }
}
