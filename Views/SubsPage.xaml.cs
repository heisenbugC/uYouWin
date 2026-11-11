using uYouWin.Services.Localization;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using uYouWin.Models;
using uYouWin.Services.Cache;
using uYouWin.Services.YouTube;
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
    /// SubsPage.xaml 的互動邏輯
    /// </summary>
    public partial class SubsPage : Page
    {
        private readonly ObservableCollection<Subscription> _subscriptions = new ObservableCollection<Subscription>();
        private readonly HashSet<string> _unsubscribing = new HashSet<string>(StringComparer.Ordinal);
        private CancellationTokenSource _refreshCancellation;
        private bool _pageActive;

        public SubsPage()
        {
            InitializeComponent();
            SubscriptionsList.ItemsSource = _subscriptions;
            Loaded += async (s, e) => { _pageActive = true; await RefreshAsync(); };
            Unloaded += (s, e) => { _pageActive = false; CancelRefresh(); };
        }

        private void CancelRefresh()
        {
            var cancellation = _refreshCancellation;
            _refreshCancellation = null;
            cancellation?.Cancel();
            cancellation?.Dispose();
        }

        private async Task RefreshAsync()
        {
            CancelRefresh();
            var cancellation = new CancellationTokenSource();
            _refreshCancellation = cancellation;
            var token = cancellation.Token;
            try
            {
                var subscriptions = await App.LibraryService.GetSubscriptionsAsync();
                token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(_refreshCancellation, cancellation)) return;
                _subscriptions.Clear();
                foreach (var subscription in subscriptions) _subscriptions.Add(subscription);
                LocalizationService.Instance.SetText(StatusText, TextBlock.TextProperty, _subscriptions.Count == 0
                    ? "Subscribe from a channel page or import Takeout subscriptions in Settings." : "");
                _ = HydrateAvatarsAsync(_subscriptions, token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested && ReferenceEquals(_refreshCancellation, cancellation))
                    StatusText.Text = ex.Message;
            }
        }

        private async Task HydrateAvatarsAsync(ObservableCollection<Subscription> rows, CancellationToken token)
        {
            var attempted = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                await Task.Yield();
                for (int index = 0; index < rows.Count; index++)
                {
                    token.ThrowIfCancellationRequested();
                    var item = rows[index];
                    if (!string.IsNullOrWhiteSpace(item.ThumbnailUrl) || string.IsNullOrWhiteSpace(item.ChannelId) ||
                        !attempted.Add(item.ChannelId)) continue;
                    try
                    {
                        var channel = VisitedUrlCache.TryGetChannel(item.ChannelId);
                        if (string.IsNullOrWhiteSpace(channel?.ThumbnailUrl) && App.YouTubeApiService != null)
                        {
                            token.ThrowIfCancellationRequested();
                            channel = await App.YouTubeApiService.GetChannelAsync(item.ChannelId, token);
                            token.ThrowIfCancellationRequested();
                        }
                        if (string.IsNullOrWhiteSpace(channel?.ThumbnailUrl)) continue;
                        bool selected = (SubscriptionsList.SelectedItem as Subscription)?.ChannelId == item.ChannelId;
                        rows[index] = new Subscription
                        {
                            ChannelId = item.ChannelId, ChannelName = item.ChannelName,
                            ChannelUrl = item.ChannelUrl, ThumbnailUrl = channel.ThumbnailUrl
                        };
                        if (selected) SubscriptionsList.SelectedItem = rows[index];
                    }
                    catch (YouTubeApiKeyMissingException) { return; }
                    catch (YouTubeApiException ex) when (ex.StatusCode == 401 || ex.StatusCode == 403 || ex.StatusCode == 429) { return; }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception) { }
                }
            }
            catch (OperationCanceledException) { }
        }

        private void OpenChannel_Click(object sender, RoutedEventArgs e)
        {
            Subscription subscription;
            if (sender is Button button)
            {
                subscription = button.DataContext as Subscription;
            }
            else
            {
                if (e is MouseButtonEventArgs mouse && IsButtonSource(mouse.OriginalSource as DependencyObject)) return;
                subscription = SubscriptionsList.SelectedItem as Subscription;
            }
            if (subscription != null)
                NavigationService?.Navigate(new ChannelPage(subscription.ChannelId));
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

        private async void Unsubscribe_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.DataContext is Subscription subscription) ||
                string.IsNullOrWhiteSpace(subscription.ChannelId) || !_unsubscribing.Add(subscription.ChannelId)) return;
            button.IsEnabled = false;
            CancelRefresh();
            try
            {
                await App.LibraryService.RemoveSubscriptionAsync(subscription.ChannelId);
                CancelRefresh();
                if (_pageActive)
                {
                    var current = _subscriptions.FirstOrDefault(item => item.ChannelId == subscription.ChannelId);
                    if (current != null) _subscriptions.Remove(current);
                    if (_subscriptions.Count == 0)
                        LocalizationService.Instance.SetText(StatusText, TextBlock.TextProperty, "Subscribe from a channel page or import Takeout subscriptions in Settings.");
                }
            }
            catch (Exception ex) { if (_pageActive) StatusText.Text = ex.Message; }
            finally
            {
                _unsubscribing.Remove(subscription.ChannelId);
                button.IsEnabled = true;
                if (_pageActive && _unsubscribing.Count == 0 && _refreshCancellation == null)
                {
                    _refreshCancellation = new CancellationTokenSource();
                    _ = HydrateAvatarsAsync(_subscriptions, _refreshCancellation.Token);
                }
            }
        }
    }
}
