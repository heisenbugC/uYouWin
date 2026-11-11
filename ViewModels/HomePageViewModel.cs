using System.ComponentModel;
using System.Windows;
using uYouWin.Services.Localization;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using uYouWin.Models;
using uYouWin.Services.Preferences;
using uYouWin.Services.YouTube;

namespace uYouWin.ViewModels
{
    /// <summary>
    /// Backing view model for <see cref="Views.HomePage"/>. Owns the
    /// subscription/category/search-results list and the commands used to
    /// refresh or search for videos.
    /// </summary>
    public class HomePageViewModel : ViewModelBase
    {
        private readonly List<Tuple<string, object[]>> _headerParts =
            new List<Tuple<string, object[]>> { Tuple.Create("My Subscriptions", new object[0]) };
        private bool _isBusy;
        private bool _isShowingSearchResults;
        private string _query;
        private string _nextPageToken;
        private string _recommendationRegion;
        private string _selectedCategoryId;
        private string _feedTitle = "My Subscriptions";
        private bool _isShowingSubscriptions = true;
        private List<SubscriptionCursor> _subscriptionChannels = new List<SubscriptionCursor>();
        private int _subscriptionCount;
        private int _loadedSubscriptionCount;
        private CancellationTokenSource _loadCancellation;
        private long _loadGeneration;
        public bool HasMoreResults => !IsBusy && (_isShowingSubscriptions
            ? _subscriptionChannels.Count > 0
            : !string.IsNullOrEmpty(_nextPageToken));

        private sealed class SubscriptionCursor
        {
            public string ChannelId;
            public string NextPageToken;
            public bool HasLoaded;
            public HashSet<string> CompletedTokens = new HashSet<string>(StringComparer.Ordinal);

            public SubscriptionCursor Copy()
            {
                return new SubscriptionCursor
                {
                    ChannelId = ChannelId,
                    NextPageToken = NextPageToken,
                    HasLoaded = HasLoaded,
                    CompletedTokens = new HashSet<string>(CompletedTokens, StringComparer.Ordinal)
                };
            }
        }

        public string SelectedCategoryId
        {
            get => _selectedCategoryId;
            private set => SetProperty(ref _selectedCategoryId, value);
        }

        public ObservableCollection<Video> Videos { get; } =
            new ObservableCollection<Video>();

        public string HeaderText
        {
            get => string.Concat(_headerParts.Select(part => LocalizationService.Instance.Format(part.Item1, part.Item2)));
            private set => SetHeader(value);
        }

        private void SetHeader(string source, params object[] arguments)
        {
            _headerParts.Clear();
            _headerParts.Add(Tuple.Create(source, arguments));
            OnPropertyChanged(nameof(HeaderText));
        }

        private void AppendHeader(string source, params object[] arguments)
        {
            _headerParts.Add(Tuple.Create(source, arguments));
            OnPropertyChanged(nameof(HeaderText));
        }

