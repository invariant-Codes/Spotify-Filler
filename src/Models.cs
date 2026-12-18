using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace SpotHush
{
    public enum GuardState
    {
        Standby = 0,
        Listening = 1,
        Paused = 2,
        AdMuted = 3,
        ProtectionPaused = 4,
        TestingMute = 5
    }

    public enum MuteMode
    {
        Mute = 0,
        Duck = 1,
        PlayLocalAudio = 2
    }

    public enum DetectionReason
    {
        None = 0,
        AdKeywordTitle = 1,
        AdKeywordSmtc = 2,
        SpotifyTitleWhilePlaying = 3,
        CustomKeyword = 4,
        UserTest = 5,
        ControlsLockedAd = 6,
        ShortEmptyAlbumLockedAd = 7
    }

    [DataContract]
    public class AppConfig
    {
        [DataMember(Order = 1)]
        public bool AutoStartPromptDismissed { get; set; }

        [DataMember(Order = 2)]
        public bool StartMinimized { get; set; }

        [DataMember(Order = 3)]
        public bool ShowNotifications { get; set; }

        [DataMember(Order = 4)]
        public bool HideToTrayHintShown { get; set; }

        [DataMember(Order = 5)]
        public MuteMode MuteMode { get; set; }

        [DataMember(Order = 6)]
        public int DuckVolumePercent { get; set; }

        [DataMember(Order = 7)]
        public int UnmuteDelayMs { get; set; }

        [DataMember(Order = 8)]
        public int PollIntervalMs { get; set; }

        [DataMember(Order = 9)]
        public bool UseSmtc { get; set; }

        [DataMember(Order = 10)]
        public bool EnableGenericTitleHeuristic { get; set; }

        [DataMember(Order = 11)]
        public List<string> CustomAdKeywords { get; set; }

        [DataMember(Order = 12)]
        public List<string> LocalTrackPaths { get; set; }

        [DataMember(Order = 13)]
        public int LocalVolumePercent { get; set; }

        [DataMember(Order = 14)]
        public bool ResumeLocalPlayback { get; set; }

        [DataMember(Order = 15)]
        public bool ShuffleLocalTracks { get; set; }

        public AppConfig()
        {
            ApplyDefaults();
        }

        // Ensures v1.0 config.json files missing new fields receive sensible v1.1 defaults.
        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            ApplyDefaults();
        }

        private void ApplyDefaults()
        {
            AutoStartPromptDismissed = false;
            StartMinimized = true;
            ShowNotifications = false;
            HideToTrayHintShown = false;
            MuteMode = MuteMode.Mute;
            DuckVolumePercent = 5;
            UnmuteDelayMs = 450;
            PollIntervalMs = 250;
            UseSmtc = true;
            EnableGenericTitleHeuristic = true;
            CustomAdKeywords = new List<string>();
            LocalTrackPaths = new List<string>();
            LocalVolumePercent = 80;
            ResumeLocalPlayback = true;
            ShuffleLocalTracks = false;
        }

        public AppConfig Clone()
        {
            AppConfig copy = new AppConfig();
            copy.AutoStartPromptDismissed = AutoStartPromptDismissed;
            copy.StartMinimized = StartMinimized;
            copy.ShowNotifications = ShowNotifications;
            copy.HideToTrayHintShown = HideToTrayHintShown;
            copy.MuteMode = MuteMode;
            copy.DuckVolumePercent = DuckVolumePercent;
            copy.UnmuteDelayMs = UnmuteDelayMs;
            copy.PollIntervalMs = PollIntervalMs;
            copy.UseSmtc = UseSmtc;
            copy.EnableGenericTitleHeuristic = EnableGenericTitleHeuristic;
            copy.CustomAdKeywords = CustomAdKeywords != null
                ? new List<string>(CustomAdKeywords)
                : new List<string>();
            copy.LocalTrackPaths = LocalTrackPaths != null
                ? new List<string>(LocalTrackPaths)
                : new List<string>();
            copy.LocalVolumePercent = LocalVolumePercent;
            copy.ResumeLocalPlayback = ResumeLocalPlayback;
            copy.ShuffleLocalTracks = ShuffleLocalTracks;
            return copy;
        }

        public void Normalize()
        {
            if (DuckVolumePercent < 0) DuckVolumePercent = 0;
            if (DuckVolumePercent > 50) DuckVolumePercent = 50;
            if (UnmuteDelayMs < 0) UnmuteDelayMs = 0;
            if (UnmuteDelayMs > 3000) UnmuteDelayMs = 3000;
            if (PollIntervalMs < 150) PollIntervalMs = 150;
            if (PollIntervalMs > 1000) PollIntervalMs = 1000;
            if (LocalVolumePercent <= 0) LocalVolumePercent = 80;
            if (LocalVolumePercent < 5) LocalVolumePercent = 5;
            if (LocalVolumePercent > 100) LocalVolumePercent = 100;
            if (CustomAdKeywords == null) CustomAdKeywords = new List<string>();
            if (LocalTrackPaths == null) LocalTrackPaths = new List<string>();

            List<string> cleaned = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < CustomAdKeywords.Count; i++)
            {
                string kw = CustomAdKeywords[i];
                if (kw == null) continue;
                kw = kw.Trim();
                if (kw.Length == 0) continue;
                if (seen.Add(kw))
                {
                    cleaned.Add(kw);
                }
            }
            CustomAdKeywords = cleaned;

            List<string> cleanedTracks = new List<string>();
            HashSet<string> seenTracks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < LocalTrackPaths.Count; i++)
            {
                string p = LocalTrackPaths[i];
                if (p == null) continue;
                p = p.Trim();
                if (p.Length == 0) continue;
                if (seenTracks.Add(p))
                {
                    cleanedTracks.Add(p);
                }
            }
            LocalTrackPaths = cleanedTracks;
        }
    }

    [DataContract]
    public class AdEvent
    {
        [DataMember(Order = 1)]
        public string TimestampIso { get; set; }

        [DataMember(Order = 2)]
        public double DurationSeconds { get; set; }

        [DataMember(Order = 3)]
        public string Reason { get; set; }

        [DataMember(Order = 4)]
        public string DetectedTitle { get; set; }

        public AdEvent()
        {
            TimestampIso = DateTime.Now.ToString("o");
            Reason = "";
            DetectedTitle = "";
        }

        public DateTime GetLocalTime()
        {
            DateTime parsed;
            if (DateTime.TryParse(TimestampIso, out parsed))
            {
                return parsed.ToLocalTime();
            }
            return DateTime.Now;
        }
    }

    [DataContract]
    public class AppStats
    {
        [DataMember(Order = 1)]
        public int TotalAdsMuted { get; set; }

        [DataMember(Order = 2)]
        public double TotalSecondsSaved { get; set; }

        [DataMember(Order = 3)]
        public string TodayKey { get; set; }

        [DataMember(Order = 4)]
        public int TodayAdsMuted { get; set; }

        [DataMember(Order = 5)]
        public double TodaySecondsSaved { get; set; }

        [DataMember(Order = 6)]
        public List<AdEvent> RecentEvents { get; set; }

        public AppStats()
        {
            TodayKey = DateTime.Now.ToString("yyyy-MM-dd");
            RecentEvents = new List<AdEvent>();
        }

        public void EnsureToday()
        {
            string nowKey = DateTime.Now.ToString("yyyy-MM-dd");
            if (!string.Equals(TodayKey, nowKey, StringComparison.Ordinal))
            {
                TodayKey = nowKey;
                TodayAdsMuted = 0;
                TodaySecondsSaved = 0;
            }
            if (RecentEvents == null)
            {
                RecentEvents = new List<AdEvent>();
            }
        }

        public void RecordAd(double durationSeconds, string reason, string detectedTitle)
        {
            EnsureToday();
            if (durationSeconds < 0) durationSeconds = 0;

            TotalAdsMuted++;
            TotalSecondsSaved += durationSeconds;
            TodayAdsMuted++;
            TodaySecondsSaved += durationSeconds;

            AdEvent ev = new AdEvent();
            ev.TimestampIso = DateTime.Now.ToString("o");
            ev.DurationSeconds = Math.Round(durationSeconds, 1);
            ev.Reason = reason ?? "";
            ev.DetectedTitle = detectedTitle ?? "";

            RecentEvents.Insert(0, ev);
            const int maxEvents = 50;
            if (RecentEvents.Count > maxEvents)
            {
                RecentEvents.RemoveRange(maxEvents, RecentEvents.Count - maxEvents);
            }
        }
    }

    public class MediaSnapshot
    {
        public DateTime CapturedAtUtc { get; set; }
        public bool SpotifyRunning { get; set; }
        public int ProcessCount { get; set; }
        public string WindowTitle { get; set; }
        public bool HasVisibleWindow { get; set; }

        public bool SmtcAvailable { get; set; }
        public bool SmtcHasSession { get; set; }
        public string SmtcTitle { get; set; }
        public string SmtcArtist { get; set; }
        public string SmtcAlbum { get; set; }
        public string SmtcAlbumArtist { get; set; }
        public string SmtcStatus { get; set; } // Playing, Paused, Stopped, Closed, Opened, Changing, Unknown
        public bool SmtcHasControls { get; set; }
        public bool SmtcIsNextEnabled { get; set; }
        public bool SmtcIsPrevEnabled { get; set; }
        public bool SmtcIsSeekEnabled { get; set; }
        public double SmtcDurationSeconds { get; set; }

        public int AudioSessionCount { get; set; }
        public bool AudioSessionActive { get; set; }
        public float AudioPeak { get; set; }
        public bool AnySessionMuted { get; set; }
        public bool AllSessionsMuted { get; set; }

        public MediaSnapshot()
        {
            CapturedAtUtc = DateTime.UtcNow;
            WindowTitle = "";
            SmtcTitle = "";
            SmtcArtist = "";
            SmtcAlbum = "";
            SmtcAlbumArtist = "";
            SmtcStatus = "";
        }

        public bool IsAudioLikelyPlaying()
        {
            if (SmtcAvailable && SmtcHasSession && !string.IsNullOrEmpty(SmtcStatus))
            {
                if (string.Equals(SmtcStatus, "Playing", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                if (string.Equals(SmtcStatus, "Paused", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(SmtcStatus, "Stopped", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(SmtcStatus, "Closed", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            return AudioSessionActive || AudioPeak > 0.004f;
        }
    }

    public class GuardStatusEventArgs : EventArgs
    {
        public GuardState State { get; set; }
        public string Headline { get; set; }
        public string Subline { get; set; }
        public string CurrentTitle { get; set; }
        public string CurrentArtist { get; set; }
        public DetectionReason Reason { get; set; }
        public bool SpotifyRunning { get; set; }
        public bool IsMutedByUs { get; set; }
        public bool ProtectionEnabled { get; set; }
        public bool SmtcConnected { get; set; }
        public int AudioSessions { get; set; }
        public float AudioPeak { get; set; }
        public double ActiveAdSeconds { get; set; }
        public bool IsPlayingLocalTrack { get; set; }
        public string ActiveLocalTrackName { get; set; }
        public MuteMode ActiveMuteMode { get; set; }
        public int ConfiguredLocalTrackCount { get; set; }
        public AppStats Stats { get; set; }
        public DateTime TimestampUtc { get; set; }
    }
}
