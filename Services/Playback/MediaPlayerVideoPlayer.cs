using System;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Core;
using Windows.Media.Playback;
using uYouWin.Models;

namespace uYouWin.Services.Playback
{
    public sealed class MediaPlayerVideoPlayer :
        VideoPlayerInterface
    {
        private MediaSource _mediaSource;

        private YouTubeMediaStreamSource
            _streamSource;

        private bool _disposed;
        private bool _isPlaybackRequested;
        public bool IsPlaybackRequested => _isPlaybackRequested;
        private readonly object _seekLock = new object();
        private double? _queuedSeek;
        private double _seekTarget;
        private bool _isSeeking;

        public bool IsSeeking { get { lock (_seekLock) return _isSeeking; } }
        public double DisplayPosition { get { lock (_seekLock) return _queuedSeek ?? (_isSeeking ? _seekTarget : Position); } }

        public MediaPlayer Player
        {
            get;
        }

        public object NativePlayer
        {
            get
            {
                return Player;
            }
        }

        public MediaPlayerVideoPlayer()
        {
            Player =
                new MediaPlayer();
            Player.AutoPlay = false;

            Player.AudioCategory =
                MediaPlayerAudioCategory.Movie;
            Player.PlaybackSession.SeekCompleted += PlaybackSession_SeekCompleted;
            Player.MediaFailed += Player_MediaFailed;
        }

        public async Task OpenAsync(
            PlaybackResource resource,
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();

            if (resource == null)
                throw new ArgumentNullException(
                    nameof(resource));

            CloseSource();

            var streamSource =
                await YouTubeMediaStreamSource.CreateAsync(
                    resource,
                    cancellationToken);
            if (cancellationToken.IsCancellationRequested || _disposed)
            {
                streamSource.Dispose();
                cancellationToken.ThrowIfCancellationRequested();
                ThrowIfDisposed();
            }
            _streamSource = streamSource;

            var opened = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Windows.Foundation.TypedEventHandler<MediaPlayer, object> onOpened = (s, e) => opened.TrySetResult(true);
            Windows.Foundation.TypedEventHandler<MediaPlayer, MediaPlayerFailedEventArgs> onFailed =
                (s, e) => opened.TrySetException(new InvalidOperationException(e.ErrorMessage));
            Player.MediaOpened += onOpened;
            Player.MediaFailed += onFailed;
            try
            {
                _mediaSource = MediaSource.CreateFromMediaStreamSource(_streamSource.Source);
                using (cancellationToken.Register(() => opened.TrySetCanceled()))
                {
                    Player.Source = _mediaSource;
                    await opened.Task;
                }
            }
            catch
            {
                CloseSource();
                throw;
            }
            finally
            {
                Player.MediaOpened -= onOpened;
                Player.MediaFailed -= onFailed;
            }
        }

        public void Play()
        {
            ThrowIfDisposed();
            Player.Play();
            _isPlaybackRequested = true;
        }

        public void Pause()
        {
            ThrowIfDisposed();

            Player.Pause();
            _isPlaybackRequested = false;
        }

        public void Stop()
        {
            ThrowIfDisposed();

            Player.Pause();
            CloseSource();
        }

        public void Seek(
            double position)
        {
            ThrowIfDisposed();

            if (double.IsNaN(position) || double.IsInfinity(position) || Player.Source == null)
                return;
            position = Math.Max(0, Math.Min(Duration, position));
            lock (_seekLock)
            {
                if (_isSeeking)
                {
                    // Keep only the latest intent while Media Foundation finishes the current seek.
                    _queuedSeek = position;
                    return;
                }
                BeginSeek(position);
            }
        }

        private void BeginSeek(double position)
        {
            if (Math.Abs(Position - position) < 0.05)
                return;
            _seekTarget = position;
            _isSeeking = true;
            try { Player.PlaybackSession.Position = TimeSpan.FromSeconds(position); }
            catch { _isSeeking = false; _queuedSeek = null; throw; }
        }

        private void PlaybackSession_SeekCompleted(MediaPlaybackSession sender, object args)
        {
            lock (_seekLock)
            {
                if (!_isSeeking)
                    return;
                _isSeeking = false;
                if (_disposed || !_queuedSeek.HasValue)
                    return;
                double target = _queuedSeek.Value;
                _queuedSeek = null;
                BeginSeek(target);
            }
        }

        private void Player_MediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
        {
            lock (_seekLock) { _isSeeking = false; _queuedSeek = null; }
        }

        public double Position
        {
            get
            {
                if (_disposed)
                    return 0;

                return Player
                    .PlaybackSession
                    .Position.TotalSeconds;
            }
        }

        public double Duration
        {
            get
            {
                if (_disposed)
                    return 0;

                return Player
                    .PlaybackSession
                    .NaturalDuration.TotalSeconds;
            }
        }

        public bool IsPlaying
        {
            get
            {
                if (_disposed)
                    return false;

                return
                    Player
                        .PlaybackSession
                        .PlaybackState ==
                    MediaPlaybackState.Playing;
            }
        }

        public double Volume
        {
            get
            {
                if (_disposed)
                    return 0;

                return Player.Volume;
            }
            set
            {
                if (_disposed)
                    return;

                Player.Volume = Math.Max(0, Math.Min(1, value));
            }
        }

        private void CloseSource()
        {
            _isPlaybackRequested = false;
            lock (_seekLock)
            {
                _isSeeking = false;
                _queuedSeek = null;
                Player.Source = null;
            }
            if (_mediaSource != null)
            {
                try
                {
                    _mediaSource.Dispose();
                }
                catch
                {
                }

                _mediaSource = null;
            }

            if (_streamSource != null)
            {
                _streamSource.Dispose();
                _streamSource = null;
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(
                    nameof(MediaPlayerVideoPlayer));
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;

            Player.PlaybackSession.SeekCompleted -= PlaybackSession_SeekCompleted;
            Player.MediaFailed -= Player_MediaFailed;

            CloseSource();

            try
            {
                Player.Pause();
            }
            catch
            {
            }

            Player.Dispose();
        }
    }
}
