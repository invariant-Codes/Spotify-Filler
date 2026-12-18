using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Threading;

namespace SpotHush
{
    // Plays user-selected local audio files on the WPF UI thread during Spotify ad breaks.
    public sealed class LocalAudioPlayer : IFillerAudioPlayer
    {
        private const double FadeTickMs = 25.0;
        private const double FadeInStep = 0.10;   // ~250 ms smooth fade-in
        private const double FadeOutStep = 0.17;  // ~150 ms quick clean fade-out

        private readonly Dispatcher _dispatcher;
        private readonly LocalPlaylistManager _playlist = new LocalPlaylistManager();

        private MediaPlayer _player;
        private DispatcherTimer _fadeTimer;
        private bool _disposed;
        private bool _playerOpened;
        private string _loadedPath = "";
        private TimeSpan _pendingSeek = TimeSpan.Zero;
        private double _targetVolume = 0.8;
        private double _currentVolume;
        private bool _fadingOut;
        private int _failedAttemptsInRow;
        private bool _resumeEnabled = true;

        private bool _wantsAdPlayback;
        private bool _previewActive;
        private List<string> _lastTrackList = new List<string>();
        private bool _lastShuffle;

        private volatile bool _isPlaying;
        private volatile string _currentTrackName = "";

        public event EventHandler<bool> PreviewStateChanged;

        public bool IsPlaying { get { return _isPlaying; } }
        public string CurrentTrackName { get { return _currentTrackName ?? ""; } }
        public bool IsPreviewActive { get { return _previewActive; } }

        public LocalAudioPlayer(Dispatcher dispatcher)
        {
            _dispatcher = dispatcher;
        }

        public void ApplyConfig(AppConfig config)
        {
            if (_disposed || config == null) return;
            AppConfig copy = config.Clone();
            RunOnDispatcher(delegate
            {
                if (_disposed) return;
                bool tracksChanged = !AreListsEqual(_lastTrackList, copy.LocalTrackPaths) || _lastShuffle != copy.ShuffleLocalTracks;
                _lastTrackList = new List<string>(copy.LocalTrackPaths);
                _lastShuffle = copy.ShuffleLocalTracks;
                _resumeEnabled = copy.ResumeLocalPlayback;
                _targetVolume = Clamp01(copy.LocalVolumePercent / 100.0);

                _playlist.SyncTracks(copy.LocalTrackPaths, copy.ShuffleLocalTracks);

                if (copy.MuteMode != MuteMode.PlayLocalAudio && _wantsAdPlayback)
                {
                    StopAdPlaybackInternal(true);
                }
                else if (tracksChanged && _wantsAdPlayback)
                {
                    // If the user removed the currently playing track, switch immediately.
                    if (_playlist.Count == 0)
                    {
                        StopAdPlaybackInternal(false);
                    }
                    else if (!string.Equals(_loadedPath, _playlist.CurrentPath, StringComparison.OrdinalIgnoreCase))
                    {
                        StartNextAdTrack(false);
                    }
                }
                else if (_isPlaying && !_fadingOut && _player != null)
                {
                    _currentVolume = _targetVolume;
                    _player.Volume = _currentVolume;
                }
            });
        }

