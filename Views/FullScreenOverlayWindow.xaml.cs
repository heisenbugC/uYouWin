using uYouWin.Services.Localization;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using uYouWin.Models;
using uYouWin.Services.Playback;

namespace uYouWin.Views
{
    /// <summary>
    /// FullScreenOverlayWindow.xaml 的互動邏輯
    /// </summary>
    public partial class FullScreenOverlayWindow : Window
    {
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        private FrameworkElement _target;
        private Window _host;
        private DispatcherOperation _alignOperation;
        private bool _playlistOpen;
        private bool _applyingQuality;
        private DateTime _lastInput = DateTime.UtcNow;
        private readonly BitmapImage _play = new BitmapImage(new Uri("pack://application:,,,/Assets/icons/play.png"));
        private readonly BitmapImage _pause = new BitmapImage(new Uri("pack://application:,,,/Assets/icons/pause.png"));

        public FullScreenOverlayWindow()
        {
            InitializeComponent();
            MediaScrubber.Attach(ScrubBar);
            _timer.Tick += Tick;
            Closed += (s, e) => Detach();
            IsVisibleChanged += (s, e) =>
            {
                if (!IsVisible)
                {
                    ClosePopups();
                    LoadingRing.IsActive = false;
                    LoadingIndicator.Visibility = Visibility.Collapsed;
                }
            };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                    MainWindow.Instance?.SetFullScreen(false);
            };
        }

        public void Attach(FrameworkElement target)
        {
            Detach();
            _target = target;
            _host = Window.GetWindow(target);
            Owner = _host;
            target.LayoutUpdated += Align;
            if (_host != null)
            {
                _host.LocationChanged += Align;
                _host.StateChanged += Align;
            }
            _timer.Start();
            Align(null, EventArgs.Empty);
        }

        public void Detach()
        {
            _timer.Stop();
            ClosePopups();
            _alignOperation?.Abort();
            _alignOperation = null;
            LoadingRing.IsActive = false;
            LoadingIndicator.Visibility = Visibility.Collapsed;
            if (_target != null)
                _target.LayoutUpdated -= Align;
            if (_host != null)
            {
                _host.LocationChanged -= Align;
                _host.StateChanged -= Align;
            }
            _target = null;
            _host = null;
        }

