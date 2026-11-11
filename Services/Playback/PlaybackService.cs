using System;
using System.Threading;
using System.Threading.Tasks;
using uYouWin.Models;

namespace uYouWin.Services.Playback
{
    public sealed class PlaybackService : IDisposable
    {
        private readonly PlaybackResolverInterface _resolver;
        private readonly VideoPlayerInterface _player;
        private readonly SemaphoreSlim _nativeOpenGate = new SemaphoreSlim(1, 1);
        private PlaybackSettings _currentSettings;
        private CancellationTokenSource _playbackCancellation;
        private ReplacementContext _replacementContext;
        private bool _disposed;

        private sealed class ReplacementContext
        {
            public Video Video;
            public PlaybackSettings Settings;
            public double Position;
            public bool Playing;
        }

        public PlaybackService(PlaybackResolverInterface resolver, VideoPlayerInterface player,
            PlaybackSettings settings)
        {
            _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _currentSettings = CopySettings(settings ?? throw new ArgumentNullException(nameof(settings)));
        }

        public VideoPlayerInterface Player => _player;
        public MediaPlayerVideoPlayer MediaPlayer => _player as MediaPlayerVideoPlayer;
        public PlaybackResource CurrentResource { get; private set; }
        public Video CurrentVideo { get; private set; }
        public int CurrentVideoQuality => _currentSettings.MaxVideoHeight;
        public int CurrentAudioQuality => _currentSettings.TargetAudioBitrateKbps;

        public Task PlayAsync(Video video, string audioLanguage = null)
        {
            ThrowIfDisposed();
            if (video == null)
                throw new ArgumentNullException(nameof(video));
            _replacementContext = null;
            PlaybackSettings settings = CopySettings(PlaybackSettingsStore.Load());
            settings.PreferredAudioLanguage = audioLanguage;
            return OpenVideoAsync(video, settings, false, CancellationToken.None);
        }

        public Task ChangeQualityAsync(int maxVideoHeight, int targetAudioBitrateKbps,
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (maxVideoHeight != 0 && maxVideoHeight != 480 && maxVideoHeight != 720 &&
                maxVideoHeight != 1080 && maxVideoHeight != 1440 && maxVideoHeight != 2160)
                throw new ArgumentOutOfRangeException(nameof(maxVideoHeight));
            if (targetAudioBitrateKbps != 128 && targetAudioBitrateKbps != 256)
                throw new ArgumentOutOfRangeException(nameof(targetAudioBitrateKbps));
            cancellationToken.ThrowIfCancellationRequested();
            Video video = CurrentVideo ?? _replacementContext?.Video;
            if (video == null || (_replacementContext == null && CurrentVideoQuality == maxVideoHeight &&
                CurrentAudioQuality == targetAudioBitrateKbps))
                return Task.CompletedTask;
            PlaybackSettings settings = CopySettings(_replacementContext?.Settings ?? _currentSettings);
            settings.MaxVideoHeight = maxVideoHeight;
            settings.TargetAudioBitrateKbps = targetAudioBitrateKbps;
            return OpenVideoAsync(video, settings, true, cancellationToken);
        }

        public Task ChangeAudioLanguageAsync(string language, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();
            Video video = CurrentVideo ?? _replacementContext?.Video;
            if (video == null)
                return Task.CompletedTask;
            PlaybackSettings settings = CopySettings(_replacementContext?.Settings ?? _currentSettings);
            settings.PreferredAudioLanguage = language == "Default" ? null : language;
            return OpenVideoAsync(video, settings, true, cancellationToken);
        }

