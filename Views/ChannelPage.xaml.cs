using uYouWin.Services.Localization;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Data;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using uYouWin.Models;
using uYouWin.Services.YouTube;
using uYouWin.Services.Library;

namespace uYouWin.Views
{
    public partial class ChannelPage : Page
    {
        private readonly string _channelId;
        private Channel _channel;
        private bool _subscribed;
        private bool _subscriptionBusy;
        private CancellationTokenSource _load;
        private readonly System.Collections.ObjectModel.ObservableCollection<Video> _videos =
            new System.Collections.ObjectModel.ObservableCollection<Video>();
        private string _nextPageToken;
        private bool _uploadsLoading;
        private readonly HashSet<string> _uploadIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _completedUploadTokens = new HashSet<string>(StringComparer.Ordinal);
        private readonly System.Collections.ObjectModel.ObservableCollection<RemotePlaylist> _playlists =
            new System.Collections.ObjectModel.ObservableCollection<RemotePlaylist>();
        private readonly HashSet<string> _playlistIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _completedPlaylistTokens = new HashSet<string>(StringComparer.Ordinal);
        private string _nextPlaylistToken;
        private bool _playlistsInitialSuccess;
        private bool _playlistsLoading;
        private readonly YouTubeChannelPostsService _postsService = new YouTubeChannelPostsService();
        private readonly System.Collections.ObjectModel.ObservableCollection<ChannelPost> _posts =
            new System.Collections.ObjectModel.ObservableCollection<ChannelPost>();
        private readonly HashSet<string> _postIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _completedPostTokens = new HashSet<string>(StringComparer.Ordinal);
        private string _nextPostToken;
        private bool _postsInitialSuccess;
        private bool _postsLoading;
        private readonly ListCollectionView _allUploadsView;
        private readonly ListCollectionView _videosView;
        private readonly ListCollectionView _shortsView;

        public ChannelPage(string channelId)
        {
            InitializeComponent();
            _channelId = channelId;
            _allUploadsView = new ListCollectionView(_videos);
            _videosView = new ListCollectionView(_videos) { Filter = item => ((Video)item).IsShort == false };
            _shortsView = new ListCollectionView(_videos) { Filter = item => ((Video)item).IsShort == true };
            VideosList.ItemsSource = _allUploadsView;
            PlaylistsList.ItemsSource = _playlists;
            PostsList.ItemsSource = _posts;
            Loaded += LoadChannel;
            Unloaded += (s, e) => { var load = _load; _load = null; load?.Cancel(); load?.Dispose(); };
        }

