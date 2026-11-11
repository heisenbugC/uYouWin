using uYouWin.Services.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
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
using uYouWin.Models;
using uYouWin.Services.YouTube;
using uYouWin.ViewModels;

namespace uYouWin.Views
{
    /// <summary>
    /// HomePage.xaml 的互動邏輯
    /// </summary>
    public partial class HomePage : Page
    {
        private readonly HomePageViewModel _viewModel;
        private bool _initialized;
        private bool _everLoaded;
        private bool _suppressTabSelection;
        private string _initialQuery;

        public HomePage()
        {
            InitializeComponent();

            _viewModel = new HomePageViewModel();
            DataContext = _viewModel;
            _viewModel.Videos.CollectionChanged += (s, e) =>
                ResultsListBox.ItemsSource = _viewModel.Videos;

            ResultsListBox.ItemsSource = _viewModel.Videos;

            Loaded += HomePage_Loaded;
            Unloaded += (s, e) => { _viewModel.CancelPendingLoad(); _initialized = false; };
        }

        public HomePage(string query) : this()
        {
            _initialQuery = query;
            QueryTextBox.Text = query;
        }

        private async void LoadMore_Click(object sender, RoutedEventArgs e)
        {
            await _viewModel.LoadMoreAsync();

        }

        private async void HomePage_Loaded(object sender, RoutedEventArgs e)
        {
            if (_initialized) return;
            _initialized = true;
            if (_everLoaded)
            {
                if (_viewModel.RefreshCommand.CanExecute(null)) _viewModel.RefreshCommand.Execute(null);
                return;
            }
            _everLoaded = true;
            if (!string.IsNullOrWhiteSpace(_initialQuery))
                await RunSearchAsync();
            else
                await _viewModel.InitializeAsync();
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel.RefreshCommand.CanExecute(null)) _viewModel.RefreshCommand.Execute(null);
        }

        private async void CategoryTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_initialized || _suppressTabSelection || e.Source != CategoryTabs || !(CategoryTabs.SelectedItem is TabItem selected)) return;
            if (string.Equals((string)selected.Tag, "subscriptions", StringComparison.Ordinal))
                await _viewModel.LoadSubscriptionsAsync();
            else
                await _viewModel.LoadCategoryAsync((string)selected.Tag, CategorySource((string)selected.Tag));
        }

        private static string CategorySource(string tag)
        {
            switch (tag)
            {
                case "10": return "Music";
                case "20": return "Gaming";
                case "25": return "News";
                case "17": return "Sports";
                default: return "Trending";
            }
        }

        private async void SearchButton_Click(object sender, RoutedEventArgs e)
        {
            await RunSearchAsync();
        }

        private async void QueryTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                await RunSearchAsync();
            }
        }

        private async Task RunSearchAsync()
        {
            string query = QueryTextBox.Text;

            try
            {
                if (string.IsNullOrWhiteSpace(query))
                {
                    _suppressTabSelection = true;
                    try { CategoryTabs.SelectedIndex = 0; }
                    finally { _suppressTabSelection = false; }
                    await _viewModel.SearchAsync(query);
                    return;
                }

                string videoId = Services.Cache.VisitedUrlCache.VideoIdFromUrl(query);
                if (videoId != null)
                {
                    var video = Services.Cache.VisitedUrlCache.TryGet(videoId) ??
                        await App.YouTubeApiService.GetVideoAsync(videoId, CancellationToken.None);
                    if (video == null)
                        throw new InvalidOperationException(LocalizationService.Instance.Translate("Video unavailable."));
                    NavigationService?.Navigate(new VideoPage(video));
                    return;
                }
                CategoryTabs.SelectedIndex = -1;
                await _viewModel.SearchAsync(query);


            }
            catch (YouTubeApiKeyMissingException)
            {
                MessageBox.Show(
                    LocalizationService.Instance.Translate("No YouTube API key has been configured. Please add one on the Settings page to search for videos."),
                    LocalizationService.Instance.Translate("API key required"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (YouTubeApiException ex)
            {
                MessageBox.Show(
                    LocalizationService.Instance.Format("YouTube API request failed:\n{0}", ex.Message),
                    LocalizationService.Instance.Translate("Search error"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    LocalizationService.Instance.Format("Unexpected error while searching:\n{0}", ex.Message),
                    LocalizationService.Instance.Translate("Error"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void ResultsListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (IsButtonSource(e.OriginalSource as DependencyObject)) return;

            if (!(ResultsListBox.SelectedItem is Video video))
                return;

            if (NavigationService == null)
            {
                MessageBox.Show(
                    LocalizationService.Instance.Translate("HomePage is not hosted in a navigable frame."),
                    LocalizationService.Instance.Translate("Playback"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                return;
            }

            NavigationService.Navigate(
                new VideoPage(video));
        }

        private void ChannelButton_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            var video = (sender as Button)?.DataContext as Video;
            if (video == null || string.IsNullOrWhiteSpace(video.ChannelId)) return;
            NavigationService?.Navigate(new ChannelPage(video.ChannelId));
        }

        private static bool IsButtonSource(DependencyObject source)
        {
            while (source != null)
            {
                if (source is System.Windows.Controls.Primitives.ButtonBase) return true;
                if (source is Visual || source is System.Windows.Media.Media3D.Visual3D)
                    source = VisualTreeHelper.GetParent(source);
                else if (source is FrameworkContentElement content)
                    source = content.Parent;
                else
                    source = LogicalTreeHelper.GetParent(source);
            }
            return false;
        }
    }

}