        private async Task OpenVideoAsync(Video video, PlaybackSettings settings, bool replacement,
            CancellationToken cancellationToken)
        {
            CancelCurrentPlayback();
            var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _playbackCancellation = operation;
            CancellationToken token = operation.Token;
            bool gateEntered = false;
            try
            {
                // Resolution does not disturb the currently open native source or its metadata.
                PlaybackResource resource = await _resolver.ResolveAsync(video, settings, token);
                EnsureCurrentOperation(operation, token);
                await _nativeOpenGate.WaitAsync(token);
                gateEntered = true;
                EnsureCurrentOperation(operation, token);

                // Capture at handoff: the old video can advance while yt-dlp is resolving.
                if (replacement && _replacementContext == null)
                {
                    _replacementContext = new ReplacementContext
                    {
                        Video = video,
                        Settings = CopySettings(_currentSettings),
                        Position = MediaPlayer?.DisplayPosition ?? _player.Position,
                        Playing = MediaPlayer?.IsPlaybackRequested ?? _player.IsPlaying
                    };
                }
                double position = replacement ? _replacementContext.Position : 0;
                bool playing = !replacement || _replacementContext.Playing;
                CurrentResource = null;
                CurrentVideo = null;
                resource = await OpenWithFallbackAsync(resource, operation, token);
                EnsureCurrentOperation(operation, token);
                if (replacement)
                {
                    double duration = resource.DurationSeconds;
                    if (double.IsNaN(duration) || double.IsInfinity(duration) || duration <= 0)
                        duration = _player.Duration;
                    if (double.IsNaN(position) || double.IsInfinity(position))
                        position = 0;
                    position = Math.Max(0, position);
                    if (!double.IsNaN(duration) && !double.IsInfinity(duration) && duration > 0)
                        position = Math.Min(duration, position);
                    _player.Seek(position);
                }
                EnsureCurrentOperation(operation, token);
                if (playing)
                    _player.Play();
                else
                    _player.Pause();
                EnsureCurrentOperation(operation, token);
                _currentSettings = CopySettings(settings);
                CurrentResource = resource;
                CurrentVideo = video;
                _replacementContext = null;
            }
            catch
            {
                // Cancellation may hand the same session to a newer replacement. Never recreate
                // context here: Stop or a new video may already have deliberately cleared it.
                if (!token.IsCancellationRequested && ReferenceEquals(_playbackCancellation, operation))
                    _replacementContext = null;
                throw;
            }
            finally
            {
                if (gateEntered)
                    _nativeOpenGate.Release();
                if (ReferenceEquals(_playbackCancellation, operation))
                    _playbackCancellation = null;
                operation.Dispose();
            }
        }

        private async Task<PlaybackResource> OpenWithFallbackAsync(PlaybackResource resource,
            CancellationTokenSource operation, CancellationToken token)
        {
            try
            {
                await _player.OpenAsync(resource, token);
            }
            catch (Exception primaryError) when (!(primaryError is OperationCanceledException) &&
                resource.CompatibilityFallback != null && resource.VideoCodec != null &&
                resource.VideoCodec.StartsWith("av01", StringComparison.OrdinalIgnoreCase))
            {
                EnsureCurrentOperation(operation, token);
                resource = resource.CompatibilityFallback;
                try
                {
                    await _player.OpenAsync(resource, token);
                }
                catch (Exception fallbackError) when (!(fallbackError is OperationCanceledException))
                {
                    EnsureCurrentOperation(operation, token);
                    throw new InvalidOperationException(
                        "Both native AV1 playback and the H.264 compatibility fallback failed.",
                        new AggregateException(primaryError, fallbackError));
                }
            }
            return resource;
        }

        private void EnsureCurrentOperation(CancellationTokenSource operation, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            ThrowIfDisposed();
            if (!ReferenceEquals(_playbackCancellation, operation))
                throw new OperationCanceledException(token);
        }

        private static PlaybackSettings CopySettings(PlaybackSettings settings)
        {
            return new PlaybackSettings
            {
                MaxVideoHeight = settings.MaxVideoHeight,
                TargetAudioBitrateKbps = settings.TargetAudioBitrateKbps,
                VideoCodec = settings.VideoCodec,
                AudioCodec = settings.AudioCodec,
                PreferredAudioLanguage = settings.PreferredAudioLanguage
            };
        }

        public void Pause()
        {
            ThrowIfDisposed();
            _player.Pause();
        }

        public void Stop()
        {
            ThrowIfDisposed();
            CancelCurrentPlayback();
            _replacementContext = null;
            _player.Stop();
            CurrentResource = null;
            CurrentVideo = null;
        }

        public void Seek(double position)
        {
            ThrowIfDisposed();
            _player.Seek(position);
        }

        private void CancelCurrentPlayback()
        {
            CancellationTokenSource operation = _playbackCancellation;
            _playbackCancellation = null;
            if (operation != null)
            {
                try { operation.Cancel(); }
                catch (ObjectDisposedException) { }
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(PlaybackService));
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            CancelCurrentPlayback();
            _replacementContext = null;
            _player.Dispose();
        }
    }
}
