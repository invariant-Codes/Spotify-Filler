using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace SpotHush
{
    public sealed class GuardEngine : IDisposable
    {
        private const int StandbyPollIntervalMs = 1500;
        private const int TestMuteDurationMs = 3000;

        private readonly object _configLock = new object();
        private readonly AudioController _audio = new AudioController();
        private readonly SmtcProbe _smtc = new SmtcProbe();
        private readonly AdDetector _detector = new AdDetector();
        private readonly IFillerAudioPlayer _filler;

        private AppConfig _config;
        private AppStats _stats;
        private Thread _workerThread;
        private ManualResetEvent _stopEvent = new ManualResetEvent(false);
        private HashSet<uint> _lastSpotifyPids = new HashSet<uint>();

        private volatile bool _protectionEnabled = true;
        private volatile bool _disposed;
        private long _testMuteUntilTicksUtc;
        private bool _notifiedCurrentAd;
        private string _lastLogSignature = "";

        public event EventHandler<GuardStatusEventArgs> StatusChanged;
        public event EventHandler<string> AdNotification;

        public GuardEngine(AppConfig initialConfig, AppStats initialStats)
            : this(initialConfig, initialStats, null)
        {
        }

        public GuardEngine(AppConfig initialConfig, AppStats initialStats, IFillerAudioPlayer fillerPlayer)
        {
            _config = initialConfig != null ? initialConfig.Clone() : new AppConfig();
            _config.Normalize();
            _stats = initialStats != null ? initialStats : new AppStats();
            _stats.EnsureToday();
            _filler = fillerPlayer;
            if (_filler != null)
            {
                _filler.ApplyConfig(_config);
            }
        }

        public AppConfig GetConfigSnapshot()
        {
            lock (_configLock)
            {
                return _config.Clone();
            }
        }

        public void UpdateConfig(AppConfig updated)
        {
            if (updated == null) return;
            AppConfig copy = updated.Clone();
            copy.Normalize();
            bool modeChanged;
            lock (_configLock)
            {
                modeChanged = copy.MuteMode != _config.MuteMode;
                _config = copy;
            }
            if (modeChanged && _audio.IsApplied)
            {
                _audio.RestoreAudio(_lastSpotifyPids);
            }
            if (_filler != null)
            {
                _filler.ApplyConfig(copy);
            }
            Storage.SaveConfig(copy);
        }

        public bool ProtectionEnabled
        {
            get { return _protectionEnabled; }
        }

        public void SetProtectionEnabled(bool enabled)
        {
            _protectionEnabled = enabled;
            if (!enabled)
            {
                Interlocked.Exchange(ref _testMuteUntilTicksUtc, 0);
                if (_filler != null) _filler.PauseForAd();
                _audio.RestoreAudio(_lastSpotifyPids);
                _detector.Reset();
                _notifiedCurrentAd = false;
            }
        }

        public void TriggerTestMute()
        {
            long until = DateTime.UtcNow.AddMilliseconds(TestMuteDurationMs).Ticks;
            Interlocked.Exchange(ref _testMuteUntilTicksUtc, until);
        }

        public void ClearStats()
        {
            lock (_configLock)
            {
                _stats = new AppStats();
                Storage.SaveStats(_stats);
            }
        }

        public void Start()
        {
            if (_workerThread != null) return;
            _stopEvent.Reset();
            _workerThread = new Thread(WorkerLoop);
            _workerThread.IsBackground = true;
            _workerThread.Name = "SpotHush.GuardEngine";
            _workerThread.SetApartmentState(ApartmentState.MTA);
            _workerThread.Start();
        }

        public void StopAndRestore()
        {
            try
            {
                _stopEvent.Set();
                if (_workerThread != null && _workerThread.IsAlive)
                {
                    _workerThread.Join(1500);
                }
            }
            catch
            {
            }
            finally
            {
                try
                {
                    if (_filler != null) _filler.StopAll();
                }
                catch
                {
                }
                try
                {
                    _audio.RestoreAudio(_lastSpotifyPids);
                }
                catch
                {
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            StopAndRestore();
            try { _stopEvent.Dispose(); } catch { }
        }

        private void WorkerLoop()
        {
            while (!_stopEvent.WaitOne(0))
            {
                AppConfig cfg = GetConfigSnapshot();
                int sleepMs = cfg.PollIntervalMs;

                try
                {
                    GuardStatusEventArgs status = RunSingleTick(cfg, out sleepMs);
                    PublishStatus(status);
                }
                catch
                {
                    sleepMs = 1000;
                }

                if (_stopEvent.WaitOne(sleepMs))
                {
                    break;
                }
            }
        }

        private GuardStatusEventArgs RunSingleTick(AppConfig cfg, out int nextSleepMs)
        {
            DateTime nowUtc = DateTime.UtcNow;
            SpotifyWindowInfo winInfo = SpotifyWindowProbe.Probe();
            _lastSpotifyPids = winInfo.ProcessIds;

            GuardStatusEventArgs status = new GuardStatusEventArgs();
            status.TimestampUtc = nowUtc;
            status.SpotifyRunning = winInfo.IsRunning;
            status.ProtectionEnabled = _protectionEnabled;
            status.ActiveMuteMode = cfg.MuteMode;
            status.ConfiguredLocalTrackCount = cfg.LocalTrackPaths != null ? cfg.LocalTrackPaths.Count : 0;

            if (!winInfo.IsRunning)
            {
                if (_filler != null) _filler.PauseForAd();
                if (_audio.IsApplied)
                {
                    _audio.ResetTracking();
                }

                DetectionDecision standby = _detector.Evaluate(new MediaSnapshot { SpotifyRunning = false }, cfg, nowUtc);
                RecordCompletedBreakIfAny(standby);
                _notifiedCurrentAd = false;
                Interlocked.Exchange(ref _testMuteUntilTicksUtc, 0);

                status.State = GuardState.Standby;
                status.Headline = standby.Headline;
                status.Subline = standby.Subline;
                status.CurrentTitle = standby.DisplayTitle;
                status.CurrentArtist = standby.DisplayArtist;
                status.IsMutedByUs = false;
                status.Stats = CloneStatsSnapshot();

                nextSleepMs = StandbyPollIntervalMs;
                return status;
            }

            nextSleepMs = cfg.PollIntervalMs;

            bool useLocalFiller = cfg.MuteMode == MuteMode.PlayLocalAudio &&
                                  _filler != null &&
                                  cfg.LocalTrackPaths != null &&
                                  cfg.LocalTrackPaths.Count > 0;

            // Check manual 3-second test requested from UI.
            long testTicks = Interlocked.Read(ref _testMuteUntilTicksUtc);
            if (testTicks > nowUtc.Ticks)
            {
                bool applied = _audio.ApplySilence(winInfo.ProcessIds, cfg.MuteMode, cfg.DuckVolumePercent);
                if (useLocalFiller)
                {
                    _filler.PlayForAd(cfg);
                }
                else if (_filler != null)
                {
                    _filler.PauseForAd();
                }

                double remainSec = (new DateTime(testTicks, DateTimeKind.Utc) - nowUtc).TotalSeconds;
                status.State = GuardState.TestingMute;
                if (useLocalFiller)
                {
                    string name = _filler.CurrentTrackName;
                    status.Headline = "Testing local music";
                    status.Subline = string.Format("Returning to Spotify in {0:0.0}s...", Math.Max(0.1, remainSec));
                    status.CurrentTitle = string.IsNullOrEmpty(name) ? "Local music" : name;
                    status.CurrentArtist = applied ? "Spotify muted during test" : "Spotify audio session not active yet";
                    status.IsPlayingLocalTrack = _filler.IsPlaying;
                    status.ActiveLocalTrackName = name;
                }
                else
                {
                    status.Headline = cfg.MuteMode == MuteMode.Duck ? "Testing soft lower" : "Testing mute";
                    status.Subline = string.Format("Restoring Spotify audio in {0:0.0}s...", Math.Max(0.1, remainSec));
                    status.CurrentTitle = winInfo.WindowTitle.Length > 0 ? winInfo.WindowTitle : "Spotify";
                    status.CurrentArtist = applied ? "Spotify audio session muted" : "Spotify audio session not active yet";
                }
                status.IsMutedByUs = _audio.IsApplied;
                status.Reason = DetectionReason.UserTest;
                status.Stats = CloneStatsSnapshot();
                return status;
            }
            else if (testTicks != 0)
            {
                Interlocked.Exchange(ref _testMuteUntilTicksUtc, 0);
                if (!_detector.IsAdActive)
                {
                    if (_filler != null) _filler.PauseForAd();
                    _audio.RestoreAudio(winInfo.ProcessIds);
                }
            }

            if (!_protectionEnabled)
            {
                if (_filler != null) _filler.PauseForAd();
                if (_audio.IsApplied)
                {
                    _audio.RestoreAudio(winInfo.ProcessIds);
                }
                status.State = GuardState.ProtectionPaused;
                status.Headline = "Protection paused";
                status.Subline = "SpotHush will not mute ads until you resume.";
                status.CurrentTitle = winInfo.WindowTitle.Length > 0 ? winInfo.WindowTitle : "Spotify";
                status.CurrentArtist = "Paused by user";
                status.IsMutedByUs = false;
                status.Stats = CloneStatsSnapshot();
                nextSleepMs = 600;
                return status;
            }

            AudioSessionSummary audioSummary = _audio.ProbeSpotifySessions(winInfo.ProcessIds);
            SmtcInfo smtcInfo = cfg.UseSmtc ? _smtc.Probe() : new SmtcInfo();

            MediaSnapshot snap = new MediaSnapshot();
            snap.CapturedAtUtc = nowUtc;
            snap.SpotifyRunning = true;
            snap.ProcessCount = winInfo.ProcessIds.Count;
            snap.WindowTitle = winInfo.WindowTitle;
            snap.HasVisibleWindow = winInfo.HasVisibleWindow;
            snap.SmtcAvailable = smtcInfo.Available;
            snap.SmtcHasSession = smtcInfo.HasSession;
            snap.SmtcTitle = smtcInfo.Title;
            snap.SmtcArtist = smtcInfo.Artist;
            snap.SmtcAlbum = smtcInfo.Album;
            snap.SmtcAlbumArtist = smtcInfo.AlbumArtist;
            snap.SmtcStatus = smtcInfo.PlaybackStatus;
            snap.SmtcHasControls = smtcInfo.HasControls;
            snap.SmtcIsNextEnabled = smtcInfo.IsNextEnabled;
            snap.SmtcIsPrevEnabled = smtcInfo.IsPrevEnabled;
            snap.SmtcIsSeekEnabled = smtcInfo.IsSeekEnabled;
            snap.SmtcDurationSeconds = smtcInfo.DurationSeconds;
            snap.AudioSessionCount = audioSummary.SessionCount;
            snap.AudioSessionActive = audioSummary.AnyActive;
            snap.AudioPeak = audioSummary.MaxPeak;
            snap.AnySessionMuted = audioSummary.AnyMuted;
            snap.AllSessionsMuted = audioSummary.AllMuted;

            DetectionDecision decision = _detector.Evaluate(snap, cfg, nowUtc);
            RecordCompletedBreakIfAny(decision);
            LogTransitionIfChanged(snap, decision);

            if (decision.ShouldSilence)
            {
                _audio.ApplySilence(winInfo.ProcessIds, cfg.MuteMode, cfg.DuckVolumePercent);
                if (useLocalFiller)
                {
                    _filler.PlayForAd(cfg);
                }
                else if (_filler != null)
                {
                    _filler.PauseForAd();
                }

                if (!_notifiedCurrentAd)
                {
                    _notifiedCurrentAd = true;
                    if (cfg.ShowNotifications && AdNotification != null)
                    {
                        string msg;
                        if (useLocalFiller)
                        {
                            msg = "Spotify ad muted — playing your local music until Spotify resumes.";
                        }
                        else if (cfg.MuteMode == MuteMode.Duck)
                        {
                            msg = "Spotify ad softened — restoring volume when music resumes.";
                        }
                        else
                        {
                            msg = "Spotify ad muted — unmuting automatically when music resumes.";
                        }
                        AdNotification(this, msg);
                    }
                }
            }
            else
            {
                _notifiedCurrentAd = false;
                if (_filler != null)
                {
                    _filler.PauseForAd();
                }
                if (_audio.IsApplied)
                {
                    _audio.RestoreAudio(winInfo.ProcessIds);
                }
            }

            status.State = decision.State;
            status.Headline = decision.Headline;
            status.Subline = decision.Subline;
            if (decision.ShouldSilence && useLocalFiller && _filler.IsPlaying && !string.IsNullOrEmpty(_filler.CurrentTrackName))
            {
                status.CurrentTitle = _filler.CurrentTrackName;
                status.CurrentArtist = "Playing your local music · " + AdDetector.DescribeReason(decision.Reason);
                status.IsPlayingLocalTrack = true;
                status.ActiveLocalTrackName = _filler.CurrentTrackName;
            }
            else
            {
                status.CurrentTitle = decision.DisplayTitle;
                status.CurrentArtist = decision.DisplayArtist;
            }
            status.Reason = decision.Reason;
            status.IsMutedByUs = _audio.IsApplied;
            status.SmtcConnected = smtcInfo.Available && smtcInfo.HasSession;
            status.AudioSessions = audioSummary.SessionCount;
            status.AudioPeak = audioSummary.MaxPeak;
            status.ActiveAdSeconds = decision.ActiveAdSeconds;
            status.Stats = CloneStatsSnapshot();

            return status;
        }

        private void RecordCompletedBreakIfAny(DetectionDecision decision)
        {
            if (decision == null || !decision.AdBreakCompleted) return;
            if (decision.CompletedDurationSeconds < 0.8) return;

            lock (_configLock)
            {
                _stats.RecordAd(
                    decision.CompletedDurationSeconds,
                    decision.CompletedReason,
                    decision.CompletedTitle);
                Storage.SaveStats(_stats);
            }
        }

        private AppStats CloneStatsSnapshot()
        {
            lock (_configLock)
            {
                _stats.EnsureToday();
                AppStats copy = new AppStats();
                copy.TotalAdsMuted = _stats.TotalAdsMuted;
                copy.TotalSecondsSaved = _stats.TotalSecondsSaved;
                copy.TodayKey = _stats.TodayKey;
                copy.TodayAdsMuted = _stats.TodayAdsMuted;
                copy.TodaySecondsSaved = _stats.TodaySecondsSaved;
                copy.RecentEvents = new List<AdEvent>(_stats.RecentEvents);
                return copy;
            }
        }

        private void PublishStatus(GuardStatusEventArgs status)
        {
            EventHandler<GuardStatusEventArgs> handler = StatusChanged;
            if (handler != null)
            {
                handler(this, status);
            }
        }

        private void LogTransitionIfChanged(MediaSnapshot snap, DetectionDecision decision)
        {
            try
            {
                string sig = string.Format(
                    "{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}|{9}|{10}",
                    decision.State,
                    decision.ShouldSilence,
                    decision.Reason,
                    snap.WindowTitle,
                    snap.SmtcStatus,
                    snap.SmtcTitle,
                    snap.SmtcArtist,
                    snap.SmtcAlbum,
                    snap.SmtcIsNextEnabled,
                    snap.SmtcIsPrevEnabled,
                    snap.SmtcIsSeekEnabled);

                if (string.Equals(sig, _lastLogSignature, StringComparison.Ordinal))
                {
                    return;
                }
                _lastLogSignature = sig;

                string dir = Storage.DataDirectory;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string logPath = Path.Combine(dir, "events.log");

                if (File.Exists(logPath))
                {
                    FileInfo fi = new FileInfo(logPath);
                    if (fi.Length > 200 * 1024)
                    {
                        File.WriteAllText(logPath, "");
                    }
                }

                string line = string.Format(
                    "{0:yyyy-MM-dd HH:mm:ss.fff} state={1} silence={2} reason={3} win='{4}' smtcStatus='{5}' title='{6}' artist='{7}' album='{8}' next={9} prev={10} seek={11} dur={12:0.0}s sessions={13} muted={14}{15}",
                    DateTime.Now,
                    decision.State,
                    decision.ShouldSilence,
                    decision.Reason,
                    snap.WindowTitle,
                    snap.SmtcStatus,
                    snap.SmtcTitle,
                    snap.SmtcArtist,
                    snap.SmtcAlbum,
                    snap.SmtcIsNextEnabled,
                    snap.SmtcIsPrevEnabled,
                    snap.SmtcIsSeekEnabled,
                    snap.SmtcDurationSeconds,
                    snap.AudioSessionCount,
                    snap.AnySessionMuted,
                    Environment.NewLine);

                File.AppendAllText(logPath, line);
            }
            catch
            {
            }
        }
    }
}
