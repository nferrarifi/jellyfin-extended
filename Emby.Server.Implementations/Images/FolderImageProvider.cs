#pragma warning disable CS1591

using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Drawing;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;

namespace Emby.Server.Implementations.Images
{
    public class FolderImageProvider : BaseFolderImageProvider<Folder>
    {
        public FolderImageProvider(IFileSystem fileSystem, IProviderManager providerManager, IApplicationPaths applicationPaths, IImageProcessor imageProcessor, ILibraryManager libraryManager)
            : base(fileSystem, providerManager, applicationPaths, imageProcessor, libraryManager)
        {
        }

        public override async Task<ItemUpdateType> FetchAsync(Folder item, MetadataRefreshOptions options, CancellationToken cancellationToken)
        {
            var result = await base.FetchAsync(item, options, cancellationToken).ConfigureAwait(false);
            if (item.GetType() == typeof(Folder) && result.HasFlag(ItemUpdateType.ImageUpdate))
            {
                item.GeneratedPrimaryImageDateModified = item.GetImageInfo(ImageType.Primary, 0)?.DateModified;
            }

            return result;
        }

        protected override bool Supports(BaseItem item)
        {
            if (item is PhotoAlbum || item is MusicAlbum)
            {
                return false;
            }

            if (item is Folder folder && (folder.IsTopParent
                || (folder.GetType() == typeof(Folder)
                    && folder.GetImageInfo(ImageType.Primary, 0) is { } primary
                    && folder.GeneratedPrimaryImageDateModified != primary.DateModified)))
            {
                return false;
            }

            return true;
        }
    }
}
