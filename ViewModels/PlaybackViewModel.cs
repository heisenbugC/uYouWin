using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using uYouWin.Models;
using uYouWin.Services.Cache;
using uYouWin.Services.Library;
using uYouWin.Services.Playback;

namespace uYouWin.ViewModels
{
    /// <summary>
    /// Central, application-wide view model wrapping <see cref="PlaybackService"/>.
    ///
    /// A single instance is owned by <see cref="App"/> and shared by
    /// <see cref="Views.MainWindow"/>'s bottom media bar and any open
    /// <see cref="Views.VideoPage"/>, so playback state (current video,
    /// position, play/pause, volume) stays consistent no matter which page
    /// is active and switching pages never stops the stream.
    /// </summary>
    public class PlaybackViewModel : ViewModelBase
    {
        private readonly PlaybackService _playbackService;
        private readonly DispatcherTimer _timer;

        private Video _currentVideo;
        private List<Video> _playlist;
        private int _playlistIndex = -1;

        private double _position;
        private double _duration;
        private bool _isPlaying;
        private double _volume = 1d;
        private bool _isOpening;
        private bool _isChangingQuality;
        private CancellationTokenSource _reconfigurationCancellation;
        private readonly SemaphoreSlim _openGate = new SemaphoreSlim(1, 1);
        private long _playbackGeneration;

        public bool IsOpening => _isOpening;
        public bool IsChangingQuality => _isChangingQuality;
        public int CurrentVideoQuality => _playbackService.CurrentVideoQuality;
        public int CurrentAudioQuality => _playbackService.CurrentAudioQuality;
        public bool IsSeeking => _playbackService.MediaPlayer?.IsSeeking == true;

        public PlaybackViewModel(PlaybackService playbackService)
        {
            _playbackService =
                playbackService ??
                throw new ArgumentNullException(nameof(playbackService));

            _timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            _timer.Tick += Timer_Tick;
            _timer.Start();
        }

        public VideoPlayerInterface Player => _playbackService.Player;

        public Video CurrentVideo
        {
            get => _currentVideo;
            private set => SetProperty(ref _currentVideo, value);
        }

        public List<Video> Playlist
        {
            get => _playlist;
            private set
            {
                if (SetProperty(ref _playlist, value))
                {
                    OnPropertyChanged(nameof(HasPrevious));
                    OnPropertyChanged(nameof(HasNext));
                }
            }
        }

        public int PlaylistIndex
        {
            get => _playlistIndex;
            private set
            {
                if (SetProperty(ref _playlistIndex, value))
                {
                    OnPropertyChanged(nameof(HasPrevious));
                    OnPropertyChanged(nameof(HasNext));
                }
            }
        }

        public double Position
        {
            get => _position;
            private set => SetProperty(ref _position, value);
        }

        public double Duration
        {
            get => _duration;
            private set => SetProperty(ref _duration, value);
        }

        public bool IsPlaying
        {
            get => _isPlaying;
            private set => SetProperty(ref _isPlaying, value);
        }

        public double Volume
        {
            get => _volume;
            set
            {
                if (SetProperty(ref _volume, value))
                {
                    if (Player != null)
                        Player.Volume = value;
                }
            }
        }

        public bool HasPrevious => Playlist != null && PlaylistIndex > 0;

        public bool HasNext =>
            Playlist != null && PlaylistIndex >= 0 && PlaylistIndex < Playlist.Count - 1;

        private static int FindPlaylistIndex(List<Video> playlist, Video video)
        {
            if (playlist == null || video == null)
                return -1;

            int index = playlist.FindIndex(item => ReferenceEquals(item, video));
            if (index >= 0 || string.IsNullOrEmpty(video.Id))
                return index;

            return playlist.FindIndex(item => item != null &&
                string.Equals(item.Id, video.Id, StringComparison.Ordinal));
        }

