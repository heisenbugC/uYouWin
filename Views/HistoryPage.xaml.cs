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
    /// HistoryPage.xaml 的互動邏輯
    /// </summary>
    public partial class HistoryPage : Page
    {
        private List<Models.HistoryEntry> _watchHistory = new List<Models.HistoryEntry>();
        private List<Models.SearchHistoryEntry> _searchHistory = new List<Models.SearchHistoryEntry>();

        public HistoryPage()
        {
            InitializeComponent();
            Loaded += async (s, e) =>
            {
                try
                {
                    var history = await App.LibraryService.GetHistoryAsync();
                    foreach (var entry in history)
                        entry.ThumbnailUrl = GetHistoryThumbnailUrl(entry);
                    _watchHistory = history.ToList();
                    _searchHistory = (await App.LibraryService.GetSearchHistoryAsync()).ToList();
                    ApplyHistorySort();
                    LocalizationService.Instance.SetText(StatusText, TextBlock.TextProperty, WatchList.Items.Count == 0 ? "No watch history yet." : "Double-click an entry to open it.");
                }
                catch (Exception ex) { StatusText.Text = ex.Message; }
            };
        }

        private void HistorySortComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (HistorySortComboBox == null || WatchList == null || SearchList == null)
                return;
            ApplyHistorySort();
        }

        private void ApplyHistorySort()
        {
            if (HistorySortComboBox == null || WatchList == null || SearchList == null)
                return;

            var selectedWatch = WatchList.SelectedItem;
            var selectedSearch = SearchList.SelectedItem;
            var mode = HistorySortComboBox.SelectedValue as string;
            IEnumerable<Models.HistoryEntry> watch;
            IEnumerable<Models.SearchHistoryEntry> search;
            switch (mode)
            {
                case "oldest":
                    watch = _watchHistory.OrderBy(entry => entry.WatchedAt);
                    search = _searchHistory.OrderBy(entry => entry.SearchedAt);
                    break;
                case "title-asc":
                    watch = _watchHistory.OrderBy(entry => entry.Title ?? string.Empty, StringComparer.CurrentCultureIgnoreCase);
                    search = _searchHistory.OrderBy(entry => entry.Query ?? string.Empty, StringComparer.CurrentCultureIgnoreCase);
                    break;
                case "title-desc":
                    watch = _watchHistory.OrderByDescending(entry => entry.Title ?? string.Empty, StringComparer.CurrentCultureIgnoreCase);
                    search = _searchHistory.OrderByDescending(entry => entry.Query ?? string.Empty, StringComparer.CurrentCultureIgnoreCase);
                    break;
                default:
                    watch = _watchHistory.OrderByDescending(entry => entry.WatchedAt);
                    search = _searchHistory.OrderByDescending(entry => entry.SearchedAt);
                    break;
            }
            WatchList.ItemsSource = watch.ToList();
            SearchList.ItemsSource = search.ToList();
            WatchList.SelectedItem = selectedWatch;
            SearchList.SelectedItem = selectedSearch;
        }

        private static string GetHistoryThumbnailUrl(Models.HistoryEntry entry)
        {
            if (entry == null) return null;
            if (!string.IsNullOrWhiteSpace(entry.ThumbnailUrl)) return entry.ThumbnailUrl;
            string id = entry.VideoId;
            if (id == null || id.Length != 11 || !id.All(c =>
                (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                (c >= '0' && c <= '9') || c == '_' || c == '-')) return null;
            return "https://i.ytimg.com/vi/" + Uri.EscapeDataString(id) + "/mqdefault.jpg";
        }

        private async void WatchList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!(WatchList.SelectedItem is Models.HistoryEntry entry))
                return;
            try
            {
                Models.Video video = Services.Cache.VisitedUrlCache.TryGet(entry.VideoId) ??
                    await App.YouTubeApiService.GetVideoAsync(entry.VideoId, System.Threading.CancellationToken.None);
                if (video != null)
                    NavigationService?.Navigate(new VideoPage(video));
                else
                    LocalizationService.Instance.SetText(StatusText, TextBlock.TextProperty, "This video is unavailable.");
            }
            catch (Exception ex) { StatusText.Text = ex.Message; }
        }

        private void SearchList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (SearchList.SelectedItem is Models.SearchHistoryEntry entry)
                NavigationService?.Navigate(new HomePage(entry.Query));
        }
    }
}