        private void Align(object sender, EventArgs e)
        {
            if (_alignOperation == null || _alignOperation.Status != DispatcherOperationStatus.Pending)
                _alignOperation = Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(AlignToTarget));
        }

        private void AlignToTarget()
        {
            _alignOperation = null;
            if (_target == null || !_target.IsVisible || _target.ActualWidth <= 0 ||
                _target.ActualHeight <= 0 || _host?.WindowState == WindowState.Minimized)
            {
                LoadingRing.IsActive = false;
                if (IsVisible) Hide();
                return;
            }
            var source = PresentationSource.FromVisual(_target);
            if (source?.CompositionTarget == null) return;
            Point origin = source.CompositionTarget.TransformFromDevice.Transform(_target.PointToScreen(new Point()));
            if (Left != origin.X) Left = origin.X;
            if (Top != origin.Y) Top = origin.Y;
            if (Width != _target.ActualWidth) Width = _target.ActualWidth;
            if (Height != _target.ActualHeight) Height = _target.ActualHeight;
            if (!IsVisible) Show();
        }

        private void Tick(object sender, EventArgs e)
        {
            var playback = App.PlaybackViewModel;
            if (playback == null)
                return;
            var state = App.PlaybackService?.MediaPlayer?.Player.PlaybackSession.PlaybackState;
            bool loading = playback.IsChangingQuality || playback.IsOpening || playback.IsSeeking || state == Windows.Media.Playback.MediaPlaybackState.Opening ||
                state == Windows.Media.Playback.MediaPlaybackState.Buffering;
            LocalizationService.Instance.SetText(LoadingText, TextBlock.TextProperty, playback.IsChangingQuality ? "Changing quality…" : playback.IsSeeking ? "Seeking…" :
                state == Windows.Media.Playback.MediaPlaybackState.Buffering ? "Buffering…" : "Loading video…");
            LoadingIndicator.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
            LoadingRing.IsActive = loading && IsVisible;
            if (!ScrubBar.IsMouseCaptureWithin)
            {
                ScrubBar.Maximum = Math.Max(1, playback.Duration);
                ScrubBar.Value = playback.Position;
            }
            PlayPauseIcon.Source = playback.IsPlaying ? _pause : _play;
            PreviousButton.IsEnabled = playback.HasPrevious && !playback.IsOpening;
            NextButton.IsEnabled = playback.HasNext && !playback.IsOpening;
            PreviousButton.Visibility = NextButton.Visibility = playback.Playlist == null ? Visibility.Collapsed : Visibility.Visible;
            if (!ReferenceEquals(PlaylistListBox.ItemsSource, playback.Playlist))
                PlaylistListBox.ItemsSource = playback.Playlist;
            if (!PlaylistListBox.IsMouseOver)
                PlaylistListBox.SelectedIndex = playback.PlaylistIndex;
            FullScreenIcon.Glyph = MainWindow.Instance?.IsFullScreen == true ? "\uE73F" : "\uE740";
            SubtitleText.Text = SubtitleCueLoader.TextAt(playback.Position);
            var video = playback.CurrentVideo;
            var resource = App.PlaybackService.CurrentResource;
            bool qualityBusy = _applyingQuality || playback.IsChangingQuality || playback.IsOpening;
            QualityButton.IsEnabled = !qualityBusy && video != null;
            ApplyQualityButton.IsEnabled = !qualityBusy && video != null;
            VideoQualityComboBox.IsEnabled = AudioQualityComboBox.IsEnabled = !qualityBusy;
            if (video == null)
                LocalizationService.Instance.SetText(VideoInfoTextBlock, TextBlock.TextProperty, "Nothing playing");
            else
            {
                string source = "{0}\n{1}" + (resource == null ? "\nVideo details unavailable" :
                    "\nVideo: " + (string.IsNullOrWhiteSpace(resource.VideoCodec) ? "Unknown codec" : "{2}") +
                    " · {3} × {4}\nAudio: " + (resource.AudioBitrateKbps > 0 ? "{5} kbps" : "Bitrate unavailable"));
                LocalizationService.Instance.SetText(VideoInfoTextBlock, TextBlock.TextProperty, source,
                    video.Title, video.ChannelTitle, resource?.VideoCodec, resource?.Width, resource?.Height,
                    resource?.AudioBitrateKbps.ToString("0"));
            }
            if (!ControlsBar.IsMouseOver && !ScrubBar.IsMouseCaptureWithin && !_playlistOpen &&
                !VolumePopup.IsOpen && !InfoPopup.IsOpen && !QualityPopup.IsOpen && ContextMenu?.IsOpen != true &&
                DateTime.UtcNow - _lastInput > TimeSpan.FromSeconds(3))
                ControlsBar.Visibility = Visibility.Collapsed;
        }

        private void Root_MouseMove(object sender, MouseEventArgs e)
        {
            _lastInput = DateTime.UtcNow;
            ControlsBar.Visibility = Visibility.Visible;
        }

        private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2 && ReferenceEquals(e.OriginalSource, Root))
                FullScreen_Click(sender, e);
        }

        private void ControlsBar_MouseEnter(object sender, MouseEventArgs e) => Root_MouseMove(sender, e);
        private void ControlsBar_MouseLeave(object sender, MouseEventArgs e) => _lastInput = DateTime.UtcNow;
        private void PlayPause_Click(object sender, RoutedEventArgs e) => App.PlaybackViewModel?.TogglePlayPause();
        private void SeekBack_Click(object sender, RoutedEventArgs e) => App.PlaybackViewModel?.SeekRelative(-5);
        private void SeekForward_Click(object sender, RoutedEventArgs e) => App.PlaybackViewModel?.SeekRelative(5);
        private async void Previous_Click(object sender, RoutedEventArgs e) => await RunPlaybackAsync(() => App.PlaybackViewModel.PlayPreviousAsync());
        private async void Next_Click(object sender, RoutedEventArgs e) => await RunPlaybackAsync(() => App.PlaybackViewModel.PlayNextAsync());

        public static async Task RunPlaybackAsync(Func<Task> action)
        {
            try { await action(); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { MessageBox.Show(ex.Message, LocalizationService.Instance.Translate("Playback"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void Volume_Click(object sender, RoutedEventArgs e)
        {
            VolumeSlider.Value = App.PlaybackViewModel.Volume;
            VolumePopup.IsOpen = !VolumePopup.IsOpen;
        }

        private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (App.PlaybackViewModel == null || VolumeIcon == null)
                return;
            App.PlaybackViewModel.Volume = e.NewValue;
            VolumeIcon.Glyph = e.NewValue <= 0 ? "\uE74F" : "\uE995";
        }

        private void Subtitle_Click(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu();
            var off = new MenuItem { IsCheckable = true, IsChecked = SubtitleCueLoader.ActiveLanguage == null };
            LocalizationService.Instance.SetText(off, HeaderedItemsControl.HeaderProperty, "Off");
            off.Click += (s, args) => SubtitleCueLoader.Clear();
            menu.Items.Add(off);
            var tracks = App.PlaybackService.CurrentResource?.SubtitleTracks;
            if (tracks != null)
                foreach (SubtitleTrack track in tracks)
                {
                    var item = new MenuItem { Header = track.Label, IsCheckable = true, IsChecked = SubtitleCueLoader.ActiveLanguage == track.Language };
                    item.Click += async (s, args) => await RunPlaybackAsync(() => SubtitleCueLoader.LoadAsync(track));
                    menu.Items.Add(item);
                }
            ContextMenu = menu;
            menu.PlacementTarget = (UIElement)sender;
            menu.Placement = PlacementMode.Top;
            menu.IsOpen = true;
        }

        private void Info_Click(object sender, RoutedEventArgs e) => InfoPopup.IsOpen = !InfoPopup.IsOpen;

        private void ClosePopups()
        {
            VolumePopup.IsOpen = false;
            InfoPopup.IsOpen = false;
            QualityPopup.IsOpen = false;
            if (ContextMenu != null) ContextMenu.IsOpen = false;
        }

        private void Quality_Click(object sender, RoutedEventArgs e)
        {
            var playback = App.PlaybackViewModel;
            if (playback == null || _applyingQuality || playback.IsChangingQuality || playback.IsOpening) return;
            if (QualityPopup.IsOpen)
            {
                QualityPopup.IsOpen = false;
                return;
            }
            SelectQuality(VideoQualityComboBox, playback.CurrentVideoQuality);
            SelectQuality(AudioQualityComboBox, playback.CurrentAudioQuality);
            var resource = App.PlaybackService?.CurrentResource;
            if (resource == null)
                LocalizationService.Instance.SetText(QualityActualText, TextBlock.TextProperty, "Current stream details unavailable");
            else
            {
                string source = "Current stream: " + (string.IsNullOrWhiteSpace(resource.VideoCodec) ? "unknown codec" : "{0}") +
                    ", {1} × {2}, " + (resource.AudioBitrateKbps > 0 ? "{3:0} kbps audio" : "audio bitrate unavailable");
                LocalizationService.Instance.SetText(QualityActualText, TextBlock.TextProperty, source,
                    resource.VideoCodec, resource.Width, resource.Height, resource.AudioBitrateKbps);
            }
            QualityPopupBorder.MaxWidth = Math.Max(1, Math.Min(260, ActualWidth - 16));
            QualityPopupBorder.MaxHeight = Math.Max(1, ActualHeight - ControlsBar.ActualHeight - 16);
            ControlsBar.Visibility = Visibility.Visible;
            QualityPopup.IsOpen = true;
        }

        private static void SelectQuality(ComboBox combo, int value)
        {
            combo.SelectedItem = combo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => int.TryParse(item.Tag?.ToString(), out int tag) && tag == value);
        }

        private async void ApplyQuality_Click(object sender, RoutedEventArgs e)
        {
            var playback = App.PlaybackViewModel;
            if (playback == null || _applyingQuality || playback.IsChangingQuality || playback.IsOpening ||
                !(VideoQualityComboBox.SelectedItem is ComboBoxItem video) ||
                !(AudioQualityComboBox.SelectedItem is ComboBoxItem audio) ||
                !int.TryParse(video.Tag?.ToString(), out int videoQuality) ||
                !int.TryParse(audio.Tag?.ToString(), out int audioQuality)) return;
            _applyingQuality = true;
            ApplyQualityButton.IsEnabled = QualityButton.IsEnabled = false;
            QualityPopup.IsOpen = false;
            try { await RunPlaybackAsync(() => playback.SetPlaybackQualityAsync(videoQuality, audioQuality)); }
            finally { _applyingQuality = false; }
        }

        private void Playlist_Click(object sender, RoutedEventArgs e)
        {
            _playlistOpen = !_playlistOpen;
            PlaylistPanel.Visibility = Visibility.Visible;
            var animation = new DoubleAnimation(_playlistOpen ? 0 : PlaylistPanel.ActualWidth, TimeSpan.FromMilliseconds(200));
            animation.Completed += (s, args) =>
            {
                if (!_playlistOpen)
                    PlaylistPanel.Visibility = Visibility.Collapsed;
            };
            PlaylistPanelTransform.BeginAnimation(TranslateTransform.XProperty, animation);
        }

        private async void PlaylistListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (PlaylistListBox.SelectedItem is Video video)
                await RunPlaybackAsync(() => App.PlaybackViewModel.PlayFromPlaylistAsync(video));
        }

        private void FullScreen_Click(object sender, RoutedEventArgs e)
        {
            if (MainWindow.Instance != null)
                MainWindow.Instance.SetFullScreen(!MainWindow.Instance.IsFullScreen);
        }
    }

    internal static class MediaScrubber
    {
        public static void Attach(Slider slider)
        {
            Attach(slider, value => App.PlaybackViewModel?.Seek(value));
        }

        internal static void Attach(Slider slider, Action<double> seek)
        {
            bool gesture = false;
            double? committedValue = null;
            double pointerOffset = 0;
            Func<MouseEventArgs, bool> move = e =>
            {
                var track = slider.Template.FindName("PART_Track", slider) as Track;
                if (track == null)
                    return false;
                double thumb = track.Thumb?.ActualWidth ?? 0;
                double width = track.ActualWidth - thumb;
                double position = e.GetPosition(track).X - thumb / 2 - pointerOffset;
                if (width <= 0 || double.IsNaN(width) || double.IsInfinity(width) ||
                    double.IsNaN(position) || double.IsInfinity(position) ||
                    double.IsNaN(slider.Minimum) || double.IsInfinity(slider.Minimum) ||
                    double.IsNaN(slider.Maximum) || double.IsInfinity(slider.Maximum))
                    return false;
                double target = slider.Minimum + Math.Max(0, Math.Min(1, position / width)) * (slider.Maximum - slider.Minimum);
                if (double.IsNaN(target) || double.IsInfinity(target))
                    return false;
                slider.Value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, target));
                return true;
            };
            slider.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((s, e) =>
            {
                var track = slider.Template.FindName("PART_Track", slider) as Track;
                if (track == null)
                    return;
                double usableWidth = track.ActualWidth - (track.Thumb?.ActualWidth ?? 0);
                if (usableWidth <= 0 || double.IsNaN(usableWidth) || double.IsInfinity(usableWidth))
                    return;
                bool onThumb = false;
                for (var source = e.OriginalSource as Visual; source != null; source = VisualTreeHelper.GetParent(source) as Visual)
                {
                    if (ReferenceEquals(source, track.Thumb))
                    {
                        onThumb = true;
                        break;
                    }
                }
                pointerOffset = onThumb
                    ? e.GetPosition(track).X - track.Thumb.TranslatePoint(new Point(), track).X - track.Thumb.ActualWidth / 2
                    : 0;
                slider.Focus();
                gesture = slider.CaptureMouse();
                committedValue = gesture && onThumb ? (double?)slider.Value : null;
                e.Handled = true;
                if (!onThumb)
                {
                    try
                    {
                        if (move(e))
                        {
                            seek(slider.Value);
                            committedValue = slider.Value;
                        }
                        else if (gesture)
                        {
                            gesture = false;
                            slider.ReleaseMouseCapture();
                        }
                    }
                    catch
                    {
                        gesture = false;
                        committedValue = null;
                        if (slider.IsMouseCaptured) slider.ReleaseMouseCapture();
                        throw;
                    }
                }
            }), true);
            slider.PreviewMouseMove += (s, e) =>
            {
                if (gesture && slider.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
                    move(e);
            };
            slider.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) =>
            {
                if (!gesture || !slider.IsMouseCaptured)
                    return;
                e.Handled = true;
                try
                {
                    if (move(e) && (!committedValue.HasValue ||
                        Math.Abs(committedValue.Value - slider.Value) > (slider.Maximum - slider.Minimum) * 1e-12))
                        seek(slider.Value);
                }
                finally
                {
                    gesture = false;
                    committedValue = null;
                    slider.ReleaseMouseCapture();
                }
            }), true);
            slider.LostMouseCapture += (s, e) =>
            {
                gesture = false;
                committedValue = null;
            };
            slider.PreviewKeyUp += (s, e) =>
            {
                if (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Home || e.Key == Key.End)
                    seek(slider.Value);
            };
        }
    }
}
