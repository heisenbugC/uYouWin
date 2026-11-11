using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using uYouWin.Models;
using uYouWin.Services.YouTube;

namespace uYouWin.Services.Library
{
    internal sealed class RemotePlaylistSaveService
    {
        private readonly YouTubeApiServiceInterface _api;
        private readonly LibraryService _library;

        public RemotePlaylistSaveService(YouTubeApiServiceInterface api, LibraryService library)
        {
            _api = api ?? throw new ArgumentNullException(nameof(api));
            _library = library ?? throw new ArgumentNullException(nameof(library));
        }

        public async Task<bool> SaveAsync(RemotePlaylist playlist, CancellationToken cancellationToken)
        {
            if (playlist == null)
                throw new ArgumentNullException(nameof(playlist));
            if (string.IsNullOrWhiteSpace(playlist.Id))
                throw new ArgumentException("A remote playlist ID is required.", nameof(playlist));

            string localId = "youtube:playlist:" + playlist.Id;
            cancellationToken.ThrowIfCancellationRequested();
            List<Playlist> existing = await _library.GetPlaylistsAsync();
            cancellationToken.ThrowIfCancellationRequested();
            if (existing.Any(item => string.Equals(item.Id, localId, StringComparison.Ordinal)))
                return false;

            var videos = new List<Video>();
            var requestedTokens = new HashSet<string>(StringComparer.Ordinal);
            string pageToken = null;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (pageToken != null && !requestedTokens.Add(pageToken))
                    throw new InvalidOperationException("Playlist pages contain a repeated continuation token.");

                VideoSearchPage page = await _api.GetPlaylistVideosPageAsync(
                    playlist.Id, pageToken, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (page == null)
                    throw new InvalidOperationException("The playlist API returned a null page.");

                if (page.Videos != null)
                {
                    foreach (Video video in page.Videos)
                    {
                        if (video != null && !string.IsNullOrWhiteSpace(video.Id))
                            videos.Add(video);
                    }
                }

                pageToken = page.NextPageToken;
                if (string.IsNullOrEmpty(pageToken))
                    break;
            }

            var copy = new Playlist
            {
                Id = localId,
                Title = playlist.Title,
                Description = playlist.Description,
                ThumbnailUrl = playlist.ThumbnailUrl,
                Videos = videos,
                VideoIds = videos.Select(video => video.Id).ToList()
            };
            cancellationToken.ThrowIfCancellationRequested();
            return await _library.TryAddPlaylistAsync(copy, cancellationToken);
        }
    }
}
