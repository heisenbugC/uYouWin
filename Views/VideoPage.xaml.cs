using uYouWin.Services.Localization;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using uYouWin.Models;
using uYouWin.Services.Playback;
using uYouWin.ViewModels;

namespace uYouWin.Views
{
    /// <summary>
    /// VideoPage.xaml 的互動邏輯
    /// </summary>
    public partial class VideoPage : Page
    {
        private Video _video;
        private List<Video> _playlist;

        private readonly PlaybackViewModel _playbackViewModel;
        private readonly DispatcherTimer _progressTimer;
        private bool _isDraggingScrubBar;
        private bool _subtitlesEnabled;
        private bool _isPlaylistOpen;
        private FullScreenOverlayWindow _overlay;
        private CancellationTokenSource _detailsCancellation;
        private readonly ObservableCollection<VideoComment> _comments = new ObservableCollection<VideoComment>();
        private readonly HashSet<string> _commentIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _completedCommentPageTokens = new HashSet<string>(StringComparer.Ordinal);
        private string _commentsNextPageToken;
        private bool _commentsLoading;
        private bool _commentsHasMore;
        private bool _pageActive;
        private bool _hasLoaded;

        private static readonly BitmapImage PlayIconImage =
            new BitmapImage(new Uri("pack://application:,,,/Assets/icons/play.png"));

        private static readonly BitmapImage PauseIconImage =
            new BitmapImage(new Uri("pack://application:,,,/Assets/icons/pause.png"));

        public VideoPage()
        {
            InitializeComponent();
            CommentsList.ItemsSource = _comments;
            Loaded += VideoPage_Loaded;
            Unloaded += VideoPage_Unloaded;

            _playbackViewModel = App.PlaybackViewModel;

            _progressTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            _progressTimer.Tick += ProgressTimer_Tick;
        }

        public VideoPage(Video video) : this()
        {
            _video = video;
        }

        public VideoPage(Video video, List<Video> playlist) : this(video)
        {
            _playlist = playlist;
        }