        internal bool TryAdoptPlaylistContext(Video video, List<Video> playlist)
        {
            if (video == null || playlist == null || _isOpening || !_openGate.Wait(0))
                return false;

            try
            {
                if (_isOpening || CurrentVideo == null || string.IsNullOrEmpty(video.Id) ||
                    !string.Equals(CurrentVideo.Id, video.Id, StringComparison.Ordinal))
                    return false;

                int index = FindPlaylistIndex(playlist, video);
                if (index < 0)
                    return false;

                Playlist = playlist;
                PlaylistIndex = index;
                OnPropertyChanged(nameof(HasPrevious));
                OnPropertyChanged(nameof(HasNext));
                return true;
            }
            finally
            {
                _openGate.Release();
            }
        }

        public async Task PlayAsync(Video video, List<Video> playlist = null)
        {
            if (video == null)
                throw new ArgumentNullException(nameof(video));

            long generation = Interlocked.Increment(ref _playbackGeneration);
            CancelReconfiguration();
            SetOpeningState(true, false);
            await _openGate.WaitAsync();
            if (generation != Interlocked.Read(ref _playbackGeneration))
            {
                _openGate.Release();
                throw new OperationCanceledException("Playback request was superseded.");
            }
            try
            {
                await _playbackService.PlayAsync(video);
                ThrowIfSuperseded(generation);
                Playlist = playlist;
                PlaylistIndex = FindPlaylistIndex(playlist, video);
                CurrentVideo = video;
                SubtitleCueLoader.Clear();
                Player.Volume = Volume;
                RefreshState();
                VisitedUrlCache.Save(video);
                ThrowIfSuperseded(generation);
                await App.LibraryService.AddHistoryEntryAsync(new HistoryEntry
                {
                    VideoId = video.Id,
                    Title = video.Title,
                    ChannelId = video.ChannelId,
                    ChannelTitle = video.ChannelTitle,
                    ThumbnailUrl = video.ThumbnailUrl,
                    WebUrl = video.YtUrl ?? video.WebUrl,
                    WatchedAt = DateTime.Now
                });
                ThrowIfSuperseded(generation);
            }
            catch (Exception ex)
            {
                if (generation != Interlocked.Read(ref _playbackGeneration))
                    throw new OperationCanceledException("Playback request was superseded.", ex);
                if (generation == Interlocked.Read(ref _playbackGeneration))
                {
                    CurrentVideo = _playbackService.CurrentVideo;
                    if (CurrentVideo == null)
                    {
                        Playlist = null;
                        PlaylistIndex = -1;
                    }
                    RefreshState();
                }
                throw;
            }
            finally
            {
                if (generation == Interlocked.Read(ref _playbackGeneration))
                {
                    SetOpeningState(false, false);
                    NotifyQuality();
                }
                _openGate.Release();
            }
        }

        public async Task PlayPreviousAsync()
        {
            if (!HasPrevious)
                return;

            await PlayAsync(Playlist[PlaylistIndex - 1], Playlist);
        }

        public async Task PlayNextAsync()
        {
            if (!HasNext)
                return;

            await PlayAsync(Playlist[PlaylistIndex + 1], Playlist);
        }

        public async Task PlayFromPlaylistAsync(Video video)
        {
            if (Playlist == null)
                return;

            int index = FindPlaylistIndex(Playlist, video);

            if (index < 0)
                return;

            await PlayAsync(video, Playlist);
        }

        public void TogglePlayPause()
        {
            if (Player == null || CurrentVideo == null || _isOpening)
                return;

            if (Player.IsPlaying)
            {
                _playbackService.Pause();
            }
            else
            {
                Player.Play();
            }

            RefreshState();
        }

        public void Stop()
        {
            Interlocked.Increment(ref _playbackGeneration);
            CancelReconfiguration();
            SetOpeningState(false, false);
            _playbackService.Stop();
            SubtitleCueLoader.Clear();

            CurrentVideo = null;
            Playlist = null;
            PlaylistIndex = -1;

            RefreshState();
            NotifyQuality();
        }

