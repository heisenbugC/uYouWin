using uYouWin.Services.Localization;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using uYouWin.Models;

namespace uYouWin.Views
{
    public partial class RemotePlaylistPage : Page
    {
        private readonly RemotePlaylist _playlist;
        private readonly ObservableCollection<Video> _videos = new ObservableCollection<Video>();
        private readonly HashSet<string> _completedTokens = new HashSet<string>(StringComparer.Ordinal);
        private CancellationTokenSource _load;
        private string _nextPageToken;
        private bool _initialSuccess;
        private bool _loading;

        public RemotePlaylistPage(RemotePlaylist playlist)
        {
            _playlist = playlist ?? throw new ArgumentNullException(nameof(playlist));
            InitializeComponent();
            if (playlist.Title == null)
            {
                LocalizationService.Instance.SetText(this, Page.TitleProperty, "Playlist");
                LocalizationService.Instance.SetText(PlaylistTitle, TextBlock.TextProperty, "Playlist");
            }
            else
            {
                Title = playlist.Title;
                PlaylistTitle.Text = playlist.Title;
            }
            PlaylistDescription.Text = playlist.Description ?? "";
            VideosList.ItemsSource = _videos;
            Loaded += Page_Loaded;
            Unloaded += Page_Unloaded;
        }

        private async void Page_Loaded(object sender, RoutedEventArgs e)
        {
            var previous = _load;
            _load = new CancellationTokenSource();
            previous?.Cancel();
            previous?.Dispose();
            _videos.Clear();
            _completedTokens.Clear();
            _nextPageToken = null;
            _initialSuccess = false;
            _loading = false;
            await LoadPageAsync(_load);
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            var load = _load;
            _load = null;
            load?.Cancel();
            load?.Dispose();
        }

        private async Task LoadPageAsync(CancellationTokenSource load)
        {
            if (load == null || _loading || (_initialSuccess && string.IsNullOrEmpty(_nextPageToken))) return;
            var token = load.Token;
            var requestedToken = _initialSuccess ? _nextPageToken : null;
            _loading = true;
            LoadMoreButton.IsEnabled = false;
            LoadMoreButton.Visibility = Visibility.Visible;
            LocalizationService.Instance.SetText(StatusText, TextBlock.TextProperty, "Loading videos…");
            try
            {
                var page = await App.YouTubeApiService.GetPlaylistVideosPageAsync(_playlist.Id, requestedToken, token);
                token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(_load, load)) return;
                foreach (var video in page.Videos) _videos.Add(video);
                if (!string.IsNullOrEmpty(requestedToken)) _completedTokens.Add(requestedToken);
                var next = page.NextPageToken;
                _nextPageToken = string.IsNullOrEmpty(next) || next == requestedToken || _completedTokens.Contains(next)
                    ? null : next;
                _initialSuccess = true;
                LocalizationService.Instance.SetText(StatusText, TextBlock.TextProperty, _videos.Count == 0 ? "No public videos available in this playlist." : "");
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (ReferenceEquals(_load, load) && !token.IsCancellationRequested)
                    LocalizationService.Instance.SetText(StatusText, TextBlock.TextProperty, "Could not load videos: {0}", ex.Message);
            }
            finally
            {
                if (ReferenceEquals(_load, load) && !token.IsCancellationRequested)
                {
                    _loading = false;
                    LocalizationService.Instance.SetText(LoadMoreButton, ContentControl.ContentProperty, _initialSuccess ? "Load more videos" : "Retry");
                    LoadMoreButton.Visibility = !_initialSuccess || !string.IsNullOrEmpty(_nextPageToken)
                        ? Visibility.Visible : Visibility.Collapsed;
                    LoadMoreButton.IsEnabled = true;
                }
            }
        }

        private async void LoadMore_Click(object sender, RoutedEventArgs e)
        {
            await LoadPageAsync(_load);
        }

        private void VideosList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            PlaySelectedVideo();
        }

        private void VideosList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                PlaySelectedVideo();
                e.Handled = true;
            }
        }

        private void PlaySelectedVideo()
        {
            if (VideosList.SelectedItem is Video video)
                NavigationService?.Navigate(new VideoPage(video, _videos.ToList()));
        }
    }
}
