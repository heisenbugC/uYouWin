using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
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
using Microsoft.Win32;
using uYouWin.Models;
using uYouWin.Services.Archive;
using uYouWin.Services.Playback;
using uYouWin.Services.Preferences;
using uYouWin.Services.Localization;
using uYouWin.Services.YouTube;

namespace uYouWin.Views
{
    /// <summary>
    /// SettingsPage.xaml 的互動邏輯
    /// </summary>
    public partial class SettingsPage : Page
    {
        private readonly YouTubeApiSettings _settings;
        private bool _synchronizingLanguage = true;
        private readonly PlaybackSettings _playbackSettings;

        public SettingsPage()
        {
            InitializeComponent();

            _settings = YouTubeApiSettingsStore.Load();

            ProviderNameTextBox.Text = _settings.ProviderName;
            BaseUrlTextBox.Text = _settings.BaseUrl;
            ApiKeyPasswordBox.Password = _settings.ApiKey ?? string.Empty;
            EnabledCheckBox.IsOn = _settings.IsEnabled;

            RecommendationRegionTextBox.Text = AppPreferencesStore.Load().RecommendationRegion;

            _playbackSettings = PlaybackSettingsStore.Load();

            VideoQualityComboBox.SelectedValue = _playbackSettings.MaxVideoHeight.ToString();
            AudioQualityComboBox.SelectedValue = _playbackSettings.TargetAudioBitrateKbps.ToString();
            if (VideoQualityComboBox.SelectedIndex < 0) VideoQualityComboBox.SelectedIndex = 2;
            if (AudioQualityComboBox.SelectedIndex < 0) AudioQualityComboBox.SelectedIndex = 0;
            SynchronizeLanguageSelection();
            Loaded += (sender, args) => SynchronizeLanguageSelection();
        }

        private void SynchronizeLanguageSelection()
        {
            _synchronizingLanguage = true;
            try { AppLanguageComboBox.SelectedValue = LocalizationService.Instance.CurrentLanguage; }
            finally { _synchronizingLanguage = false; }
        }