        public void Seek(double position)
        {
            if (CurrentVideo != null && !_isOpening && !double.IsNaN(position) && !double.IsInfinity(position))
            {
                _playbackService.Seek(Math.Max(0, Math.Min(Player.Duration, position)));
                RefreshState();
            }
        }

        public void SeekRelative(double deltaSeconds)
        {
            if (Player == null)
                return;

            double target = (_playbackService.MediaPlayer?.DisplayPosition ?? Player.Position) + deltaSeconds;

            target = Math.Max(0, Math.Min(Player.Duration, target));

            Seek(target);
        }

        public Task SetAudioLanguageAsync(string language)
        {
            return ReconfigureAsync(token => _playbackService.ChangeAudioLanguageAsync(language, token), false);
        }

        public Task SetPlaybackQualityAsync(int maxVideoHeight, int targetAudioBitrateKbps)
        {
            return ReconfigureAsync(token => _playbackService.ChangeQualityAsync(
                maxVideoHeight, targetAudioBitrateKbps, token), true);
        }

        private async Task ReconfigureAsync(Func<CancellationToken, Task> reconfigure, bool quality)
        {
            // A pending fresh-video open owns the context. A replacement can supersede a replacement.
            if (CurrentVideo == null || (_isOpening && _reconfigurationCancellation == null))
                return;
            long generation = Interlocked.Increment(ref _playbackGeneration);
            CancelReconfiguration();
            var operation = new CancellationTokenSource();
            _reconfigurationCancellation = operation;
            CancellationToken token = operation.Token;
            SetOpeningState(true, quality);
            bool gateEntered = false;
            try
            {
                await _openGate.WaitAsync(token);
                gateEntered = true;
                token.ThrowIfCancellationRequested();
                ThrowIfSuperseded(generation);
                await reconfigure(token);
                ThrowIfSuperseded(generation);
                Player.Volume = Volume;
                RefreshState();
            }
            catch (Exception ex)
            {
                if (generation != Interlocked.Read(ref _playbackGeneration))
                    throw new OperationCanceledException("Playback request was superseded.", ex);
                if (generation == Interlocked.Read(ref _playbackGeneration))
                {
                    CurrentVideo = _playbackService.CurrentVideo;
                    if (CurrentVideo == null)
                    {
                        Playlist = null;
                        PlaylistIndex = -1;
                    }
                    RefreshState();
                }
                throw;
            }
            finally
            {
                if (ReferenceEquals(_reconfigurationCancellation, operation))
                    _reconfigurationCancellation = null;
                if (generation == Interlocked.Read(ref _playbackGeneration))
                {
                    SetOpeningState(false, false);
                    NotifyQuality();
                }
                if (gateEntered)
                    _openGate.Release();
                operation.Dispose();
            }
        }

        private void CancelReconfiguration()
        {
            CancellationTokenSource operation = _reconfigurationCancellation;
            _reconfigurationCancellation = null;
            if (operation != null)
            {
                try { operation.Cancel(); }
                catch (ObjectDisposedException) { }
            }
        }

        private void SetOpeningState(bool opening, bool changingQuality)
        {
            _isOpening = opening;
            _isChangingQuality = changingQuality;
            OnPropertyChanged(nameof(IsOpening));
            OnPropertyChanged(nameof(IsChangingQuality));
        }

        private void NotifyQuality()
        {
            OnPropertyChanged(nameof(CurrentVideoQuality));
            OnPropertyChanged(nameof(CurrentAudioQuality));
        }

        private void ThrowIfSuperseded(long generation)
        {
            if (generation != Interlocked.Read(ref _playbackGeneration))
                throw new OperationCanceledException("Playback request was superseded.");
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            RefreshState();
        }

        private void RefreshState()
        {
            if (Player == null)
            {
                Position = 0;
                Duration = 0;
                IsPlaying = false;
                return;
            }

            Duration = Player.Duration;
            Position = _playbackService.MediaPlayer?.DisplayPosition ?? Player.Position;
            IsPlaying = Player.IsPlaying;
            OnPropertyChanged(nameof(IsSeeking));
        }
    }
}
