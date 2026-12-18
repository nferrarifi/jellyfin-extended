using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.IO;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.Providers;
using MediaBrowser.Providers.Manager;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Providers.Tests.Manager
{
    public class MetadataServiceMatchSuggestionTests
    {
        [Theory]
        [InlineData(MatchSuggestionReason.Undecided, false)]
        [InlineData(MatchSuggestionReason.Tied, true)]
        public async Task Refresh_LookupByNameIsAmbiguous_MarksTheItem(MatchSuggestionReason reason, bool providerMatched)
        {
            var ambiguity = new MatchAmbiguity(reason, [new RemoteSearchResult { Name = "A" }, new RemoteSearchResult { Name = "B" }]);
            var (providerManager, item) = await Refresh(new MetadataResult<Movie>
            {
                HasMetadata = providerMatched,
                Item = providerMatched ? new Movie { Name = "A" } : null!,
                MatchAmbiguity = ambiguity
            });

            providerManager.Verify(m => m.RecordMatchAmbiguity(item.Id, ambiguity), Times.Once);
            providerManager.Verify(m => m.ClearUndecidedMatchSuggestion(It.IsAny<Guid>()), Times.Never);
        }

        [Fact]
        public async Task Refresh_LookupByNameFindsOneMatch_ClearsAnUndecidedMark()
        {
            var (providerManager, item) = await Refresh(new MetadataResult<Movie> { HasMetadata = true, Item = new Movie { Name = "A" } });

            providerManager.Verify(m => m.ClearUndecidedMatchSuggestion(item.Id), Times.Once);
            providerManager.Verify(m => m.RecordMatchAmbiguity(It.IsAny<Guid>(), It.IsAny<MatchAmbiguity>()), Times.Never);
        }

        [Fact]
        public async Task Refresh_LookupByNameFindsNothing_LeavesTheMarkAlone()
        {
            var (providerManager, _) = await Refresh(new MetadataResult<Movie>());

            providerManager.Verify(m => m.ClearUndecidedMatchSuggestion(It.IsAny<Guid>()), Times.Never);
            providerManager.Verify(m => m.RecordMatchAmbiguity(It.IsAny<Guid>(), It.IsAny<MatchAmbiguity>()), Times.Never);
        }

        [Fact]
        public async Task Refresh_ItemAlreadyHasAnId_IsNotMarked()
        {
            var (providerManager, _) = await Refresh(
                new MetadataResult<Movie> { HasMetadata = true, Item = new Movie { Name = "A" } },
                info => info.ProviderIds["Tmdb"] = "332");

            providerManager.Verify(m => m.ClearUndecidedMatchSuggestion(It.IsAny<Guid>()), Times.Never);
            providerManager.Verify(m => m.RecordMatchAmbiguity(It.IsAny<Guid>(), It.IsAny<MatchAmbiguity>()), Times.Never);
        }

        [Fact]
        public async Task Refresh_UserIdentifiesTheItem_IsNotMarked()
        {
            var ambiguity = new MatchAmbiguity(MatchSuggestionReason.Tied, [new RemoteSearchResult(), new RemoteSearchResult()]);
            var (providerManager, _) = await Refresh(
                new MetadataResult<Movie> { HasMetadata = true, Item = new Movie { Name = "A" }, MatchAmbiguity = ambiguity },
                searchResult: new RemoteSearchResult { Name = "A" });

            providerManager.Verify(m => m.RecordMatchAmbiguity(It.IsAny<Guid>(), It.IsAny<MatchAmbiguity>()), Times.Never);
            providerManager.Verify(m => m.ClearUndecidedMatchSuggestion(It.IsAny<Guid>()), Times.Never);
        }

        private static async Task<(Mock<IProviderManager> ProviderManager, Movie Item)> Refresh(
            MetadataResult<Movie> providerResult,
            Action<MovieInfo>? configureInfo = null,
            RemoteSearchResult? searchResult = null)
        {
            var item = new Movie { Id = Guid.NewGuid(), Name = "Los Simuladores" };
            var info = new MovieInfo { Name = item.Name };
            configureInfo?.Invoke(info);

            var provider = new Mock<IRemoteMetadataProvider<Movie, MovieInfo>>(MockBehavior.Loose);
            provider.Setup(p => p.Name).Returns("Provider");
            provider.Setup(p => p.GetMetadata(It.IsAny<MovieInfo>(), It.IsAny<CancellationToken>())).ReturnsAsync(providerResult);

            var providerManager = new Mock<IProviderManager>(MockBehavior.Loose);
            var service = new TestMetadataService(providerManager.Object);
            await service.RefreshWithProvidersInternal(
                new MetadataResult<Movie> { Item = item },
                info,
                new MetadataRefreshOptions(Mock.Of<IDirectoryService>())
                {
                    MetadataRefreshMode = MetadataRefreshMode.FullRefresh,
                    SearchResult = searchResult
                },
                [provider.Object]).ConfigureAwait(true);

            return (providerManager, item);
        }

        private sealed class TestMetadataService : MetadataService<Movie, MovieInfo>
        {
            public TestMetadataService(IProviderManager providerManager)
                : base(
                    Mock.Of<IServerConfigurationManager>(),
                    NullLogger<MetadataService<Movie, MovieInfo>>.Instance,
                    providerManager,
                    Mock.Of<IFileSystem>(),
                    Mock.Of<ILibraryManager>(),
                    Mock.Of<IExternalDataManager>(),
                    Mock.Of<IItemRepository>())
            {
            }

            public Task<RefreshResult> RefreshWithProvidersInternal(
                MetadataResult<Movie> metadata,
                MovieInfo id,
                MetadataRefreshOptions options,
                ICollection<IMetadataProvider> providers)
                => RefreshWithProviders(metadata, id, options, providers, ImageProvider, false, CancellationToken.None);
        }
    }
}