        private void LanguageChanged(object sender, PropertyChangedEventArgs e)
        {
            OnPropertyChanged(nameof(HeaderText));
        }

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                SetProperty(ref _isBusy, value);
                OnPropertyChanged(nameof(HasMoreResults));
                RefreshCommand?.RaiseCanExecuteChanged();
            }
        }

        public RelayCommand RefreshCommand { get; }

        public HomePageViewModel()
        {
            PropertyChangedEventManager.AddHandler(LocalizationService.Instance, LanguageChanged,
                nameof(LocalizationService.CurrentLanguage));
            RefreshCommand = new RelayCommand(
                async () => await RefreshAsync(),
                () => !IsBusy);
        }

        public Task InitializeAsync()
        {
            return LoadSubscriptionsAsync();
        }

        private async Task RefreshAsync()
        {
            try
            {
                if (_isShowingSubscriptions)
                    await LoadSubscriptionsAsync();
                else if (_isShowingSearchResults)
                    await SearchAsync(_query);
                else
                    await LoadFeedAsync(SelectedCategoryId, _feedTitle);
            }
            catch (Exception ex)
            {
                SetHeader("Failed to load: {0}", ex.Message);
            }
        }

        public Task LoadRecommendationsAsync()
        {
            return LoadFeedAsync(null, "Recommendations");
        }

        public Task LoadCategoryAsync(string categoryId, string categoryTitle)
        {
            string normalizedId = string.IsNullOrWhiteSpace(categoryId) ? null : categoryId.Trim();
            string title = string.IsNullOrWhiteSpace(categoryTitle) ? "Trending" : categoryTitle.Trim();
            return LoadFeedAsync(normalizedId, title);
        }

        public void CancelPendingLoad()
        {
            CancellationTokenSource cancellation = _loadCancellation;
            _loadCancellation = null;
            ++_loadGeneration;
            CancelLoad(cancellation);
            // Continuation tokens are only consumed after a successful append.
            IsBusy = false;
        }

        private Task LoadFeedAsync(string categoryId, string title)
        {
            _isShowingSubscriptions = false;
            _isShowingSearchResults = false;
            SelectedCategoryId = categoryId;
            _feedTitle = title;
            return RunLoadAsync(title, async token =>
            {
                AppPreferences preferences = AppPreferencesStore.Load();
                _recommendationRegion = preferences.RecommendationRegion;
                return await App.YouTubeApiService.GetPopularVideosPageAsync(
                    _recommendationRegion, categoryId, null, token);
            });
        }

        public async Task SearchAsync(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                await LoadSubscriptionsAsync();
                return;
            }

            _isShowingSubscriptions = false;
            _isShowingSearchResults = true;
            SelectedCategoryId = null;
            _query = query.Trim();
            string requestedQuery = _query;
            await RunLoadAsync("Search results", async token =>
            {
                var page = await App.YouTubeApiService.SearchPageAsync(requestedQuery, null, token);
                token.ThrowIfCancellationRequested();
                await App.LibraryService.AddSearchHistoryAsync(requestedQuery);
                return page;
            });
        }

        public async Task LoadMoreAsync()
        {
            if (!HasMoreResults) return;
            if (_isShowingSubscriptions)
            {
                await LoadSubscriptionBatchAsync(false);
                return;
            }
            long generation;
            CancellationTokenSource cancellation = BeginLoad(out generation);
            string requestedToken = _nextPageToken;
            bool isSearch = _isShowingSearchResults;
            string query = _query;
            string region = _recommendationRegion;
            string categoryId = SelectedCategoryId;
            string title = isSearch ? "Search results" : _feedTitle;
            IsBusy = true;
            try
            {
                var page = isSearch
                    ? await App.YouTubeApiService.SearchPageAsync(query, requestedToken, cancellation.Token)
                    : await App.YouTubeApiService.GetPopularVideosPageAsync(region, categoryId, requestedToken, cancellation.Token);
                if (!IsCurrentLoad(generation, cancellation)) return;
                var seenIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (Video video in Videos)
                    if (video != null) seenIds.Add(video.Id);
                foreach (Video video in page.Videos)
                    if (video != null && seenIds.Add(video.Id))
                        Videos.Add(video);
                _nextPageToken = page.NextPageToken == requestedToken ? null : page.NextPageToken;
                HeaderText = title;
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (IsCurrentLoad(generation, cancellation))
                    SetHeader("Could not load more: {0}", ex.Message);
            }
            finally { FinishLoad(generation, cancellation); }
        }

        public Task LoadSubscriptionsAsync()
        {
            return LoadSubscriptionBatchAsync(true);
        }

        private async Task LoadSubscriptionBatchAsync(bool refresh)
        {
            // A continuation owns the current snapshot; explicit refresh may replace it.
            if (!refresh && (IsBusy || !_isShowingSubscriptions)) return;
            long generation;
            CancellationTokenSource cancellation = BeginLoad(out generation);
            _isShowingSubscriptions = true;
            _isShowingSearchResults = false;
            SelectedCategoryId = null;
            _feedTitle = "My Subscriptions";
            _nextPageToken = null;
            IsBusy = true;
            if (refresh)
            {
                Videos.Clear();
                _subscriptionChannels = new List<SubscriptionCursor>();
                _subscriptionCount = 0;
                _loadedSubscriptionCount = 0;
            }
            HeaderText = "My Subscriptions — Loading uploads…";

            try
            {
                List<SubscriptionCursor> pending;
                int channelCount = _subscriptionCount;
                int loadedCount = _loadedSubscriptionCount;
                if (refresh)
                {
                    var subscriptions = await App.LibraryService.GetSubscriptionsAsync();
                    if (!IsCurrentLoad(generation, cancellation)) return;
                    pending = (subscriptions ?? new List<Subscription>())
                        .Where(subscription => subscription != null && !string.IsNullOrWhiteSpace(subscription.ChannelId))
                        .Select(subscription => subscription.ChannelId.Trim())
                        .Distinct(StringComparer.Ordinal)
                        .OrderBy(id => id, StringComparer.Ordinal)
                        .Select(id => new SubscriptionCursor { ChannelId = id })
                        .ToList();
                    channelCount = pending.Count;
                }
                else
                {
                    pending = _subscriptionChannels.Select(cursor => cursor.Copy()).ToList();
                }

                var rows = new Dictionary<string, Video>(StringComparer.Ordinal);
                foreach (Video video in Videos)
                    if (video != null && !string.IsNullOrWhiteSpace(video.Id) && !rows.ContainsKey(video.Id))
                        rows.Add(video.Id, video);

                int failures = 0;
                string failureMessage = null;
                bool missingKey = false;
                if (pending.Count > 0)
                {
                    missingKey = !YouTubeApiSettingsStore.Load().HasApiKey;
                    // Select the whole batch before requeueing so each source is attempted once.
                    var batch = pending.Take(5).ToList();
                    foreach (SubscriptionCursor cursor in batch)
                    {
                        if (missingKey) break;
                        cancellation.Token.ThrowIfCancellationRequested();
                        string requestedToken = cursor.NextPageToken;
                        try
                        {
                            var page = await App.YouTubeApiService.GetChannelVideosPageAsync(
                                cursor.ChannelId, requestedToken, cancellation.Token);
                            if (!IsCurrentLoad(generation, cancellation)) return;
                            if (page == null) throw new InvalidOperationException("The channel returned no upload page.");
                            if (page.Videos != null)
                                foreach (Video video in page.Videos)
                                    if (video != null && !string.IsNullOrWhiteSpace(video.Id) && !rows.ContainsKey(video.Id))
                                        rows.Add(video.Id, video);
                            if (!cursor.HasLoaded)
                            {
                                cursor.HasLoaded = true;
                                loadedCount++;
                            }
                            cursor.CompletedTokens.Add(requestedToken ?? string.Empty);
                            string nextToken = page.NextPageToken;
                            pending.Remove(cursor);
                            if (!string.IsNullOrEmpty(nextToken) && !cursor.CompletedTokens.Contains(nextToken))
                            {
                                cursor.NextPageToken = nextToken;
                                pending.Add(cursor);
                            }
                        }
                        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { throw; }
                        catch (YouTubeApiKeyMissingException)
                        {
                            missingKey = true;
                            break;
                        }
                        catch (Exception ex)
                        {
                            if (!IsCurrentLoad(generation, cancellation)) return;
                            failures++;
                            failureMessage = ex.Message;
                            pending.Remove(cursor);
                            pending.Add(cursor);
                        }
                    }
                }

                if (!IsCurrentLoad(generation, cancellation)) return;
                _subscriptionChannels = pending;
                _subscriptionCount = channelCount;
                _loadedSubscriptionCount = loadedCount;
                Videos.Clear();
                foreach (Video video in rows.Values.OrderByDescending(video => video.PublishedAt)
                    .ThenBy(video => video.Id, StringComparer.Ordinal))
                    Videos.Add(video);

                if (channelCount == 0)
                    HeaderText = "My Subscriptions — Subscribe to channels to see their uploads here.";
                else if (missingKey)
                    SetHeader("My Subscriptions — Configure a YouTube API key in Settings to load uploads. Newest among loaded uploads; loaded {0} of {1} channels. Load more includes additional channels or older pages.", loadedCount, channelCount);
                else
                {
                    SetHeader("My Subscriptions — Newest among loaded uploads. Loaded {0} of {1} channels.", loadedCount, channelCount);
                    if (Videos.Count == 0 && pending.Count == 0)
                        AppendHeader(" No uploads found in your subscribed channels.");
                    if (pending.Count > 0)
                        AppendHeader(" Load more includes additional channels or older pages.");
                    if (failures > 0)
                        AppendHeader(" Could not load {0} channel(s); Load more retries them. {1}", failures, failureMessage);
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (IsCurrentLoad(generation, cancellation))
                    SetHeader("My Subscriptions — Failed to load: {0}", ex.Message);
            }
            finally { FinishLoad(generation, cancellation); }
        }

        private async Task RunLoadAsync(
            string title,
            Func<CancellationToken, Task<VideoSearchPage>> loader)
        {
            long generation;
            CancellationTokenSource cancellation = BeginLoad(out generation);
            _nextPageToken = null;
            HeaderText = title;
            IsBusy = true;

            try
            {
                var page = await loader(cancellation.Token);
                if (!IsCurrentLoad(generation, cancellation)) return;

                Videos.Clear();

                var seenIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (Video video in page.Videos)
                {
                    if (video != null && seenIds.Add(video.Id))
                        Videos.Add(video);
                }
                _nextPageToken = page.NextPageToken;
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (YouTubeApiKeyMissingException)
            {
                if (!IsCurrentLoad(generation, cancellation)) return;
                Videos.Clear();
                HeaderText = title;
                AppendHeader(" (no API key configured)");
            }
            catch (Exception ex)
            {
                if (!IsCurrentLoad(generation, cancellation)) return;
                Videos.Clear();
                SetHeader("Failed to load: {0}", ex.Message);
            }
            finally
            {
                FinishLoad(generation, cancellation);
            }
        }

        private CancellationTokenSource BeginLoad(out long generation)
        {
            CancellationTokenSource previous = _loadCancellation;
            var cancellation = new CancellationTokenSource();
            _loadCancellation = cancellation;
            generation = ++_loadGeneration;
            // The request owning the previous source disposes it in its finally block.
            CancelLoad(previous);
            return cancellation;
        }

        private static void CancelLoad(CancellationTokenSource cancellation)
        {
            try { cancellation?.Cancel(); }
            catch (ObjectDisposedException)
            {
                // A completed request may already have disposed its own source.
            }
        }

        private bool IsCurrentLoad(long generation, CancellationTokenSource cancellation)
        {
            return generation == _loadGeneration &&
                ReferenceEquals(cancellation, _loadCancellation) &&
                !cancellation.IsCancellationRequested;
        }

        private void FinishLoad(long generation, CancellationTokenSource cancellation)
        {
            if (IsCurrentLoad(generation, cancellation))
            {
                _loadCancellation = null;
                IsBusy = false;
            }
            cancellation.Dispose();
        }
    }
}