        public void PlayForAd(AppConfig config)
        {
            if (_disposed || config == null) return;
            AppConfig copy = config.Clone();
            RunOnDispatcher(delegate
            {
                if (_disposed) return;

                _lastTrackList = new List<string>(copy.LocalTrackPaths);
                _lastShuffle = copy.ShuffleLocalTracks;
                _resumeEnabled = copy.ResumeLocalPlayback;
                _targetVolume = Clamp01(copy.LocalVolumePercent / 100.0);
                _playlist.SyncTracks(copy.LocalTrackPaths, copy.ShuffleLocalTracks);

                if (_playlist.Count == 0)
                {
                    _wantsAdPlayback = false;
                    _isPlaying = false;
                    _currentTrackName = "";
                    return;
                }

                // Idempotent while already actively playing for an ad break.
                if (_wantsAdPlayback && _isPlaying && !_fadingOut && !_previewActive)
                {
                    return;
                }

                if (_previewActive)
                {
                    _previewActive = false;
                    RaisePreviewChanged(false);
                }

                EnsurePlayerCreated();
                _wantsAdPlayback = true;
                _fadingOut = false;

                // Resume same track if loaded & ResumeLocalPlayback is enabled.
                if (_resumeEnabled &&
                    _playerOpened &&
                    !string.IsNullOrEmpty(_loadedPath) &&
                    string.Equals(_loadedPath, _playlist.CurrentPath, StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(_loadedPath))
                {
                    _currentTrackName = LocalPlaylistManager.FormatTrackDisplayName(_loadedPath);
                    _player.Play();
                    _isPlaying = true;
                    StartFade(false);
                    return;
                }

                StartNextAdTrack(_resumeEnabled);
            });
        }

        public void PauseForAd()
        {
            if (_disposed) return;
            RunOnDispatcher(delegate
            {
                if (_disposed) return;
                if (!_wantsAdPlayback && !_isPlaying) return;
                if (_previewActive) return; // Don't kill a user-initiated Settings preview.
                StopAdPlaybackInternal(true);
            });
        }

        public void StopAll()
        {
            if (_disposed) return;
            RunOnDispatcher(delegate
            {
                if (_disposed) return;
                _wantsAdPlayback = false;
                if (_previewActive)
                {
                    _previewActive = false;
                    RaisePreviewChanged(false);
                }
                StopFadeTimer();
                if (_player != null)
                {
                    try
                    {
                        if (_playerOpened)
                        {
                            _playlist.SavePosition(_player.Position);
                        }
                        _player.Stop();
                    }
                    catch
                    {
                    }
                }
                _isPlaying = false;
                _fadingOut = false;
            });
        }

        public void StartPreview(string path, int volumePercent)
        {
            if (_disposed || string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            RunOnDispatcher(delegate
            {
                if (_disposed) return;
                EnsurePlayerCreated();
                StopFadeTimer();
                _wantsAdPlayback = false;
                _previewActive = true;
                _targetVolume = Clamp01(volumePercent / 100.0);
                _fadingOut = false;
                _failedAttemptsInRow = 0;

                if (OpenTrack(path, TimeSpan.Zero))
                {
                    _currentTrackName = LocalPlaylistManager.FormatTrackDisplayName(path);
                    _currentVolume = _targetVolume;
                    _player.Volume = _currentVolume;
                    _player.Play();
                    _isPlaying = true;
                    RaisePreviewChanged(true);
                }
                else
                {
                    _previewActive = false;
                    RaisePreviewChanged(false);
                }
            });
        }

        public void StopPreview()
        {
            if (_disposed) return;
            RunOnDispatcher(delegate
            {
                if (_disposed || !_previewActive) return;
                _previewActive = false;
                StopFadeTimer();
                try
                {
                    if (_player != null) _player.Pause();
                }
                catch
                {
                }
                _isPlaying = false;
                RaisePreviewChanged(false);
            });
        }

        public void SetLiveVolume(int volumePercent)
        {
            if (_disposed) return;
            RunOnDispatcher(delegate
            {
                _targetVolume = Clamp01(volumePercent / 100.0);
                if (_isPlaying && !_fadingOut && _player != null)
                {
                    _currentVolume = _targetVolume;
                    _player.Volume = _currentVolume;
                }
            });
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            RunOnDispatcher(delegate
            {
                StopFadeTimer();
                if (_player != null)
                {
                    try { _player.Stop(); _player.Close(); } catch { }
                    _player = null;
                }
                _isPlaying = false;
            });
        }

        private void StartNextAdTrack(bool tryKeepCurrentPosition)
        {
            string trackPath = _playlist.SelectCurrentOrNextExisting();
            if (string.IsNullOrEmpty(trackPath))
            {
                _wantsAdPlayback = false;
                _isPlaying = false;
                _currentTrackName = "";
                return;
            }

            TimeSpan startPos = tryKeepCurrentPosition ? _playlist.SavedPosition : TimeSpan.Zero;
            if (OpenTrack(trackPath, startPos))
            {
                _currentTrackName = LocalPlaylistManager.FormatTrackDisplayName(trackPath);
                _player.Volume = 0;
                _currentVolume = 0;
                _player.Play();
                _isPlaying = true;
                StartFade(false);
            }
            else
            {
                HandleTrackFailure();
            }
        }

        private bool OpenTrack(string path, TimeSpan startPosition)
        {
            try
            {
                _playerOpened = false;
                _loadedPath = path;
                _pendingSeek = startPosition > TimeSpan.Zero ? startPosition : TimeSpan.Zero;
                _player.Open(new Uri(path, UriKind.Absolute));
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void StopAdPlaybackInternal(bool fadeOut)
        {
            _wantsAdPlayback = false;
            if (_player == null || !_isPlaying)
            {
                StopFadeTimer();
                _isPlaying = false;
                _fadingOut = false;
                return;
            }

            if (fadeOut && _currentVolume > 0.05)
            {
                StartFade(true);
            }
            else
            {
                CompletePause();
            }
        }

        private void CompletePause()
        {
            StopFadeTimer();
            _fadingOut = false;
            if (_player != null)
            {
                try
                {
                    if (_playerOpened && !_previewActive)
                    {
                        if (_resumeEnabled)
                        {
                            _playlist.SavePosition(_player.Position);
                        }
                        else
                        {
                            _playlist.ResetPosition();
                        }
                    }
                    _player.Pause();
                }
                catch
                {
                }
            }
            _isPlaying = false;
        }

        private void EnsurePlayerCreated()
        {
            if (_player != null) return;

            _player = new MediaPlayer();
            _player.Volume = 0;
            _player.MediaOpened += HandleMediaOpened;
            _player.MediaEnded += HandleMediaEnded;
            _player.MediaFailed += HandleMediaFailed;

            _fadeTimer = new DispatcherTimer();
            _fadeTimer.Interval = TimeSpan.FromMilliseconds(FadeTickMs);
            _fadeTimer.Tick += HandleFadeTick;
        }

        private void HandleMediaOpened(object sender, EventArgs e)
        {
            _playerOpened = true;
            _failedAttemptsInRow = 0;
            if (_pendingSeek > TimeSpan.Zero)
            {
                try
                {
                    if (_player.NaturalDuration.HasTimeSpan && _pendingSeek < _player.NaturalDuration.TimeSpan)
                    {
                        _player.Position = _pendingSeek;
                    }
                    else
                    {
                        _player.Position = TimeSpan.Zero;
                    }
                }
                catch
                {
                }
                _pendingSeek = TimeSpan.Zero;
            }
        }

        private void HandleMediaEnded(object sender, EventArgs e)
        {
            if (_previewActive)
            {
                try
                {
                    _player.Position = TimeSpan.Zero;
                    _player.Play();
                }
                catch
                {
                }
                return;
            }

            if (!_wantsAdPlayback)
            {
                _isPlaying = false;
                return;
            }

            // Single track loops seamlessly; multi-track advances to next song.
            if (_playlist.Count <= 1)
            {
                _playlist.ResetPosition();
                try
                {
                    _player.Position = TimeSpan.Zero;
                    _player.Play();
                }
                catch
                {
                }
                return;
            }

            string next = _playlist.AdvanceToNextExisting();
            if (string.IsNullOrEmpty(next))
            {
                CompletePause();
                return;
            }

            if (OpenTrack(next, TimeSpan.Zero))
            {
                _currentTrackName = LocalPlaylistManager.FormatTrackDisplayName(next);
                _player.Volume = _targetVolume;
                _currentVolume = _targetVolume;
                _player.Play();
            }
            else
            {
                HandleTrackFailure();
            }
        }

        private void HandleMediaFailed(object sender, ExceptionEventArgs e)
        {
            if (_previewActive)
            {
                _previewActive = false;
                _isPlaying = false;
                RaisePreviewChanged(false);
                return;
            }
            HandleTrackFailure();
        }

        private void HandleTrackFailure()
        {
            _failedAttemptsInRow++;
            if (!_wantsAdPlayback || _playlist.Count == 0 || _failedAttemptsInRow >= _playlist.Count)
            {
                _wantsAdPlayback = false;
                _isPlaying = false;
                _currentTrackName = "";
                return;
            }

            string next = _playlist.AdvanceToNextExisting();
            if (!string.IsNullOrEmpty(next) && OpenTrack(next, TimeSpan.Zero))
            {
                _currentTrackName = LocalPlaylistManager.FormatTrackDisplayName(next);
                _player.Volume = _targetVolume;
                _currentVolume = _targetVolume;
                _player.Play();
            }
            else
            {
                _wantsAdPlayback = false;
                _isPlaying = false;
                _currentTrackName = "";
            }
        }

        private void StartFade(bool fadeOut)
        {
            _fadingOut = fadeOut;
            if (_fadeTimer != null && !_fadeTimer.IsEnabled)
            {
                _fadeTimer.Start();
            }
        }

        private void StopFadeTimer()
        {
            if (_fadeTimer != null && _fadeTimer.IsEnabled)
            {
                _fadeTimer.Stop();
            }
        }

        private void HandleFadeTick(object sender, EventArgs e)
        {
            if (_player == null)
            {
                StopFadeTimer();
                return;
            }

            if (_fadingOut)
            {
                _currentVolume = Math.Max(0, _currentVolume - (_targetVolume * FadeOutStep + 0.01));
                _player.Volume = _currentVolume;
                if (_currentVolume <= 0.005)
                {
                    CompletePause();
                }
            }
            else
            {
                _currentVolume = Math.Min(_targetVolume, _currentVolume + (_targetVolume * FadeInStep + 0.01));
                _player.Volume = _currentVolume;
                if (_currentVolume >= _targetVolume - 0.005)
                {
                    _currentVolume = _targetVolume;
                    _player.Volume = _targetVolume;
                    StopFadeTimer();
                }
            }
        }

        private void RunOnDispatcher(Action action)
        {
            if (_dispatcher == null || _dispatcher.CheckAccess())
            {
                action();
            }
            else
            {
                _dispatcher.BeginInvoke(action);
            }
        }

        private void RaisePreviewChanged(bool playing)
        {
            EventHandler<bool> h = PreviewStateChanged;
            if (h != null) h(this, playing);
        }

        private static bool AreListsEqual(List<string> a, List<string> b)
        {
            int countA = a != null ? a.Count : 0;
            int countB = b != null ? b.Count : 0;
            if (countA != countB) return false;
            for (int i = 0; i < countA; i++)
            {
                if (!string.Equals(a[i], b[i], StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }

        private static double Clamp01(double v)
        {
            if (v < 0) return 0;
            if (v > 1) return 1;
            return v;
        }
    }
}
