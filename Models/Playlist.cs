using System.Collections.Generic;

using System.ComponentModel;

namespace uYouWin.Models
{
    public sealed class RemotePlaylist : INotifyPropertyChanged
    {
        private bool _isSaving;
        private bool _isSaved;
        public event PropertyChangedEventHandler PropertyChanged;
        public bool IsSaving
        {
            get => _isSaving;
            set
            {
                if (_isSaving == value) return;
                _isSaving = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSaving)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanSave)));
            }
        }
        public bool IsSaved
        {
            get => _isSaved;
            set
            {
                if (_isSaved == value) return;
                _isSaved = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSaved)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanSave)));
            }
        }
        public bool CanSave => !IsSaving && !IsSaved;
        public string Id { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string ThumbnailUrl { get; set; }
        public string ChannelId { get; set; }
        public string ChannelTitle { get; set; }
        public long? ItemCount { get; set; }
    }

    public sealed class PlaylistSearchPage
    {
        public List<RemotePlaylist> Playlists { get; set; } = new List<RemotePlaylist>();
        public string NextPageToken { get; set; }
    }

    public class Playlist
    {
        public string Id { get; set; }

        public string Title { get; set; }

        public string Description { get; set; }

        public string ThumbnailUrl { get; set; }

        public List<string> VideoIds { get; set; }

        public List<Video> Videos { get; set; }

        public Playlist()
        {
            VideoIds = new List<string>();
            Videos = new List<Video>();
        }
    }
}