        private async void VideoPage_Loaded(object sender, RoutedEventArgs e)
        {
            _pageActive = true;
            bool isReturn = _hasLoaded;
            _hasLoaded = true;
            if (isReturn && _playbackViewModel.CurrentVideo != null)
            {
                _video = _playbackViewModel.CurrentVideo;
                _playlist = _playbackViewModel.Playlist;
            }
            // 若建構函式未提供 Video，嘗試從 NavigationService 取得透過 Navigate(page, extraData) 傳遞的參數
            if (_video == null && NavigationService != null)
            {
                _video = NavigationService.Content as Video;
            }

            MainWindow mainWindow = MainWindow.Instance;

            if (mainWindow != null)
            {
                mainWindow.FullScreenChanged += MainWindow_FullScreenChanged;

                UpdateControlsForFullScreen(mainWindow.IsFullScreen);
            }

            UpdatePopupLayout();
            _overlay = new FullScreenOverlayWindow();
            _overlay.Attach(RootGrid);

            if (_video == null)
            {
                MessageBox.Show(
                    LocalizationService.Instance.Translate("VideoPage was opened without a Video."),
                    LocalizationService.Instance.Translate("Playback Error"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                return;
            }

            if (_playlist != null)
            {
                PlaylistListBox.ItemsSource = _playlist;
            }

            VolumeSlider.Value = _playbackViewModel.Volume;

            try
            {
                if (App.PlaybackService == null)
                {
                    throw new InvalidOperationException(
                        "PlaybackService has not been initialized.");
                }

                if (App.PlaybackService.MediaPlayer == null)
                {
                    throw new InvalidOperationException(
                        "PlaybackService is not using MediaPlayerVideoPlayer.");
                }

                AttachVideoSurface();

                // An explicit new queue can adopt the current stream. Return
                // navigation keeps the active view model's video and queue.
                if (!isReturn)
                {
                    bool sameVideo = _playbackViewModel.CurrentVideo?.Id == _video.Id;
                    if (!sameVideo || _playlist != null &&
                        !_playbackViewModel.TryAdoptPlaylistContext(_video, _playlist))
                        await _playbackViewModel.PlayAsync(_video, _playlist);
                }
                if (!_pageActive)
                    return;

                PlaylistListBox.SelectedIndex = _playbackViewModel.PlaylistIndex;

                UpdateVideoInfo();
                _progressTimer.Start();
                UpdatePlayPauseIcon();
                await LoadDetailsAsync();
            }
            catch (OperationCanceledException)
            {
                // Stop or source replacement can cancel an in-flight open.
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    LocalizationService.Instance.Format("Playback failed:\n\n{0}", ex),
                    LocalizationService.Instance.Translate("Playback Error"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        // 用 Unloaded 事件釋放資源
        private void VideoPage_Unloaded(object sender, RoutedEventArgs e)
        {
            _pageActive = false;
            DetachVideoSurface();
            _progressTimer.Stop();
            DetailsProgress.IsActive = false;
            _detailsCancellation?.Cancel();
            _detailsCancellation?.Dispose();
            _detailsCancellation = null;
            LoadMoreCommentsButton.IsEnabled = false;
            LoadMoreCommentsButton.Visibility = Visibility.Collapsed;
            _overlay?.Close();
            _overlay = null;
            ControlsPopup.IsOpen = false;
            PlaylistPopup.IsOpen = false;
            VolumePopup.IsOpen = false;
            MorePopup.IsOpen = false;

            MainWindow mainWindow = MainWindow.Instance;

            if (mainWindow != null)
            {
                mainWindow.FullScreenChanged -= MainWindow_FullScreenChanged;
                mainWindow.SetFullScreen(false);
            }

            // Playback intentionally continues after navigating away so the
            // user can keep listening/watching via the bottom media bar.
        }

        private void MainWindow_FullScreenChanged(bool isFullScreen)
        {
            UpdateControlsForFullScreen(isFullScreen);
        }

        // The media control overlay (play/pause, seek, volume, subtitles,
        // playlist, fullscreen toggle, etc.) is only meant to be shown
        // while the app is in fullscreen playback mode; outside of
        // fullscreen, the shared bottom media bar in MainWindow provides
        // playback control instead.
        private void UpdateControlsForFullScreen(bool isFullScreen)
        {
            VideoRow.Height = new GridLength(isFullScreen ? 1 : 2, GridUnitType.Star);
            DetailsRow.Height = isFullScreen ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            DetailsView.Visibility = isFullScreen ? Visibility.Collapsed : Visibility.Visible;
            if (!isFullScreen)
            {
                ControlsPopup.IsOpen = false;
                VolumePopup.IsOpen = false;
                MorePopup.IsOpen = false;

                ClosePlaylistPanel();
            }
        }

        private void RootGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdatePopupLayout();
        }

        private void AttachVideoSurface()
        {
            if (_pageActive) MainWindow.Instance?.ShowVideoSurface(RootGrid);
        }

        private void DetachVideoSurface()
        {
            MainWindow.Instance?.HideVideoSurface(RootGrid);
        }

        // controls:MediaPlayerElement hosts a UWP XAML Island via HwndHost,
        // which always paints above every sibling WPF element in the same
        // window (an "airspace" restriction) regardless of z-order. Popups
        // are separate top-level windows and aren't subject to that
        // restriction, but unlike normal sibling elements they don't
        // automatically track the size/position of RootGrid, so it has to
        // be done manually here.
        private void UpdatePopupLayout()
        {
            if (RootGrid.ActualWidth <= 0 || RootGrid.ActualHeight <= 0)
                return;

            ControlsPopup.Width = RootGrid.ActualWidth;

            ControlsOverlay.Measure(
                new Size(RootGrid.ActualWidth, double.PositiveInfinity));

            double overlayHeight =
                ControlsOverlay.DesiredSize.Height;

            ControlsPopup.HorizontalOffset = 0;
            ControlsPopup.VerticalOffset =
                RootGrid.ActualHeight - overlayHeight;

            PlaylistPanel.Height = RootGrid.ActualHeight;

            PlaylistPopup.HorizontalOffset =
                RootGrid.ActualWidth - PlaylistPanel.Width;

            PlaylistPopup.VerticalOffset = 0;
        }

        private void ProgressTimer_Tick(object sender, EventArgs e)
        {
            if (_playbackViewModel.CurrentVideo != null && _video?.Id != _playbackViewModel.CurrentVideo.Id)
            {
                _video = _playbackViewModel.CurrentVideo;
                _ = LoadDetailsAsync();
            }
            if (_isDraggingScrubBar)
                return;

            var player = App.PlaybackService?.Player;

            if (player == null)
                return;

            double duration = player.Duration;

            if (duration > 0)
            {
                ScrubBar.Maximum = duration;
                ScrubBar.Value = player.Position;
            }

            UpdatePlayPauseIcon();
        }

        private void UpdatePlayPauseIcon()
        {
            var player = App.PlaybackService?.Player;

            if (player == null)
                return;

            PlayPauseIcon.Source =
                player.IsPlaying ? PauseIconImage : PlayIconImage;
        }

        private void UpdateVideoInfo()
        {
            if (_video == null)
                return;

            LocalizationService.Instance.SetText(VideoInfoTextBlock, TextBlock.TextProperty,
                "{0}\n{1}\nPublished: {2}", _video.Title, _video.ChannelTitle, _video.PublishedAt.ToShortDateString());

            var AudioTrackComboBoxDefault = new ComboBoxItem();
            LocalizationService.Instance.SetText(AudioTrackComboBoxDefault, ContentControl.ContentProperty, "Default");
            AudioTrackComboBox.ItemsSource = new[] { AudioTrackComboBoxDefault };
            AudioTrackComboBox.SelectedIndex = 0;

            var SubtitleTrackComboBoxDefault = new ComboBoxItem();
            LocalizationService.Instance.SetText(SubtitleTrackComboBoxDefault, ContentControl.ContentProperty, "Off");
            SubtitleTrackComboBox.ItemsSource = new[] { SubtitleTrackComboBoxDefault };
            SubtitleTrackComboBox.SelectedIndex = 0;
        }

        private void RootGrid_MouseMove(object sender, MouseEventArgs e)
        {
            if (_overlay != null)
                return;
            MainWindow mainWindow = MainWindow.Instance;

            if (mainWindow == null || !mainWindow.IsFullScreen)
                return;

            if (!ControlsPopup.IsOpen)
            {
                UpdatePopupLayout();
            }

            ControlsPopup.IsOpen = true;
        }

        private void RootGrid_MouseLeave(object sender, MouseEventArgs e)
        {
            // Don't hide the controls while a popup anchored to them is
            // open, otherwise the popup would immediately close too.
            if (VolumePopup.IsOpen || MorePopup.IsOpen)
                return;

            ControlsPopup.IsOpen = false;
        }

        private void RootGrid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2)
                return;

            MainWindow mainWindow = MainWindow.Instance;

            if (mainWindow == null)
                return;

            mainWindow.SetFullScreen(!mainWindow.IsFullScreen);
        }

        private void PlayPauseButton_Click(object sender, RoutedEventArgs e)
        {
            _playbackViewModel.TogglePlayPause();
            UpdatePlayPauseIcon();
        }

        private void StopButton_Click(object sender, RoutedEventArgs e)
        {
            _playbackViewModel.Stop();
            UpdatePlayPauseIcon();
        }

        private void SeekBackButton_Click(object sender, RoutedEventArgs e)
        {
            _playbackViewModel.SeekRelative(-5);
        }

        private void SeekForwardButton_Click(object sender, RoutedEventArgs e)
        {
            _playbackViewModel.SeekRelative(5);
        }

        private void ScrubBar_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _isDraggingScrubBar = true;
        }

        private void ScrubBar_DragStarted(object sender, DragStartedEventArgs e)
        {
            _isDraggingScrubBar = true;
        }

        private void ScrubBar_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            _isDraggingScrubBar = false;

            _playbackViewModel.Seek(ScrubBar.Value);
        }

