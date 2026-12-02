using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Emby.Server.Implementations.Images;
using Emby.Server.Implementations.Library;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Collections;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.IO;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Jellyfin.Server.Integration.Tests;

public sealed class CollectionFolderMetadataTests : IClassFixture<JellyfinApplicationFactory>
{
    private static readonly byte[] _testImage = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");

    private readonly JellyfinApplicationFactory _factory;

    public CollectionFolderMetadataTests(JellyfinApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ScanMovieFolders_FillsMissingCollectionPresentation()
    {
        const string CollectionName = "Example Collection";
        using var client = _factory.CreateClient();
        await AuthHelper.CompleteStartupAsync(client);
        var cancellationToken = TestContext.Current.CancellationToken;
        var services = _factory.Services;
        var providers = services.GetRequiredService<IProviderManager>();
        var appHost = services.GetRequiredService<IServerApplicationHost>();
        var folderImageProvider = appHost.GetExports<IMetadataProvider>().OfType<FolderImageProvider>().Single();
        providers.AddParts([], appHost.GetExports<IMetadataService>(), [folderImageProvider], [], [], []);
        var library = (LibraryManager)services.GetRequiredService<ILibraryManager>();
        var collections = services.GetRequiredService<ICollectionManager>();
        var mediaPath = Path.Combine(services.GetRequiredService<IServerApplicationPaths>().ProgramDataPath, "movie-folders");
        var matchingPath = Path.Combine(mediaPath, "Movie Pack Release");
        var curatedPath = Path.Combine(mediaPath, "Another Movie Pack");
        var mixedPath = Path.Combine(mediaPath, "Mixed Movies");
        await CreateMoviesAsync(matchingPath, cancellationToken);
        await CreateMoviesAsync(curatedPath, cancellationToken);
        await CreateMoviesAsync(mixedPath, cancellationToken);
        await CreateMoviesAsync(mediaPath, cancellationToken);

        var options = new LibraryOptions
        {
            AutomaticallyAddToCollection = true,
            PathInfos = [new MediaPathInfo(mediaPath)]
        };
        await library.AddVirtualFolder("Movies", CollectionTypeOptions.mixed, options, refreshLibrary: false);
        await library.ValidateMediaLibraryInternal(new Progress<double>(), cancellationToken);

        var source = await collections.CreateCollectionAsync(new CollectionCreationOptions { Name = CollectionName, IsLocked = true });
        source.SetProviderId(MetadataProvider.Tmdb, "12345");
        await AddImageAsync(providers, source, ImageType.Primary, _testImage, cancellationToken);
        await AddImageAsync(providers, source, ImageType.Backdrop, _testImage, cancellationToken);
        await AddImageAsync(providers, source, ImageType.Banner, _testImage, cancellationToken);
        await source.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken);
        _ = await collections.CreateCollectionAsync(new CollectionCreationOptions { Name = "Other Collection", IsLocked = true });

        foreach (var path in new[] { matchingPath, curatedPath, mixedPath, mediaPath })
        {
            var first = Assert.IsType<Movie>(library.FindByPath(Path.Combine(path, "Movie One.mkv"), false));
            var second = Assert.IsType<Movie>(library.FindByPath(Path.Combine(path, "Movie Two.mkv"), false));
            first.CollectionName = CollectionName;
            second.SetProviderId(MetadataProvider.TmdbCollection, "12345");
            await first.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken);
            await second.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken);
        }

        var conflictingMovie = Assert.IsType<Movie>(library.FindByPath(Path.Combine(mixedPath, "Movie Three.mkv"), false));
        conflictingMovie.CollectionName = "Other Collection";
        await conflictingMovie.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken);

        var fallbackImage = (byte[])_testImage.Clone();
        fallbackImage[13] = 128;
        var movieWithImage = Assert.IsType<Movie>(library.FindByPath(Path.Combine(matchingPath, "Movie One.mkv"), false));
        await AddImageAsync(providers, movieWithImage, ImageType.Primary, fallbackImage, cancellationToken);
        await movieWithImage.UpdateToRepositoryAsync(ItemUpdateType.ImageUpdate, cancellationToken);
        var pendingFolder = Assert.IsType<Folder>(library.FindByPath(matchingPath, true));
        Assert.False(pendingFolder.IsTopParent);
        Assert.False(pendingFolder.HasImage(ImageType.Primary));
        Assert.True(Assert.IsType<Movie>(library.FindByPath(movieWithImage.Path, false)).HasImage(ImageType.Primary));
        var result = await folderImageProvider.FetchAsync(
            pendingFolder, new MetadataRefreshOptions(new DirectoryService(services.GetRequiredService<IFileSystem>())), cancellationToken);
        Assert.True(result.HasFlag(ItemUpdateType.ImageUpdate));
        Assert.NotNull(pendingFolder.GeneratedPrimaryImageDateModified);
        await pendingFolder.UpdateToRepositoryAsync(result, cancellationToken);

        var curated = Assert.IsType<Folder>(library.FindByPath(curatedPath, true));
        curated.Name = "Curated Title";
        await AddImageAsync(providers, curated, ImageType.Primary, fallbackImage, cancellationToken);
        var curatedPoster = curated.GetImagePath(ImageType.Primary, 0);
        Assert.NotNull(curatedPoster);
        await curated.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken);

        await library.ValidateMediaLibraryInternal(new Progress<double>(), cancellationToken);

        var matching = Assert.IsType<Folder>(library.FindByPath(matchingPath, true));
        Assert.Equal(CollectionName, matching.Name);
        Assert.Null(matching.GeneratedPrimaryImageDateModified);
        foreach (var type in new[] { ImageType.Primary, ImageType.Backdrop, ImageType.Banner })
        {
            var imagePath = matching.GetImagePath(type, 0);
            Assert.NotNull(imagePath);
            Assert.StartsWith(matching.GetInternalMetadataPath(), imagePath, StringComparison.OrdinalIgnoreCase);
            Assert.NotEqual(source.GetImagePath(type, 0), imagePath);
            Assert.Equal(_testImage, await File.ReadAllBytesAsync(imagePath, cancellationToken));
        }

        Assert.IsType<Movie>(library.FindByPath(Path.Combine(matchingPath, "Movie Three.mkv"), false));
        var refreshedCurated = Assert.IsType<Folder>(library.FindByPath(curatedPath, true));
        Assert.Equal("Curated Title", refreshedCurated.Name);
        Assert.Equal(curatedPoster, refreshedCurated.GetImagePath(ImageType.Primary, 0));
        Assert.Equal(fallbackImage, await File.ReadAllBytesAsync(curatedPoster, cancellationToken));
        Assert.True(refreshedCurated.HasImage(ImageType.Backdrop));
        var mixed = Assert.IsType<Folder>(library.FindByPath(mixedPath, true));
        Assert.Equal("Mixed Movies", mixed.Name);
        Assert.False(mixed.HasImage(ImageType.Primary));
        Assert.Equal("movie-folders", Assert.IsType<Folder>(library.FindByPath(mediaPath, true)).Name);

        await library.ValidateMediaLibraryInternal(new Progress<double>(), cancellationToken);
        matching = Assert.IsType<Folder>(library.FindByPath(matchingPath, true));
        Assert.NotNull(matching.GetImagePath(ImageType.Primary, 0));
        Assert.Equal(_testImage, await File.ReadAllBytesAsync(matching.GetImagePath(ImageType.Primary, 0), cancellationToken));
        Assert.Single(matching.GetImages(ImageType.Backdrop));
    }

    private static async Task CreateMoviesAsync(string path, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(path);
        foreach (var file in new[] { "Movie One.mkv", "Movie Two.mkv", "Movie Three.mkv" })
        {
            await File.WriteAllBytesAsync(Path.Combine(path, file), [], cancellationToken);
        }
    }

    private static async Task AddImageAsync(IProviderManager providers, BaseItem item, ImageType type, byte[] image, CancellationToken cancellationToken)
    {
        var stream = new MemoryStream(image, writable: false);
        await using (stream.ConfigureAwait(false))
        {
            await providers.SaveImage(item, stream, "image/gif", type, 0, false, cancellationToken);
        }
    }
}