        private async void LoadChannel(object sender, RoutedEventArgs e)
        {
            _load?.Cancel();
            _load?.Dispose();
            _load = new CancellationTokenSource();
            var load = _load;
            var token = load.Token;
            _playlists.Clear();
            _playlistIds.Clear();
            _completedPlaylistTokens.Clear();
            _nextPlaylistToken = null;
            _playlistsInitialSuccess = false;
            _playlistsLoading = false;
            LocalizationService.Instance.SetText(PlaylistsStatusText, TextBlock.TextProperty, "");
            PlaylistsLoadMoreButton.Visibility = Visibility.Collapsed;
            _posts.Clear();
            _postIds.Clear();
            _completedPostTokens.Clear();
            _nextPostToken = null;
            _postsInitialSuccess = false;
            _postsLoading = false;
            LocalizationService.Instance.SetText(PostsStatusText, TextBlock.TextProperty, "");
            PostsLoadMoreButton.Visibility = Visibility.Collapsed;
            PostsRefreshButton.IsEnabled = true;
            if (ChannelTabs.SelectedItem == PlaylistsTab) _ = LoadPlaylistsPageAsync(load);
            if (ChannelTabs.SelectedItem == PostsTab) _ = LoadPostsPageAsync(load, false);
            SubscribeButton.IsEnabled = false;
            LoadMoreButton.IsEnabled = false;
            _nextPageToken = null;
            _uploadsLoading = true;
            _completedUploadTokens.Clear();
            _uploadIds.Clear();
            _videos.Clear();
            LocalizationService.Instance.SetText(UploadsStatusText, TextBlock.TextProperty, "Loading uploads…");
            LocalizationService.Instance.SetText(StatusText, TextBlock.TextProperty, "Loading channel…");
            try
            {
                var channel = await App.YouTubeApiService.GetChannelAsync(_channelId, token);
                token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(_load, load)) return;
                _channel = channel;
                if (_channel == null)
                {
                    LocalizationService.Instance.SetText(StatusText, TextBlock.TextProperty, "Channel unavailable.");
                    LocalizationService.Instance.SetText(UploadsStatusText, TextBlock.TextProperty, "");
                    return;
                }
                ChannelName.Text = _channel.Name;
                Title = _channel.Name;
                ChannelHandle.Text = _channel.CustomUrl ?? "";
                ChannelAvatar.Source = CreateImage(_channel.ThumbnailUrl, 128);
                ChannelBanner.Source = CreateImage(_channel.BannerUrl, 1200);
                ChannelBanner.Visibility = ChannelBanner.Source == null ? Visibility.Collapsed : Visibility.Visible;
                if (string.IsNullOrWhiteSpace(_channel.Description))
                    LocalizationService.Instance.SetText(DescriptionText, TextBlock.TextProperty, "No description provided.");
                else DescriptionText.Text = _channel.Description;
                LocalizationService.Instance.SetText(StatisticsText, TextBlock.TextProperty,
                    _channel.HiddenSubscriberCount ? "Subscribers hidden · {1} public videos" : "{0} subscribers · {1} public videos",
                    _channel.SubscriberCount?.ToString("N0") ?? "—", _channel.VideoCount?.ToString("N0") ?? "—");
                LocalizationService.Instance.SetText(ChannelDetails, TextBlock.TextProperty,
                    "Created: {0}\nCountry: {1}\nTotal public views: {2}\nChannel ID: {3}",
                    _channel.PublishedAt?.ToString("d") ?? "—", _channel.Country ?? "—",
                    _channel.ViewCount?.ToString("N0") ?? "—", _channel.ChannelId);
                ChannelUrl.Text = _channel.WebUrl;
                var subscribed = (await App.LibraryService.GetSubscriptionsAsync()).Any(s => s.ChannelId == _channelId);
                token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(_load, load)) return;
                _subscribed = subscribed;
                LocalizationService.Instance.SetText(SubscribeButton, ContentControl.ContentProperty, _subscribed ? "Unsubscribe" : "Subscribe");
                SubscribeButton.IsEnabled = !_subscriptionBusy;
                var page = await App.YouTubeApiService.GetChannelVideosPageAsync(_channelId, null, token);
                token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(_load, load)) return;
                AddUploads(page.Videos);
                _nextPageToken = page.NextPageToken;
                LoadMoreButton.IsEnabled = !string.IsNullOrEmpty(_nextPageToken);
                LocalizationService.Instance.SetText(StatusText, TextBlock.TextProperty, _videos.Count == 0 ? "No public uploads available." : "");
                UpdateUploadsStatus();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (ReferenceEquals(_load, load) && !token.IsCancellationRequested)
                {
                    StatusText.Text = ex.Message;
                    LocalizationService.Instance.SetText(UploadsStatusText, TextBlock.TextProperty, "");
                }
            }
            finally
            {
                if (ReferenceEquals(_load, load) && !token.IsCancellationRequested)
                {
                    _uploadsLoading = false;
                    LoadMoreButton.IsEnabled = !string.IsNullOrEmpty(_nextPageToken);
                }
            }
        }

        private async void LoadMore_Click(object sender, RoutedEventArgs e)
        {
            if (_uploadsLoading || string.IsNullOrEmpty(_nextPageToken) || _load == null || _load.IsCancellationRequested) return;
            _uploadsLoading = true;
            LoadMoreButton.IsEnabled = false;
            var load = _load;
            var token = load.Token;
            try
            {
                string requested = _nextPageToken;
                var page = await App.YouTubeApiService.GetChannelVideosPageAsync(_channelId, requested, token);
                token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(_load, load)) return;
                AddUploads(page.Videos);
                _completedUploadTokens.Add(requested);
                _nextPageToken = string.IsNullOrEmpty(page.NextPageToken) || page.NextPageToken == requested ||
                    _completedUploadTokens.Contains(page.NextPageToken) ? null : page.NextPageToken;
                LocalizationService.Instance.SetText(StatusText, TextBlock.TextProperty, "");
                UpdateUploadsStatus();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (ReferenceEquals(_load, load) && !token.IsCancellationRequested) StatusText.Text = ex.Message; }
            finally
            {
                if (ReferenceEquals(_load, load) && !token.IsCancellationRequested)
                {
                    _uploadsLoading = false;
                    LoadMoreButton.IsEnabled = !string.IsNullOrEmpty(_nextPageToken);
                }
            }
        }

        private void AddUploads(IEnumerable<Video> videos)
        {
            foreach (var video in videos)
                if (video != null && !string.IsNullOrWhiteSpace(video.Id) && _uploadIds.Add(video.Id))
                    _videos.Add(video);
        }

        private void UploadFilters_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (e.Source != UploadFilters || VideosList == null || _allUploadsView == null) return;
            VideosList.ItemsSource = UploadFilters.SelectedIndex == 1 ? _videosView :
                UploadFilters.SelectedIndex == 2 ? _shortsView : _allUploadsView;
            UpdateUploadsStatus();
        }

        private void UpdateUploadsStatus()
        {
            if (UploadFilters.SelectedIndex == 1 && _videosView.IsEmpty)
                LocalizationService.Instance.SetText(UploadsStatusText, TextBlock.TextProperty, "No videos among the uploads loaded so far.");
            else if (UploadFilters.SelectedIndex == 2 && _shortsView.IsEmpty)
                LocalizationService.Instance.SetText(UploadsStatusText, TextBlock.TextProperty, "No shorts among the uploads loaded so far.");
            else
                LocalizationService.Instance.SetText(UploadsStatusText, TextBlock.TextProperty, "");
        }

        private async void ChannelTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (e.Source == ChannelTabs && ChannelTabs.SelectedItem == PlaylistsTab &&
                _load != null && !_playlistsInitialSuccess && !_playlistsLoading)
                await LoadPlaylistsPageAsync(_load);
            else if (e.Source == ChannelTabs && ChannelTabs.SelectedItem == PostsTab &&
                _load != null && !_postsInitialSuccess && !_postsLoading)
                await LoadPostsPageAsync(_load, false);
        }

        private async Task LoadPlaylistsPageAsync(CancellationTokenSource load)
        {
            if (load == null || _playlistsLoading ||
                (_playlistsInitialSuccess && string.IsNullOrEmpty(_nextPlaylistToken))) return;
            var token = load.Token;
            var requested = _playlistsInitialSuccess ? _nextPlaylistToken : null;
            _playlistsLoading = true;
            PlaylistsLoadMoreButton.Visibility = Visibility.Visible;
            PlaylistsLoadMoreButton.IsEnabled = false;
            LocalizationService.Instance.SetText(PlaylistsStatusText, TextBlock.TextProperty, "Loading playlists…");
            try
            {
                var page = await App.YouTubeApiService.GetChannelPlaylistsPageAsync(_channelId, requested, token);
                token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(_load, load)) return;
                foreach (var playlist in page.Playlists)
                    if (playlist != null && !string.IsNullOrWhiteSpace(playlist.Id) && _playlistIds.Add(playlist.Id))
                        _playlists.Add(playlist);
                if (!string.IsNullOrEmpty(requested)) _completedPlaylistTokens.Add(requested);
                var next = page.NextPageToken;
                _nextPlaylistToken = string.IsNullOrEmpty(next) || next == requested || _completedPlaylistTokens.Contains(next)
                    ? null : next;
                _playlistsInitialSuccess = true;
                LocalizationService.Instance.SetText(PlaylistsStatusText, TextBlock.TextProperty, _playlists.Count == 0 ? "No public playlists available." : "");
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (ReferenceEquals(_load, load) && !token.IsCancellationRequested)
                    LocalizationService.Instance.SetText(PlaylistsStatusText, TextBlock.TextProperty, "Could not load playlists: {0}", ex.Message);
            }
            finally
            {
                if (ReferenceEquals(_load, load) && !token.IsCancellationRequested)
                {
                    _playlistsLoading = false;
                    LocalizationService.Instance.SetText(PlaylistsLoadMoreButton, ContentControl.ContentProperty, _playlistsInitialSuccess ? "Load more playlists" : "Retry");
                    PlaylistsLoadMoreButton.Visibility = !_playlistsInitialSuccess || !string.IsNullOrEmpty(_nextPlaylistToken)
                        ? Visibility.Visible : Visibility.Collapsed;
                    PlaylistsLoadMoreButton.IsEnabled = true;
                }
            }
        }

        private async void PlaylistsLoadMore_Click(object sender, RoutedEventArgs e)
        {
            await LoadPlaylistsPageAsync(_load);
        }

        private void PlaylistsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.Handled || IsPlaylistActionSource(e.OriginalSource as DependencyObject)) return;
            OpenSelectedPlaylist();
        }

        private void PlaylistsList_KeyDown(object sender, KeyEventArgs e)
        {
            if (!e.Handled && e.Key == Key.Enter && !IsPlaylistActionSource(e.OriginalSource as DependencyObject))
            {
                OpenSelectedPlaylist();
                e.Handled = true;
            }
        }

        private async void SavePlaylist_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            var playlist = (sender as FrameworkElement)?.DataContext as RemotePlaylist;
            var load = _load;
            await SavePlaylistAsync(playlist, load);
        }

        private async Task SavePlaylistAsync(RemotePlaylist playlist, CancellationTokenSource load)
        {
            if (playlist == null || load == null || !ReferenceEquals(_load, load) ||
                load.IsCancellationRequested || !playlist.CanSave) return;
            var token = load.Token;
            playlist.IsSaving = true;
            try
            {
                await new RemotePlaylistSaveService(App.YouTubeApiService, App.LibraryService).SaveAsync(playlist, token);
                if (!ReferenceEquals(_load, load) || token.IsCancellationRequested) return;
                playlist.IsSaved = true;
                LocalizationService.Instance.SetText(PlaylistsStatusText, TextBlock.TextProperty, "Added to my playlists");
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (ReferenceEquals(_load, load) && !token.IsCancellationRequested)
                    LocalizationService.Instance.SetText(PlaylistsStatusText, TextBlock.TextProperty, "Could not add playlist: {0}", ex.Message);
            }
            finally { playlist.IsSaving = false; }
        }

        private static bool IsPlaylistActionSource(DependencyObject source)
        {
            while (source != null)
            {
                if (source is System.Windows.Controls.Primitives.ButtonBase) return true;
                if (source is System.Windows.Media.Visual || source is System.Windows.Media.Media3D.Visual3D)
                    source = System.Windows.Media.VisualTreeHelper.GetParent(source) ?? LogicalTreeHelper.GetParent(source);
                else if (source is FrameworkContentElement content)
                    source = content.Parent;
                else if (source is ContentElement element)
                    source = ContentOperations.GetParent(element) ?? LogicalTreeHelper.GetParent(source);
                else
                    source = LogicalTreeHelper.GetParent(source);
            }
            return false;
        }

        private void OpenSelectedPlaylist()
        {
            if (PlaylistsList.SelectedItem is RemotePlaylist playlist)
                NavigationService?.Navigate(new RemotePlaylistPage(playlist));
        }
        private async Task LoadPostsPageAsync(CancellationTokenSource load, bool refresh)
        {
            if (load == null || _postsLoading ||
                (!refresh && _postsInitialSuccess && string.IsNullOrEmpty(_nextPostToken))) return;
            var token = load.Token;
            var requested = refresh || !_postsInitialSuccess ? null : _nextPostToken;
            _postsLoading = true;
            PostsRefreshButton.IsEnabled = false;
            PostsLoadMoreButton.Visibility = Visibility.Visible;
            PostsLoadMoreButton.IsEnabled = false;
            LocalizationService.Instance.SetText(PostsStatusText, TextBlock.TextProperty, "Loading posts…");
            try
            {
                var page = await _postsService.GetPostsPageAsync(_channelId, requested, token);
                token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(_load, load)) return;
                if (refresh)
                {
                    _posts.Clear();
                    _postIds.Clear();
                    _completedPostTokens.Clear();
                }
                foreach (var post in page.Posts)
                    if (post != null && !string.IsNullOrWhiteSpace(post.Id) && _postIds.Add(post.Id))
                        _posts.Add(post);
                if (!string.IsNullOrEmpty(requested)) _completedPostTokens.Add(requested);
                var next = page.NextPageToken;
                _nextPostToken = string.IsNullOrEmpty(next) || next == requested || _completedPostTokens.Contains(next)
                    ? null : next;
                _postsInitialSuccess = true;
                LocalizationService.Instance.SetText(PostsStatusText, TextBlock.TextProperty, _posts.Count == 0 ? "No public posts available." : "");
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (ReferenceEquals(_load, load) && !token.IsCancellationRequested)
                    LocalizationService.Instance.SetText(PostsStatusText, TextBlock.TextProperty, "Could not load posts: {0} You can open the feed on YouTube.", ex.Message);
            }
            finally
            {
                if (ReferenceEquals(_load, load) && !token.IsCancellationRequested)
                {
                    _postsLoading = false;
                    PostsRefreshButton.IsEnabled = true;
                    LocalizationService.Instance.SetText(PostsLoadMoreButton, ContentControl.ContentProperty, _postsInitialSuccess ? "Load more posts" : "Retry");
                    PostsLoadMoreButton.Visibility = !_postsInitialSuccess || !string.IsNullOrEmpty(_nextPostToken)
                        ? Visibility.Visible : Visibility.Collapsed;
                    PostsLoadMoreButton.IsEnabled = true;
                }
            }
        }

        private async void PostsLoadMore_Click(object sender, RoutedEventArgs e)
        {
            await LoadPostsPageAsync(_load, false);
        }

        private async void PostsRefresh_Click(object sender, RoutedEventArgs e)
        {
            await LoadPostsPageAsync(_load, true);
        }

        private void OpenChannelPosts_Click(object sender, RoutedEventArgs e)
        {
            OpenPostsUrl("https://www.youtube.com/channel/" + Uri.EscapeDataString(_channelId ?? "") + "/posts");
        }

        private void OpenPost_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is ChannelPost post && !string.IsNullOrEmpty(post.Id))
                OpenPostsUrl("https://www.youtube.com/post/" + Uri.EscapeDataString(post.Id));
        }

        private void OpenPostsUrl(string url)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { LocalizationService.Instance.SetText(PostsStatusText, TextBlock.TextProperty, "Could not open YouTube: {0}", ex.Message); }
        }

        private async void Subscribe_Click(object sender, RoutedEventArgs e)
        {
            if (_channel == null || _subscriptionBusy || _load == null) return;
            _subscriptionBusy = true;
            SubscribeButton.IsEnabled = false;
            var load = _load;
            var token = load.Token;
            try
            {
                if (_subscribed)
                    await App.LibraryService.RemoveSubscriptionAsync(_channelId);
                else
                    await App.LibraryService.AddSubscriptionAsync(new Subscription
                    {
                        ChannelId = _channelId,
                        ChannelName = _channel.Name,
                        ChannelUrl = _channel.WebUrl,
                        ThumbnailUrl = _channel.ThumbnailUrl
                    });
                if (!ReferenceEquals(_load, load) || token.IsCancellationRequested) return;
                _subscribed = !_subscribed;
                LocalizationService.Instance.SetText(SubscribeButton, ContentControl.ContentProperty, _subscribed ? "Unsubscribe" : "Subscribe");
            }
            catch (Exception ex) { if (!token.IsCancellationRequested) StatusText.Text = ex.Message; }
            finally { _subscriptionBusy = false; if (_load != null && !_load.IsCancellationRequested) SubscribeButton.IsEnabled = _channel != null; }
        }

        private static System.Windows.Media.Imaging.BitmapImage CreateImage(string url, int width)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri)) return null;
            var image = new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();
            image.UriSource = uri;
            image.DecodePixelWidth = width;
            image.EndInit();
            return image;
        }

        private void VideosList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            DependencyObject source = e.OriginalSource as DependencyObject;
            while (source != null)
            {
                if (source is System.Windows.Controls.Primitives.ButtonBase) return;
                if (source is System.Windows.Media.Visual || source is System.Windows.Media.Media3D.Visual3D)
                    source = System.Windows.Media.VisualTreeHelper.GetParent(source);
                else if (source is FrameworkContentElement content)
                    source = content.Parent;
                else
                    source = LogicalTreeHelper.GetParent(source);
            }
            if (VideosList.SelectedItem is Video video)
                NavigationService?.Navigate(new VideoPage(video));
        }
    }
}