        private void VolumeButton_Click(object sender, RoutedEventArgs e)
        {
            VolumePopup.IsOpen = !VolumePopup.IsOpen;
        }

        private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_playbackViewModel == null)
                return;

            _playbackViewModel.Volume = e.NewValue;

            VolumeIcon.Glyph = e.NewValue <= 0 ? "\uE74F" : "\uE995";
        }

        private void SubtitleButton_Click(object sender, RoutedEventArgs e)
        {
            _subtitlesEnabled = !_subtitlesEnabled;

            SubtitleIcon.Glyph = _subtitlesEnabled ? "\uED1E" : "\uED1A";

            // Subtitle track rendering is not yet implemented; this only
            // toggles the on/off indicator for now.
        }

        private void MoreButton_Click(object sender, RoutedEventArgs e)
        {
            MorePopup.IsOpen = !MorePopup.IsOpen;
        }

        private void PlaylistToggleButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isPlaylistOpen)
            {
                ClosePlaylistPanel();
            }
            else
            {
                OpenPlaylistPanel();
            }
        }

        private void OpenPlaylistPanel()
        {
            if (_isPlaylistOpen)
                return;

            _isPlaylistOpen = true;

            UpdatePopupLayout();

            PlaylistPopup.IsOpen = true;

            AnimatePlaylistPanel(toX: 0);
        }

        private void ClosePlaylistPanel()
        {
            if (!_isPlaylistOpen && !PlaylistPopup.IsOpen)
                return;

            _isPlaylistOpen = false;

            AnimatePlaylistPanel(
                toX: PlaylistPanel.Width,
                onCompleted: () => PlaylistPopup.IsOpen = false);
        }

        private void AnimatePlaylistPanel(double toX, Action onCompleted = null)
        {
            var animation = new DoubleAnimation
            {
                To = toX,
                Duration = TimeSpan.FromMilliseconds(200),
                EasingFunction = new QuadraticEase
                {
                    EasingMode = EasingMode.EaseOut
                }
            };

            if (onCompleted != null)
            {
                animation.Completed += (s, e) => onCompleted();
            }

            PlaylistPanelTransform.BeginAnimation(
                TranslateTransform.XProperty,
                animation);
        }

        private async System.Threading.Tasks.Task LoadDetailsAsync()
        {
            _detailsCancellation?.Cancel();
            _detailsCancellation?.Dispose();
            _detailsCancellation = new CancellationTokenSource();
            var token = _detailsCancellation.Token;
            Video video = _video;
            if (video == null || !_pageActive) return;

            ApplyVideoDetails(video);
            DetailChannelAvatar.Source = null;
            _comments.Clear();
            _commentIds.Clear();
            _completedCommentPageTokens.Clear();
            _commentsNextPageToken = null;
            _commentsLoading = false;
            _commentsHasMore = true;
            LocalizationService.Instance.SetText(LoadMoreCommentsButton, ContentControl.ContentProperty, "Load more comments");
            LoadMoreCommentsButton.Visibility = Visibility.Collapsed;
            LoadMoreCommentsButton.IsEnabled = false;
            RelatedList.ItemsSource = null;
            LocalizationService.Instance.SetText(DetailsStatus, TextBlock.TextProperty, "Loading…");
            LocalizationService.Instance.SetText(CommentsStatus, TextBlock.TextProperty, "Loading…");
            LocalizationService.Instance.SetText(RelatedStatus, TextBlock.TextProperty, "Loading…");
            DetailsProgress.IsActive = true;
            await System.Threading.Tasks.Task.WhenAll(
                LoadVideoDetailsAsync(video, token), LoadChannelDetailsAsync(video, token),
                LoadCommentsAsync(video, token), LoadRelatedAsync(video, token));
            if (DetailsCurrent(video, token)) DetailsProgress.IsActive = false;
        }

        private void ApplyVideoDetails(Video video)
        {
            VideoTitle.Text = video.Title;
            ChannelButton.Content = video.ChannelTitle;
            ChannelButton.IsEnabled = !string.IsNullOrWhiteSpace(video.ChannelId);
            DescriptionText.Text = video.Description;
            ViewCountText.Text = FormatCount(video.ViewCount);
            LikeCountText.Text = FormatCount(video.LikeCount);
            CommentCountText.Text = FormatCount(video.CommentCount);
            LocalizationService.Instance.SetText(ViewCountText, System.Windows.Automation.AutomationProperties.NameProperty,
                "Views: {0}", ViewCountText.Text);
            LocalizationService.Instance.SetText(LikeCountText, System.Windows.Automation.AutomationProperties.NameProperty,
                "Likes: {0}", LikeCountText.Text);
            LocalizationService.Instance.SetText(CommentCountText, System.Windows.Automation.AutomationProperties.NameProperty,
                "Comments: {0}", CommentCountText.Text);
            LocalizationService.Instance.SetText(VideoPublishedText, TextBlock.TextProperty,
                video.PublishedAt == default(DateTime) ? "Published date unavailable" : "Published {0}", video.PublishedAt.ToString("d"));
            bool hasDuration = video.Duration > 0 && video.Duration < TimeSpan.MaxValue.TotalSeconds;
            LocalizationService.Instance.SetText(VideoDurationText, TextBlock.TextProperty,
                hasDuration ? "Duration {0}" : "Duration unavailable",
                hasDuration ? TimeSpan.FromSeconds(video.Duration).ToString(@"h\:mm\:ss") : "");
        }

        private static string FormatCount(long? count) =>
            count.HasValue ? count.Value.ToString("N0") : "—";

        private bool DetailsCurrent(Video video, CancellationToken token) =>
            !token.IsCancellationRequested && _pageActive && _video?.Id == video.Id;

        private async System.Threading.Tasks.Task LoadVideoDetailsAsync(Video video, CancellationToken token)
        {
            try
            {
                var details = await App.YouTubeApiService.GetVideoAsync(video.Id, token);
                if (!DetailsCurrent(video, token)) return;
                if (details == null) { LocalizationService.Instance.SetText(DetailsStatus, TextBlock.TextProperty, "Video details unavailable."); return; }
                _video = details;
                ApplyVideoDetails(details);
                LocalizationService.Instance.SetText(DetailsStatus, TextBlock.TextProperty, "");
                if (string.IsNullOrWhiteSpace(video.ChannelId)) await LoadChannelDetailsAsync(details, token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (DetailsCurrent(video, token)) LocalizationService.Instance.SetText(DetailsStatus, TextBlock.TextProperty, "Video details unavailable: {0}", ex.Message);
            }
        }

        private async System.Threading.Tasks.Task LoadChannelDetailsAsync(Video video, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(video.ChannelId)) return;
            try
            {
                var channel = await App.YouTubeApiService.GetChannelAsync(video.ChannelId, token);
                if (!DetailsCurrent(video, token) || !Uri.TryCreate(channel?.ThumbnailUrl, UriKind.Absolute, out Uri uri)) return;
                var image = new BitmapImage();
                image.BeginInit();
                image.DecodePixelWidth = 80;
                image.UriSource = uri;
                image.EndInit();
                DetailChannelAvatar.Source = image;
            }
            catch (OperationCanceledException) { }
            catch (Exception) { }
        }

        private System.Threading.Tasks.Task LoadCommentsAsync(Video video, CancellationToken token)
        {
            return LoadCommentPageAsync(video, token);
        }

        private async void LoadMoreComments_Click(object sender, RoutedEventArgs e)
        {
            var cancellation = _detailsCancellation;
            var video = _video;
            if (cancellation == null || video == null || _commentsLoading || !_commentsHasMore ||
                !DetailsCurrent(video, cancellation.Token)) return;
            await LoadCommentPageAsync(video, cancellation.Token);
        }

        private async System.Threading.Tasks.Task LoadCommentPageAsync(Video video, CancellationToken token)
        {
            if (_commentsLoading || !_commentsHasMore || !DetailsCurrent(video, token)) return;
            string requestedToken = _commentsNextPageToken;
            _commentsLoading = true;
            LoadMoreCommentsButton.IsEnabled = false;
            LocalizationService.Instance.SetText(CommentsStatus, TextBlock.TextProperty, "Loading comments…");
            try
            {
                var page = await App.YouTubeApiService.GetCommentsPageAsync(video.Id, requestedToken, token);
                if (!DetailsCurrent(video, token)) return;
                foreach (var comment in page.Comments)
                {
                    if (comment == null) continue;
                    if (!string.IsNullOrWhiteSpace(comment.Id) && !_commentIds.Add(comment.Id)) continue;
                    _comments.Add(comment);
                }
                if (!string.IsNullOrEmpty(requestedToken)) _completedCommentPageTokens.Add(requestedToken);
                string nextToken = page.NextPageToken;
                _commentsHasMore = !string.IsNullOrEmpty(nextToken) && nextToken != requestedToken &&
                    !_completedCommentPageTokens.Contains(nextToken);
                _commentsNextPageToken = _commentsHasMore ? nextToken : null;
                LocalizationService.Instance.SetText(LoadMoreCommentsButton, ContentControl.ContentProperty, "Load more comments");
                LocalizationService.Instance.SetText(CommentsStatus, TextBlock.TextProperty, _comments.Count == 0 ? "No comments." : "");
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (DetailsCurrent(video, token))
                {
                    LocalizationService.Instance.SetText(CommentsStatus, TextBlock.TextProperty, "Comments unavailable: {0}", ex.Message);
                    LocalizationService.Instance.SetText(LoadMoreCommentsButton, ContentControl.ContentProperty, "Retry loading comments");
                }
            }
            finally
            {
                if (DetailsCurrent(video, token))
                {
                    _commentsLoading = false;
                    LoadMoreCommentsButton.Visibility = _commentsHasMore ? Visibility.Visible : Visibility.Collapsed;
                    LoadMoreCommentsButton.IsEnabled = _commentsHasMore;
                }
            }
        }

        private async System.Threading.Tasks.Task LoadRelatedAsync(Video video, CancellationToken token)
        {
            try
            {
                var related = await App.YouTubeApiService.GetRelatedVideosAsync(video, token);
                if (!DetailsCurrent(video, token)) return;
                RelatedList.ItemsSource = related;
                LocalizationService.Instance.SetText(RelatedStatus, TextBlock.TextProperty, related.Count == 0 ? "No related videos." : "");
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (DetailsCurrent(video, token)) LocalizationService.Instance.SetText(RelatedStatus, TextBlock.TextProperty, "Related videos unavailable: {0}", ex.Message);
            }
        }

        private void ChannelButton_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(_video?.ChannelId))
                NavigationService?.Navigate(new ChannelPage(_video.ChannelId));
        }

        private void SaveToPlaylist_Click(object sender, RoutedEventArgs e)
        {
            if (_video != null)
                NavigationService?.Navigate(new PlaylistPage(_video));
        }

        private void RelatedList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (RelatedList.SelectedItem is Video video)
                NavigationService?.Navigate(new VideoPage(video));
        }

        private void FullScreenButton_Click(object sender, RoutedEventArgs e)
        {
            MainWindow mainWindow = MainWindow.Instance;

            if (mainWindow == null)
                return;

            bool goingFullScreen = !mainWindow.IsFullScreen;

            mainWindow.SetFullScreen(goingFullScreen);

            FullScreenIcon.Glyph = goingFullScreen ? "\uE73F" : "\uE740";
        }

        private async void LastButton_Click(object sender, RoutedEventArgs e)
        {
            try { await _playbackViewModel.PlayPreviousAsync(); SyncAfterPlaylistNavigation(); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { MessageBox.Show(LocalizationService.Instance.Format("Playback failed:\n\n{0}", ex.Message), LocalizationService.Instance.Translate("Playback Error"), MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private async void NextButton_Click(object sender, RoutedEventArgs e)
        {
            try { await _playbackViewModel.PlayNextAsync(); SyncAfterPlaylistNavigation(); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { MessageBox.Show(LocalizationService.Instance.Format("Playback failed:\n\n{0}", ex.Message), LocalizationService.Instance.Translate("Playback Error"), MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private void SyncAfterPlaylistNavigation()
        {
            _video = _playbackViewModel.CurrentVideo;
            PlaylistListBox.SelectedIndex = _playbackViewModel.PlaylistIndex;
            UpdateVideoInfo();
            UpdatePlayPauseIcon();
            _ = LoadDetailsAsync();
        }

        private async void PlaylistListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!(PlaylistListBox.SelectedItem is Video video))
                return;

            try
            {
                await _playbackViewModel.PlayFromPlaylistAsync(video);
                SyncAfterPlaylistNavigation();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                MessageBox.Show(
                    LocalizationService.Instance.Format("Playback failed:\n\n{0}", ex),
                    LocalizationService.Instance.Translate("Playback Error"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
    }
}
