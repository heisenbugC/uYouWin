using uYouWin.Services.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using uYouWin.Models;

namespace uYouWin.Views
{
    public class AddToPlaylistButton : Button
    {
        public AddToPlaylistButton()
        {
            SetResourceReference(StyleProperty, typeof(Button));
            LocalizationService.Instance.SetText(this, ContentProperty, "Add to playlist");
            HorizontalAlignment = HorizontalAlignment.Left;
            Margin = new Thickness(0, 6, 0, 0);
        }

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (e.ClickCount > 1) e.Handled = true;
            base.OnPreviewMouseLeftButtonDown(e);
        }

        protected override async void OnClick()
        {
            Video video = DataContext as Video;
            if (DataContext is HistoryEntry entry)
                video = new Video
                {
                    Id = entry.VideoId, Title = entry.Title, ChannelId = entry.ChannelId,
                    ChannelTitle = entry.ChannelTitle, ThumbnailUrl = entry.ThumbnailUrl,
                    WebUrl = entry.WebUrl, YtUrl = "https://www.youtube.com/watch?v=" + entry.VideoId
                };
            if (video == null || string.IsNullOrWhiteSpace(video.Id)) return;
            IsEnabled = false;
            try
            {
                var playlists = await App.LibraryService.GetPlaylistsAsync();
                var dialog = new Window
                {
                    Width = 420, SizeToContent = SizeToContent.Height,
                    ResizeMode = ResizeMode.NoResize, Owner = Window.GetWindow(this),
                    WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false
                };
                LocalizationService.Instance.SetText(dialog, Window.TitleProperty, "Add to playlist");
                dialog.SetResourceReference(BackgroundProperty, "SystemControlPageBackgroundChromeLowBrush");
                dialog.SetResourceReference(ForegroundProperty, "SystemControlForegroundBaseHighBrush");
                var panel = new StackPanel { Margin = new Thickness(20) };
                panel.Children.Add(new TextBlock { Text = video.Title, TextWrapping = TextWrapping.Wrap });
                var chooseLabel = new TextBlock { Margin = new Thickness(0, 12, 0, 4) };
                LocalizationService.Instance.SetText(chooseLabel, TextBlock.TextProperty, "Choose a playlist");
                panel.Children.Add(chooseLabel);
                var choices = new ComboBox { ItemsSource = playlists, DisplayMemberPath = "Title", SelectedIndex = playlists.Count > 0 ? 0 : -1 };
                panel.Children.Add(choices);
                var createLabel = new TextBlock { Margin = new Thickness(0, 12, 0, 4) };
                LocalizationService.Instance.SetText(createLabel, TextBlock.TextProperty, "Or create a new playlist");
                panel.Children.Add(createLabel);
                var name = new TextBox();
                panel.Children.Add(name);
                var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
                panel.Children.Add(status);
                var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                var add = new Button { IsDefault = true, MinWidth = 72 };
                var cancel = new Button { IsCancel = true, MinWidth = 72, Margin = new Thickness(8, 0, 0, 0) };
                LocalizationService.Instance.SetText(add, ContentControl.ContentProperty, "Add");
                buttons.Children.Add(add);
                LocalizationService.Instance.SetText(cancel, ContentControl.ContentProperty, "Cancel");
                buttons.Children.Add(cancel);
                panel.Children.Add(buttons);
                dialog.Content = panel;
                add.Click += async (sender, args) =>
                {
                    add.IsEnabled = false;
                    try
                    {
                        bool create = !string.IsNullOrWhiteSpace(name.Text);
                        Playlist playlist = create ? new Playlist { Title = name.Text.Trim() } : choices.SelectedItem as Playlist;
                        if (playlist == null) { LocalizationService.Instance.SetText(status, TextBlock.TextProperty, "Choose a playlist or enter a name."); return; }
                        var current = await App.LibraryService.GetPlaylistsAsync();
                        if (create && current.Any(p => string.Equals(p.Title, playlist.Title, StringComparison.OrdinalIgnoreCase)))
                        { LocalizationService.Instance.SetText(status, TextBlock.TextProperty, "That playlist already exists. Select it above."); return; }
                        if (!create)
                        {
                            playlist = current.FirstOrDefault(p => p.Id == playlist.Id);
                            if (playlist == null) { LocalizationService.Instance.SetText(status, TextBlock.TextProperty, "The playlist no longer exists."); return; }
                        }
                        playlist.VideoIds = playlist.VideoIds ?? new List<string>();
                        playlist.Videos = playlist.Videos ?? new List<Video>();
                        if (!playlist.VideoIds.Contains(video.Id)) playlist.VideoIds.Add(video.Id);
                        if (!playlist.Videos.Any(v => v.Id == video.Id)) playlist.Videos.Add(video);
                        if (create) await App.LibraryService.AddPlaylistAsync(playlist);
                        else await App.LibraryService.SavePlaylistAsync(playlist);
                        dialog.DialogResult = true;
                    }
                    catch (Exception ex) { status.Text = ex.Message; }
                    finally { add.IsEnabled = true; }
                };
                dialog.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, LocalizationService.Instance.Translate("Add to playlist"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally { IsEnabled = true; }
        }
    }
}
