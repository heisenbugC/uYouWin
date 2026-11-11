using uYouWin.Services.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace uYouWin.Views
{
    /// <summary>
    /// PlaylistPage.xaml 的互動邏輯
    /// </summary>
    public partial class PlaylistPage : Page
    {
        private Models.Video _pendingVideo;
        private List<Models.Playlist> _playlists = new List<Models.Playlist>();
        private bool _rebindingPlaylists;
        private Models.Playlist SelectedPlaylist => PlaylistsList.SelectedItem as Models.Playlist;
        private bool IsSavedVideoOrder => VideoSortComboBox == null ||
            !(VideoSortComboBox.SelectedValue is string mode) ||
            (mode != "title-asc" && mode != "title-desc" && mode != "channel-asc" && mode != "channel-desc");

        public PlaylistPage()
        {
            InitializeComponent();
            Loaded += async (s, e) => await RefreshAsync();
        }

        public PlaylistPage(Models.Video video) : this()
        {
            _pendingVideo = video;
            LocalizationService.Instance.SetText(AddVideoButton, ContentControl.ContentProperty, "Add selected video");
        }

        private async Task RefreshAsync(string selectedId = null)
        {
            try
            {
                selectedId = selectedId ?? SelectedPlaylist?.Id;
                _playlists = await App.LibraryService.GetPlaylistsAsync();
                ApplyPlaylistSort(selectedId);
                LocalizationService.Instance.SetText(StatusText, TextBlock.TextProperty, _playlists.Count == 0 ? "Create a playlist or import a Takeout playlist in Settings." : "Double-click a video to play this playlist.");
            }
            catch (Exception ex) { StatusText.Text = ex.Message; }
        }

        private void PlaylistsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_rebindingPlaylists || VideosList == null || PlaylistName == null) return;
            PlaylistName.Text = SelectedPlaylist?.Title ?? "";
            VideosList.SelectedItem = null;
            ApplyVideoSort();
        }

        private void PlaylistSortComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PlaylistsList == null || VideosList == null || PlaylistName == null) return;
            ApplyPlaylistSort();
        }

        private void VideoSortComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PlaylistsList == null || VideosList == null || MoveUpButton == null || MoveDownButton == null) return;
            ApplyVideoSort();
        }

        private void ApplyPlaylistSort(string selectedId = null)
        {
            if (PlaylistsList == null || VideosList == null || PlaylistName == null) return;
            var previousId = SelectedPlaylist?.Id;
            selectedId = selectedId ?? previousId;
            var selectedVideo = VideosList.SelectedItem as Models.Video;
            var mode = PlaylistSortComboBox?.SelectedValue as string;
            IEnumerable<Models.Playlist> projection = _playlists;
            if (mode == "name-asc") projection = projection.OrderBy(p => p.Title ?? "", StringComparer.CurrentCultureIgnoreCase);
            else if (mode == "name-desc") projection = projection.OrderByDescending(p => p.Title ?? "", StringComparer.CurrentCultureIgnoreCase);
            var items = projection.ToList();
            _rebindingPlaylists = true;
            try
            {
                PlaylistsList.ItemsSource = items;
                PlaylistsList.SelectedItem = selectedId == null ? null : items.FirstOrDefault(p => p.Id == selectedId);
            }
            finally { _rebindingPlaylists = false; }
            if (SelectedPlaylist == null || previousId != SelectedPlaylist.Id)
            {
                PlaylistName.Text = SelectedPlaylist?.Title ?? "";
                selectedVideo = null;
            }
            ApplyVideoSort();
            if (selectedVideo != null && SelectedPlaylist != null)
                VideosList.SelectedItem = VideosList.Items.Cast<Models.Video>().FirstOrDefault(v => ReferenceEquals(v, selectedVideo))
                    ?? VideosList.Items.Cast<Models.Video>().FirstOrDefault(v => v.Id == selectedVideo.Id);
        }

        private void ApplyVideoSort()
        {
            if (VideosList == null || PlaylistsList == null) return;
            var selectedVideo = VideosList.SelectedItem as Models.Video;
            IEnumerable<Models.Video> projection = SelectedPlaylist?.Videos ?? new List<Models.Video>();
            var mode = VideoSortComboBox?.SelectedValue as string;
            if (mode == "title-asc") projection = projection.OrderBy(v => v.Title ?? "", StringComparer.CurrentCultureIgnoreCase);
            else if (mode == "title-desc") projection = projection.OrderByDescending(v => v.Title ?? "", StringComparer.CurrentCultureIgnoreCase);
            else if (mode == "channel-asc") projection = projection.OrderBy(v => v.ChannelTitle ?? "", StringComparer.CurrentCultureIgnoreCase);
            else if (mode == "channel-desc") projection = projection.OrderByDescending(v => v.ChannelTitle ?? "", StringComparer.CurrentCultureIgnoreCase);
            var items = projection.ToList();
            VideosList.ItemsSource = items;
            if (selectedVideo != null)
                VideosList.SelectedItem = items.FirstOrDefault(v => ReferenceEquals(v, selectedVideo)) ?? items.FirstOrDefault(v => v.Id == selectedVideo.Id);
            if (MoveUpButton != null) MoveUpButton.IsEnabled = IsSavedVideoOrder;
            if (MoveDownButton != null) MoveDownButton.IsEnabled = IsSavedVideoOrder;
        }

        private async void Create_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(PlaylistName.Text))
            {
                LocalizationService.Instance.SetText(StatusText, TextBlock.TextProperty, "Enter a playlist name.");
                return;
            }
            try
            {
                var playlist = new Models.Playlist { Title = PlaylistName.Text.Trim() };
                await App.LibraryService.AddPlaylistAsync(playlist);
                await RefreshAsync(playlist.Id);
            }
            catch (Exception ex) { StatusText.Text = ex.Message; }
        }

        private async void Rename_Click(object sender, RoutedEventArgs e)
        {
            var playlist = SelectedPlaylist;
            if (playlist == null || string.IsNullOrWhiteSpace(PlaylistName.Text))
                return;
            playlist.Title = PlaylistName.Text.Trim();
            await SaveAsync(playlist);
        }

        private async void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedPlaylist == null || MessageBox.Show(LocalizationService.Instance.Translate("Delete this playlist?"), LocalizationService.Instance.Translate("Playlists"), MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;
            try
            {
                await App.LibraryService.DeletePlaylistAsync(SelectedPlaylist.Id);
                await RefreshAsync();
            }
            catch (Exception ex) { StatusText.Text = ex.Message; }
        }

        private async void AddVideo_Click(object sender, RoutedEventArgs e)
        {
            var video = _pendingVideo ?? App.PlaybackViewModel.CurrentVideo;
            var playlist = SelectedPlaylist;
            if (video == null || playlist == null)
            {
                LocalizationService.Instance.SetText(StatusText, TextBlock.TextProperty, "Select a playlist and a video first.");
                return;
            }
            if (!playlist.VideoIds.Contains(video.Id))
            {
                playlist.VideoIds.Add(video.Id);
                playlist.Videos.Add(video);
                await SaveAsync(playlist);
            }
        }

        private async void RemoveVideo_Click(object sender, RoutedEventArgs e)
        {
            var playlist = SelectedPlaylist;
            if (playlist != null && VideosList.SelectedItem is Models.Video video)
            {
                playlist.VideoIds.Remove(video.Id);
                playlist.Videos.Remove(video);
                await SaveAsync(playlist);
            }
        }

        private async void MoveUp_Click(object sender, RoutedEventArgs e) => await MoveAsync(-1);
        private async void MoveDown_Click(object sender, RoutedEventArgs e) => await MoveAsync(1);

        private async Task MoveAsync(int offset)
        {
            if (!IsSavedVideoOrder) return;
            var playlist = SelectedPlaylist;
            var selectedVideo = VideosList.SelectedItem as Models.Video;
            int index = playlist == null || selectedVideo == null ? -1 : playlist.Videos.IndexOf(selectedVideo);
            if (playlist == null || index < 0 || index + offset < 0 || index + offset >= playlist.Videos.Count)
                return;
            var video = playlist.Videos[index];
            playlist.Videos.RemoveAt(index);
            playlist.Videos.Insert(index + offset, video);
            playlist.VideoIds = playlist.Videos.Select(v => v.Id).ToList();
            await SaveAsync(playlist);
        }

        private async Task SaveAsync(Models.Playlist playlist)
        {
            try
            {
                await App.LibraryService.SavePlaylistAsync(playlist);
                await RefreshAsync(playlist.Id);
            }
            catch (Exception ex) { StatusText.Text = ex.Message; }
        }

        private void VideosList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (SelectedPlaylist != null && VideosList.SelectedItem is Models.Video video)
                NavigationService?.Navigate(new VideoPage(video, VideosList.Items.Cast<Models.Video>().ToList()));
        }
    }
}
