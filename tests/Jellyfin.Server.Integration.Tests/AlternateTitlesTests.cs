using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Emby.Server.Implementations.Library;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Jellyfin.Server.Integration.Tests;

public sealed class AlternateTitlesTests : IClassFixture<JellyfinApplicationFactory>
{
    private readonly JellyfinApplicationFactory _factory;

    public AlternateTitlesTests(JellyfinApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AlternateTitles_AreSavedLoadedAndAddedToItems()
    {
        using var client = _factory.CreateClient();
        await AuthHelper.CompleteStartupAsync(client);
        var cancellationToken = TestContext.Current.CancellationToken;
        var services = _factory.Services;
        var library = (LibraryManager)services.GetRequiredService<ILibraryManager>();
        var items = services.GetRequiredService<IItemRepository>();
        var titles = services.GetRequiredService<IAlternateTitleRepository>();
        var dtoService = services.GetRequiredService<IDtoService>();

        var mediaPath = Path.Combine(services.GetRequiredService<IServerApplicationPaths>().ProgramDataPath, "alternate-titles");
        var moviePath = Path.Combine(mediaPath, "Frieren Movie.mkv");
        Directory.CreateDirectory(mediaPath);
        await File.WriteAllBytesAsync(moviePath, [], cancellationToken);
        await library.AddVirtualFolder(
            "Alternate Titles",
            CollectionTypeOptions.movies,
            new LibraryOptions { PathInfos = [new MediaPathInfo(mediaPath)] },
            refreshLibrary: false);
        await library.ValidateMediaLibraryInternal(new Progress<double>(), cancellationToken);
        var movie = Assert.IsType<Movie>(library.FindByPath(moviePath, false));

        // Saving the item with titles stores them
        movie.AlternateTitles =
        [
            new AlternateTitle { Title = "Sousou no Frieren", CountryCode = "JP", Type = "Romaji" },
            new AlternateTitle { Title = "Frieren: Beyond Journey's End", CountryCode = "US" }
        ];
        await movie.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken);

        Assert.Equal(
            ["Sousou no Frieren", "Frieren: Beyond Journey's End"],
            titles.GetAlternateTitles(movie.Id).Select(t => t.Title).Order().Reverse());
        var loaded = items.RetrieveItem(movie.Id);
        var romaji = Assert.Single(loaded.AlternateTitles, t => t.Type == "Romaji");
        Assert.Equal("Sousou no Frieren", romaji.Title);
        Assert.Equal("JP", romaji.CountryCode);

        // An item loaded without its titles gets them when it is returned to a client
        var listed = items.GetItemList(new InternalItemsQuery { ItemIds = [movie.Id] }).Single();
        listed.AlternateTitles = null!;
        var dto = dtoService.GetBaseItemDto(listed, new DtoOptions());
        Assert.Equal(2, dto.AlternateTitles.Count);

        // Saving an item that was loaded without its titles keeps the stored ones
        movie.AlternateTitles = null!;
        await movie.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken);
        Assert.Equal(2, titles.GetAlternateTitles(movie.Id).Count);

        // An empty list clears them, and the item is then returned without titles
        movie.AlternateTitles = [];
        await movie.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken);
        Assert.Empty(titles.GetAlternateTitles(movie.Id));
        Assert.Null(dtoService.GetBaseItemDto(movie, new DtoOptions()).AlternateTitles);

        // The repository can also change them directly
        titles.SaveAlternateTitles(movie.Id, [new AlternateTitle { Title = "Frieren" }, new AlternateTitle { Title = "Frieren" }]);
        Assert.Single(titles.GetAlternateTitles(movie.Id));
        titles.DeleteAlternateTitles(movie.Id);
        Assert.Empty(titles.GetAlternateTitles(movie.Id));
    }
}