        private void AppLanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingLanguage || !IsLoaded) return;
            string language = AppLanguageComboBox.SelectedValue as string;
            if (language == null || language == LocalizationService.Instance.CurrentLanguage) return;
            try
            {
                AppPreferencesStore.SaveLanguage(language);
                LocalizationService.Instance.ApplyLanguage(language);
                ShowSuccess(AppLanguageStatusTextBlock, "Display language saved.");
            }
            catch (Exception ex)
            {
                SynchronizeLanguageSelection();
                ShowError(AppLanguageStatusTextBlock, "Failed to save display language: {0}", ex.Message);
            }
        }

        private static void SetStatus(TextBlock textBlock, string source, params object[] arguments)
        {
            LocalizationService.Instance.SetText(textBlock, TextBlock.TextProperty, source, arguments);
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            _settings.ProviderName = ProviderNameTextBox.Text;
            _settings.BaseUrl = BaseUrlTextBox.Text;
            _settings.ApiKey = ApiKeyPasswordBox.Password;
            _settings.IsEnabled = EnabledCheckBox.IsOn == true;

            try
            {
                YouTubeApiSettingsStore.Save(_settings);
                AppPreferencesStore.SaveRecommendationRegion(RecommendationRegionTextBox.Text);

                App.RefreshYouTubeApiSettings();

                ShowSuccess(StatusTextBlock, "Settings saved.");
            }
            catch (Exception ex)
            {
                ShowError(StatusTextBlock, "Failed to save settings: {0}", ex.Message);
            }
        }

        private async void TestConnectionButton_Click(object sender, RoutedEventArgs e)
        {
            SetStatus(StatusTextBlock, "Testing connection...");

            var testSettings = new YouTubeApiSettings
            {
                ProviderName = ProviderNameTextBox.Text,
                BaseUrl = BaseUrlTextBox.Text,
                ApiKey = ApiKeyPasswordBox.Password,
                IsEnabled = true
            };

            try
            {
                using (var httpClient = new HttpClient())
                {
                    var client = new YouTubeApiClient(httpClient, testSettings, cacheEnabled: false);
                    var service = new YouTubeApiService(client);

                    var results = await service.GetPopularVideosAsync(
                        "US",
                        CancellationToken.None);

                    SetStatus(StatusTextBlock, "Connection succeeded. Received {0} result(s).", results.Count);

                    MessageBox.Show(
                        LocalizationService.Instance.Format("Successfully connected to \"{0}\".\n\nReceived {1} result(s) for a test search.", testSettings.ProviderName, results.Count),
                        LocalizationService.Instance.Translate("Test Connection"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
            }
            catch (YouTubeApiKeyMissingException)
            {
                SetStatus(StatusTextBlock, "Please enter an API key before testing the connection.");

                MessageBox.Show(
                    LocalizationService.Instance.Translate("Please enter an API key before testing the connection."),
                    LocalizationService.Instance.Translate("Test Connection"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            catch (YouTubeApiException ex)
            {
                SetStatus(StatusTextBlock, "Connection failed: {0}", ex.Message);

                MessageBox.Show(
                    LocalizationService.Instance.Format("Connection failed:\n\n{0}", ex.Message),
                    LocalizationService.Instance.Translate("Test Connection"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                SetStatus(StatusTextBlock, "Unexpected error: {0}", ex.Message);

                MessageBox.Show(
                    LocalizationService.Instance.Format("Unexpected error:\n\n{0}", ex.Message),
                    LocalizationService.Instance.Translate("Test Connection"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void SavePlaybackSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(VideoQualityComboBox.SelectedValue as string, out int maxHeight) || maxHeight < 0)
            {
                ShowError(PlaybackSettingsStatusTextBlock, "Maximum video height must be a positive number.");
                return;
            }

            if (!int.TryParse(AudioQualityComboBox.SelectedValue as string, out int bitrate) || bitrate <= 0)
            {
                ShowError(PlaybackSettingsStatusTextBlock, "Target audio bitrate must be a positive number.");
                return;
            }

            _playbackSettings.MaxVideoHeight = maxHeight;
            _playbackSettings.TargetAudioBitrateKbps = bitrate;


            try
            {
                PlaybackSettingsStore.Save(_playbackSettings);

                ShowSuccess(PlaybackSettingsStatusTextBlock, "Saved. Applies to the next video opened.");
            }
            catch (Exception ex)
            {
                ShowError(PlaybackSettingsStatusTextBlock, "Failed to save playback settings: {0}", ex.Message);
            }
        }

        private void ShowSuccess(TextBlock textBlock, string message)
        {
            SetStatus(textBlock, string.Empty);
            LocalizationService.Instance.SetText(SettingsSavedInfoBar, uYouWin.Controls.InfoBar.MessageProperty, message);
            SettingsSavedInfoBar.IsOpen = true;
        }

        private void ShowError(TextBlock textBlock, string message, params object[] arguments)
        {
            SettingsSavedInfoBar.IsOpen = false;
            SetStatus(textBlock, message, arguments);
            textBlock.Foreground = new SolidColorBrush(Colors.Red);
        }

        private void SettingsPage_Unloaded(object sender, RoutedEventArgs e)
        {
            SettingsSavedInfoBar.IsOpen = false;
        }

        private async void ImportSubscriptions_Click(object sender, RoutedEventArgs e)
        {
            string path = PickArchiveFile();

            if (path == null)
                return;

            SetStatus(ArchiveImportStatusTextBlock, "Importing subscriptions...");

            try
            {
                var importer = new GoogleTakeoutImporter();

                var items = await Task.Run(() => importer.ImportSubscriptionsAsync(path, CancellationToken.None));
                if (items.Count == 0)
                {
                    SetStatus(ArchiveImportStatusTextBlock, "No subscription records found. Select a subscriptions CSV.");
                    return;
                }
                await App.LibraryService.ImportSubscriptionsAsync(items);
                SetStatus(ArchiveImportStatusTextBlock, "Processed {0} subscriptions.", items.Count);
            }
            catch (Exception ex)
            {
                SetStatus(ArchiveImportStatusTextBlock, "Failed to import subscriptions: {0}", ex.Message);
            }

            await Task.CompletedTask;
        }

        private async void ImportHistory_Click(object sender, RoutedEventArgs e)
        {
            string path = PickArchiveFile();

            if (path == null)
                return;

            try
            {
                var items = await Task.Run(() => new GoogleTakeoutImporter().ImportHistoryAsync(path, CancellationToken.None));
                if (items.Count == 0)
                {
                    SetStatus(ArchiveImportStatusTextBlock, "No watch records found. Select a watch-history CSV.");
                    return;
                }
                await App.LibraryService.ImportHistoryAsync(items);
                SetStatus(ArchiveImportStatusTextBlock, "Processed {0} watch-history entries.", items.Count);
            }
            catch (Exception ex) { SetStatus(ArchiveImportStatusTextBlock, "Import failed: {0}", ex.Message); }
        }

        private async void ImportPlaylists_Click(object sender, RoutedEventArgs e)
        {
            string path = PickArchiveFile();

            if (path == null)
                return;

            try
            {
                var items = await Task.Run(() => new GoogleTakeoutImporter().ImportPlaylistsAsync(path, CancellationToken.None));
                if (items.Count == 0)
                {
                    SetStatus(ArchiveImportStatusTextBlock, "No playlist videos found. Select a playlist videos CSV.");
                    return;
                }
                await App.LibraryService.ImportPlaylistsAsync(items);
                SetStatus(ArchiveImportStatusTextBlock, "Processed {0} playlists.", items.Count);
            }
            catch (Exception ex) { SetStatus(ArchiveImportStatusTextBlock, "Import failed: {0}", ex.Message); }
        }

        private async void ImportSearchHistory_Click(object sender, RoutedEventArgs e)
        {
            string path = PickArchiveFile();

            if (path == null)
                return;

            try
            {
                var items = await Task.Run(() => new GoogleTakeoutImporter().ImportSearchHistoryAsync(path, CancellationToken.None));
                if (items.Count == 0)
                {
                    SetStatus(ArchiveImportStatusTextBlock, "No search records found. Select a search-history CSV.");
                    return;
                }
                await App.LibraryService.ImportSearchHistoryAsync(items);
                SetStatus(ArchiveImportStatusTextBlock, "Processed {0} search-history entries.", items.Count);
            }
            catch (Exception ex) { SetStatus(ArchiveImportStatusTextBlock, "Import failed: {0}", ex.Message); }
        }

        private string PickArchiveFile()
        {
            var dialog = new OpenFileDialog
            {
                Filter = LocalizationService.Instance.Translate("Takeout CSV files (*.csv)") + "|*.csv",
                Title = LocalizationService.Instance.Translate("Select an archive export file")
            };

            bool? result = dialog.ShowDialog();

            return result == true ? dialog.FileName : null;
        }
    }
}
