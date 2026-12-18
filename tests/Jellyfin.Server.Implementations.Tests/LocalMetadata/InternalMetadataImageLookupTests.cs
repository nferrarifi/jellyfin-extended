using System.Collections.Generic;
using System.IO;
using System.Linq;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.LocalMetadata.Images;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.MediaInfo;
using Moq;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.LocalMetadata
{
    public class InternalMetadataImageLookupTests
    {
        private static readonly string _mediaFolder = Path.Combine(Path.GetTempPath(), "Media");
        private static readonly string _metadataFolder = Path.Combine(Path.GetTempPath(), "metadata", "library", "2c", "2cd8");

        public InternalMetadataImageLookupTests()
        {
            // A movie asks for its path's protocol to work out its file name
            if (BaseItem.MediaSourceManager is null)
            {
                var mediaSourceManager = new Mock<IMediaSourceManager>();
                mediaSourceManager.Setup(m => m.GetPathProtocol(It.IsAny<string>())).Returns(MediaProtocol.File);
                BaseItem.MediaSourceManager = mediaSourceManager.Object;
            }
        }

        [Fact]
        public void GetItemFolderImages_MovieInMixedFolder_FindsPlainNames()
        {
            var movie = new Movie { Path = Path.Combine(_mediaFolder, "No Other Choice 2025 1080p.mkv"), IsInMixedFolder = true };
            var provider = new LocalImageProvider(GetFileSystem(_metadataFolder, "poster.jpg", "backdrop.jpg", "logo.png").Object);

            var images = provider.GetItemFolderImages(movie, _metadataFolder).ToList();

            Assert.Contains(images, i => i.Type == ImageType.Primary && i.FileInfo.FullName.EndsWith("poster.jpg", System.StringComparison.Ordinal));
            Assert.Contains(images, i => i.Type == ImageType.Backdrop);
            Assert.Contains(images, i => i.Type == ImageType.Logo);
        }

        [Fact]
        public void GetImages_MovieInMixedFolder_StillIgnoresOtherMoviesPlainImages()
        {
            // Next to the media, a mixed folder's poster.jpg belongs to no movie in particular
            var movie = new Movie { Path = Path.Combine(_mediaFolder, "No Other Choice 2025 1080p.mkv"), IsInMixedFolder = true };
            var provider = new LocalImageProvider(GetFileSystem(_mediaFolder, "poster.jpg", "Other Movie-poster.jpg").Object);

            var images = provider.GetImages(movie, _mediaFolder, Mock.Of<MediaBrowser.Controller.Providers.IDirectoryService>()).ToList();

            Assert.DoesNotContain(images, i => i.Type == ImageType.Primary);
        }

        [Fact]
        public void GetImages_MovieInMixedFolder_FindsItsOwnPoster()
        {
            var movie = new Movie { Path = Path.Combine(_mediaFolder, "No Other Choice 2025 1080p.mkv"), IsInMixedFolder = true };
            var provider = new LocalImageProvider(GetFileSystem(_mediaFolder, "No Other Choice 2025 1080p-poster.jpg").Object);

            var images = provider.GetImages(movie, _mediaFolder, Mock.Of<MediaBrowser.Controller.Providers.IDirectoryService>()).ToList();

            Assert.Single(images, i => i.Type == ImageType.Primary);
        }

        private static Mock<IFileSystem> GetFileSystem(string folder, params string[] names)
        {
            var files = names.Select(name => new FileSystemMetadata
            {
                FullName = Path.Combine(folder, name),
                Name = name,
                Extension = Path.GetExtension(name),
                Length = 1,
                Exists = true
            }).ToList();

            var fileSystem = new Mock<IFileSystem>();
            fileSystem.Setup(fs => fs.GetFiles(folder, It.IsAny<IReadOnlyList<string>>(), It.IsAny<bool>(), It.IsAny<bool>()))
                .Returns(files);
            return fileSystem;
        }
    }
}
