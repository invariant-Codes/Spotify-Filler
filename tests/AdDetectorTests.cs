using System;
using System.Collections.Generic;
using System.IO;
using SpotHush;

internal static class AdDetectorTests
{
    private static int _passed;
    private static int _failed;

    private static int Main()
    {
        Console.WriteLine("Running SpotHush unit tests...");
        Console.WriteLine();

        Test("Standby when Spotify is not running", StandbyWhenNotRunning);
        Test("Normal song stays unmuted", NormalSongListening);
        Test("Immediate mute on Advertisement window title", ImmediateMuteOnAdvertisementTitle);
        Test("Immediate mute on localized ad title (German Werbung)", ImmediateMuteLocalizedAd);
        Test("Immediate mute on SMTC Advertisement title even with stale window title", ImmediateMuteSmtcAd);
        Test("Song actually titled Advertisement with real artist is NOT muted", RealSongNamedAdvertisementNotMuted);
        Test("Ad window title still mutes immediately even if SMTC lags on prior song", AdWindowTitleMutesEvenWithStaleSmtc);
        Test("Podcast without dash in window title protected by SMTC", PodcastNotFalselyMuted);
        Test("Paused Spotify Free does NOT mute", PausedSpotifyFreeNotMuted);
        Test("Generic Spotify title while playing waits debounce then mutes", GenericSpotifyTitleDebounce);
        Test("Sponsor-named unskippable unseekable ad mutes after debounce", ControlsLockedSponsorAdMutes);
        Test("Short empty-album unskippable ad mutes even if seek stays enabled", ShortEmptyAlbumLockedAdMutes);
        Test("Real song with 0 skips left (seekable + album) is NOT muted", SkipLimitExhaustedSongNotMuted);
        Test("Learn more ad label mutes immediately", LearnMoreAdMutes);
        Test("Brief track transition flicker does NOT mute", BriefTransitionFlickerIgnored);
        Test("Back-to-back ads stay muted seamlessly across unmute delay", BackToBackAdsStayMuted);
        Test("Unmute delay restores after music resumes and records stats", UnmuteDelayAndCompletionStats);
        Test("Pausing mid-ad stays muted until song resumes", PauseMidAdStaysMuted);
        Test("Custom exact and contains keywords work", CustomKeywordsMatch);
        Test("Spotify closing mid-ad records completed break and resets", ClosingSpotifyMidAdResets);
        Test("Duck mode reports softened headline", DuckModeHeadline);
        Test("PlayLocalAudio mode reports replaced headline when songs added", LocalAudioModeHeadline);
        Test("LocalPlaylistManager queue order wraps cleanly across 4 songs", LocalPlaylistQueueOrder);
        Test("LocalPlaylistManager random mode avoids immediate repeat", LocalPlaylistShuffleNoRepeat);
        Test("LocalPlaylistManager skips missing files and preserves position", LocalPlaylistSkipMissingAndResume);
        Test("LocalPlaylistManager collects supported audio files from folder", LocalPlaylistCollectFolder);
        Test("Legacy v1.0 config JSON gets safe v1.1 defaults", LegacyConfigDeserializationDefaults);
        Test("Config normalization clamps values and dedupes keywords", ConfigNormalization);
        Test("Storage round-trip saves and loads config and stats atomically", StorageRoundTrip);
        Test("StartupManager builds quoted autostart command", StartupCommandFormat);
        Test("Live Windows Core Audio enumerator smoke test", LiveAudioEnumerationSmokeTest);
        Test("Live Windows SMTC probe smoke test", LiveSmtcProbeSmokeTest);

        Console.WriteLine();
        Console.WriteLine(string.Format("Results: {0} passed, {1} failed", _passed, _failed));
        return _failed == 0 ? 0 : 1;
    }

    private static void Test(string name, Action body)
    {
        try
        {
            body();
            _passed++;
            Console.WriteLine("  [PASS] " + name);
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine("  [FAIL] " + name + " -> " + ex.Message);
        }
    }

    private static void AssertTrue(bool condition, string message)
    {
        if (!condition) throw new Exception("Assertion failed: " + message);
    }

    private static void AssertEqual<T>(T expected, T actual, string message)
    {
        if (!Equals(expected, actual))
        {
            throw new Exception(string.Format("{0} (expected={1}, actual={2})", message, expected, actual));
        }
    }

    private static void StandbyWhenNotRunning()
    {
        AdDetector d = new AdDetector();
        DetectionDecision res = d.Evaluate(new MediaSnapshot { SpotifyRunning = false }, new AppConfig(), DateTime.UtcNow);
        AssertEqual(GuardState.Standby, res.State, "State");
        AssertTrue(!res.ShouldSilence, "Should not silence");
    }

    private static void NormalSongListening()
    {
        AdDetector d = new AdDetector();
        MediaSnapshot s = new MediaSnapshot
        {
            SpotifyRunning = true,
            WindowTitle = "Daft Punk - One More Time",
            SmtcAvailable = true,
            SmtcHasSession = true,
            SmtcTitle = "One More Time",
            SmtcArtist = "Daft Punk",
            SmtcStatus = "Playing",
            AudioSessionActive = true,
            AudioPeak = 0.25f
        };
        DetectionDecision res = d.Evaluate(s, new AppConfig(), DateTime.UtcNow);
        AssertEqual(GuardState.Listening, res.State, "State");
        AssertTrue(!res.ShouldSilence, "Should not silence");
        AssertEqual("One More Time", res.DisplayTitle, "DisplayTitle");
        AssertEqual("Daft Punk", res.DisplayArtist, "DisplayArtist");
    }

    private static void ImmediateMuteOnAdvertisementTitle()
    {
        AdDetector d = new AdDetector();
        MediaSnapshot s = new MediaSnapshot
        {
            SpotifyRunning = true,
            WindowTitle = "Advertisement",
            AudioSessionActive = true,
            AudioPeak = 0.4f
        };
        DetectionDecision res = d.Evaluate(s, new AppConfig(), DateTime.UtcNow);
        AssertEqual(GuardState.AdMuted, res.State, "State");
        AssertTrue(res.ShouldSilence, "Should silence immediately");
        AssertEqual(DetectionReason.AdKeywordTitle, res.Reason, "Reason");
    }

    private static void ImmediateMuteLocalizedAd()
    {
        AdDetector d = new AdDetector();
        MediaSnapshot s = new MediaSnapshot
        {
            SpotifyRunning = true,
            WindowTitle = "Werbung",
            AudioSessionActive = true,
            AudioPeak = 0.3f
        };
        DetectionDecision res = d.Evaluate(s, new AppConfig(), DateTime.UtcNow);
        AssertEqual(GuardState.AdMuted, res.State, "State");
        AssertTrue(res.ShouldSilence, "Should silence German ad label");
    }

    private static void ImmediateMuteSmtcAd()
    {
        AdDetector d = new AdDetector();
        MediaSnapshot s = new MediaSnapshot
        {
            SpotifyRunning = true,
            WindowTitle = "Spotify Free",
            SmtcAvailable = true,
            SmtcHasSession = true,
            SmtcTitle = "Advertisement",
            SmtcArtist = "",
            SmtcStatus = "Playing",
            AudioSessionActive = true
        };
        DetectionDecision res = d.Evaluate(s, new AppConfig(), DateTime.UtcNow);
        AssertEqual(GuardState.AdMuted, res.State, "State");
        AssertTrue(res.ShouldSilence, "Should silence on SMTC ad title");
        AssertEqual(DetectionReason.AdKeywordSmtc, res.Reason, "Reason");
    }

    private static void RealSongNamedAdvertisementNotMuted()
    {
        AdDetector d = new AdDetector();
        MediaSnapshot s = new MediaSnapshot
        {
            SpotifyRunning = true,
            WindowTitle = "Advertisement",
            SmtcAvailable = true,
            SmtcHasSession = true,
            SmtcTitle = "Advertisement",
            SmtcArtist = "The Indie Band",
            SmtcStatus = "Playing",
            AudioSessionActive = true,
            AudioPeak = 0.3f
        };
        DetectionDecision res = d.Evaluate(s, new AppConfig(), DateTime.UtcNow);
        AssertEqual(GuardState.Listening, res.State, "State");
        AssertTrue(!res.ShouldSilence, "Should NOT mute real song titled Advertisement");
    }

    private static void AdWindowTitleMutesEvenWithStaleSmtc()
    {
        AdDetector d = new AdDetector();
        MediaSnapshot s = new MediaSnapshot
        {
            SpotifyRunning = true,
            WindowTitle = "Advertisement",
            SmtcAvailable = true,
            SmtcHasSession = true,
            SmtcTitle = "One More Time",
            SmtcArtist = "Daft Punk",
            SmtcStatus = "Playing",
            AudioSessionActive = true,
            AudioPeak = 0.4f
        };
        DetectionDecision res = d.Evaluate(s, new AppConfig(), DateTime.UtcNow);
        AssertEqual(GuardState.AdMuted, res.State, "State");
        AssertTrue(res.ShouldSilence, "Should mute immediately even with stale SMTC");
    }

    private static void PodcastNotFalselyMuted()
    {
        AdDetector d = new AdDetector();
        MediaSnapshot s = new MediaSnapshot
        {
            SpotifyRunning = true,
            WindowTitle = "Episode 42: Deep Focus",
            SmtcAvailable = true,
            SmtcHasSession = true,
            SmtcTitle = "Episode 42: Deep Focus",
            SmtcArtist = "My Favorite Podcast",
            SmtcStatus = "Playing",
            AudioSessionActive = true,
            AudioPeak = 0.2f
        };
        DetectionDecision res = d.Evaluate(s, new AppConfig(), DateTime.UtcNow);
        AssertEqual(GuardState.Listening, res.State, "State");
        AssertTrue(!res.ShouldSilence, "Podcast must not be muted");
    }

    private static void PausedSpotifyFreeNotMuted()
    {
        AdDetector d = new AdDetector();
        DateTime t0 = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        MediaSnapshot s = new MediaSnapshot
        {
            SpotifyRunning = true,
            WindowTitle = "Spotify Free",
            SmtcAvailable = true,
            SmtcHasSession = true,
            SmtcTitle = "",
            SmtcArtist = "",
            SmtcStatus = "Paused",
            AudioSessionActive = false,
            AudioPeak = 0f
        };
        DetectionDecision r1 = d.Evaluate(s, new AppConfig(), t0);
        DetectionDecision r2 = d.Evaluate(s, new AppConfig(), t0.AddSeconds(5));
        AssertEqual(GuardState.Paused, r1.State, "State t0");
        AssertEqual(GuardState.Paused, r2.State, "State t0+5s");
        AssertTrue(!r2.ShouldSilence, "Must stay unmuted while paused");
    }

    private static void GenericSpotifyTitleDebounce()
    {
        AdDetector d = new AdDetector();
        AppConfig cfg = new AppConfig();
        DateTime t0 = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        MediaSnapshot s = new MediaSnapshot
        {
            SpotifyRunning = true,
            WindowTitle = "Spotify",
            SmtcAvailable = true,
            SmtcHasSession = true,
            SmtcTitle = "",
            SmtcArtist = "",
            SmtcStatus = "Playing",
            AudioSessionActive = true,
            AudioPeak = 0.35f
        };
        DetectionDecision r1 = d.Evaluate(s, cfg, t0);
        AssertTrue(!r1.ShouldSilence, "Should debounce first tick");
        DetectionDecision r2 = d.Evaluate(s, cfg, t0.AddMilliseconds(400));
        AssertTrue(!r2.ShouldSilence, "Should still debounce at 400ms");
        DetectionDecision r3 = d.Evaluate(s, cfg, t0.AddMilliseconds(700));
        AssertTrue(r3.ShouldSilence, "Should mute after debounce confirmation");
        AssertEqual(DetectionReason.SpotifyTitleWhilePlaying, r3.Reason, "Reason");
    }

    private static void ControlsLockedSponsorAdMutes()
    {
        AdDetector d = new AdDetector();
        AppConfig cfg = new AppConfig();
        DateTime t0 = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        MediaSnapshot ad = new MediaSnapshot
        {
            SpotifyRunning = true,
            WindowTitle = "Acme Brand - Special Offer",
            SmtcAvailable = true,
            SmtcHasSession = true,
            SmtcTitle = "Special Offer",
            SmtcArtist = "Acme Brand",
            SmtcAlbum = "",
            SmtcStatus = "Playing",
            SmtcHasControls = true,
            SmtcIsNextEnabled = false,
            SmtcIsPrevEnabled = false,
            SmtcIsSeekEnabled = false,
            SmtcDurationSeconds = 30.0
        };
        AssertTrue(!d.Evaluate(ad, cfg, t0).ShouldSilence, "Debounce first tick");
        DetectionDecision muted = d.Evaluate(ad, cfg, t0.AddMilliseconds(500));
        AssertTrue(muted.ShouldSilence, "Should mute sponsor-named locked ad");
        AssertEqual(DetectionReason.ControlsLockedAd, muted.Reason, "Reason");
    }

    private static void ShortEmptyAlbumLockedAdMutes()
    {
        AdDetector d = new AdDetector();
        AppConfig cfg = new AppConfig();
        DateTime t0 = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        MediaSnapshot ad = new MediaSnapshot
        {
            SpotifyRunning = true,
            WindowTitle = "Promo Deal",
            SmtcAvailable = true,
            SmtcHasSession = true,
            SmtcTitle = "Promo Deal",
            SmtcArtist = "BigBrand",
            SmtcAlbum = "",
            SmtcStatus = "Playing",
            SmtcHasControls = true,
            SmtcIsNextEnabled = false,
            SmtcIsPrevEnabled = false,
            SmtcIsSeekEnabled = true,
            SmtcDurationSeconds = 29.0
        };
        AssertTrue(!d.Evaluate(ad, cfg, t0).ShouldSilence, "Debounce first tick");
        DetectionDecision muted = d.Evaluate(ad, cfg, t0.AddMilliseconds(500));
        AssertTrue(muted.ShouldSilence, "Should mute short empty-album unskippable ad");
        AssertEqual(DetectionReason.ShortEmptyAlbumLockedAd, muted.Reason, "Reason");
    }

    private static void SkipLimitExhaustedSongNotMuted()
    {
        AdDetector d = new AdDetector();
        AppConfig cfg = new AppConfig();
        DateTime t0 = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        MediaSnapshot song = new MediaSnapshot
        {
            SpotifyRunning = true,
            WindowTitle = "Agaahi - Zamaana",
            SmtcAvailable = true,
            SmtcHasSession = true,
            SmtcTitle = "Zamaana",
            SmtcArtist = "Agaahi",
            SmtcAlbum = "Zamaana",
            SmtcStatus = "Playing",
            SmtcHasControls = true,
            SmtcIsNextEnabled = false,
            SmtcIsPrevEnabled = false,
            SmtcIsSeekEnabled = true,
            SmtcDurationSeconds = 137.0
        };
        AssertTrue(!d.Evaluate(song, cfg, t0).ShouldSilence, "t0 must not mute");
        DetectionDecision later = d.Evaluate(song, cfg, t0.AddSeconds(2));
        AssertTrue(!later.ShouldSilence, "Real song with 0 skips left must NOT be muted");
    }

    private static void LearnMoreAdMutes()
    {
        AdDetector d = new AdDetector();
        MediaSnapshot ad = new MediaSnapshot
        {
            SpotifyRunning = true,
            WindowTitle = "Learn more",
            SmtcAvailable = true,
            SmtcHasSession = true,
            SmtcTitle = "Learn more",
            SmtcArtist = "Spotify",
            SmtcStatus = "Playing"
        };
        DetectionDecision res = d.Evaluate(ad, new AppConfig(), DateTime.UtcNow);
        AssertTrue(res.ShouldSilence, "Learn more ad should mute immediately");
    }

    private static void BriefTransitionFlickerIgnored()
    {
        AdDetector d = new AdDetector();
        AppConfig cfg = new AppConfig();
        DateTime t0 = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        MediaSnapshot flicker = new MediaSnapshot
        {
            SpotifyRunning = true,
            WindowTitle = "Spotify",
            AudioSessionActive = true,
            AudioPeak = 0.2f
        };
        MediaSnapshot nextSong = new MediaSnapshot
        {
            SpotifyRunning = true,
            WindowTitle = "Radiohead - Creep",
            AudioSessionActive = true,
            AudioPeak = 0.25f
        };
        AssertTrue(!d.Evaluate(flicker, cfg, t0).ShouldSilence, "Flicker start");
        AssertTrue(!d.Evaluate(flicker, cfg, t0.AddMilliseconds(300)).ShouldSilence, "Flicker 300ms");
        DetectionDecision after = d.Evaluate(nextSong, cfg, t0.AddMilliseconds(450));
        AssertTrue(!after.ShouldSilence, "Next song must never be muted");
        AssertEqual(GuardState.Listening, after.State, "State after flicker");
    }

    private static void BackToBackAdsStayMuted()
    {
        AdDetector d = new AdDetector();
        AppConfig cfg = new AppConfig { UnmuteDelayMs = 500 };
        DateTime t0 = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        MediaSnapshot ad = new MediaSnapshot { SpotifyRunning = true, WindowTitle = "Advertisement", AudioSessionActive = true };
        MediaSnapshot briefGap = new MediaSnapshot { SpotifyRunning = true, WindowTitle = "Artist - Song", AudioSessionActive = true };

        AssertTrue(d.Evaluate(ad, cfg, t0).ShouldSilence, "First ad muted");
        AssertTrue(d.Evaluate(briefGap, cfg, t0.AddSeconds(15)).ShouldSilence, "Gap inside delay stays muted");
        DetectionDecision ad2 = d.Evaluate(ad, cfg, t0.AddSeconds(15).AddMilliseconds(250));
        AssertTrue(ad2.ShouldSilence, "Second ad stays muted");
        AssertTrue(!ad2.AdBreakCompleted, "Continuous break not split prematurely");
    }

    private static void UnmuteDelayAndCompletionStats()
    {
        AdDetector d = new AdDetector();
        AppConfig cfg = new AppConfig { UnmuteDelayMs = 450 };
        DateTime t0 = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        MediaSnapshot ad = new MediaSnapshot { SpotifyRunning = true, WindowTitle = "Advertisement", AudioSessionActive = true };
        MediaSnapshot song = new MediaSnapshot { SpotifyRunning = true, WindowTitle = "Metric - Help I'm Alive", AudioSessionActive = true };

        AssertTrue(d.Evaluate(ad, cfg, t0).ShouldSilence, "Ad muted at t0");
        AssertTrue(d.Evaluate(song, cfg, t0.AddSeconds(30)).ShouldSilence, "Wait tail delay at 30.0s");
        DetectionDecision unmuted = d.Evaluate(song, cfg, t0.AddSeconds(30).AddMilliseconds(500));
        AssertTrue(!unmuted.ShouldSilence, "Unmuted after tail delay");
        AssertEqual(GuardState.Listening, unmuted.State, "State back to listening");
        AssertTrue(unmuted.AdBreakCompleted, "Ad break marked completed");
        AssertTrue(unmuted.CompletedDurationSeconds >= 30.0, "Duration >= 30s");
    }

    private static void PauseMidAdStaysMuted()
    {
        AdDetector d = new AdDetector();
        AppConfig cfg = new AppConfig { UnmuteDelayMs = 200 };
        DateTime t0 = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        MediaSnapshot ad = new MediaSnapshot { SpotifyRunning = true, WindowTitle = "Advertisement", SmtcAvailable = true, SmtcHasSession = true, SmtcStatus = "Playing" };
        MediaSnapshot adPaused = new MediaSnapshot { SpotifyRunning = true, WindowTitle = "Advertisement", SmtcAvailable = true, SmtcHasSession = true, SmtcStatus = "Paused" };

        AssertTrue(d.Evaluate(ad, cfg, t0).ShouldSilence, "Ad muted");
        DetectionDecision still = d.Evaluate(adPaused, cfg, t0.AddSeconds(5));
        AssertTrue(still.ShouldSilence, "Paused mid-ad must stay muted");
    }

    private static void CustomKeywordsMatch()
    {
        AdDetector d = new AdDetector();
        AppConfig cfg = new AppConfig();
        cfg.CustomAdKeywords.Add("Buy Premium Now");
        cfg.CustomAdKeywords.Add("contains:sponsored break");

        MediaSnapshot s1 = new MediaSnapshot { SpotifyRunning = true, WindowTitle = "buy premium now" };
        DetectionDecision r1 = d.Evaluate(s1, cfg, DateTime.UtcNow);
        AssertTrue(r1.ShouldSilence, "Exact custom keyword should mute");
        AssertEqual(DetectionReason.CustomKeyword, r1.Reason, "Custom exact reason");

        d.Reset();
        MediaSnapshot s2 = new MediaSnapshot { SpotifyRunning = true, WindowTitle = "Spotify — Sponsored Break!" };
        DetectionDecision r2 = d.Evaluate(s2, cfg, DateTime.UtcNow);
        AssertTrue(r2.ShouldSilence, "contains: custom keyword should mute");
    }

    private static void ClosingSpotifyMidAdResets()
    {
        AdDetector d = new AdDetector();
        DateTime t0 = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        AssertTrue(d.Evaluate(new MediaSnapshot { SpotifyRunning = true, WindowTitle = "Advertisement" }, new AppConfig(), t0).ShouldSilence, "Ad muted");
        DetectionDecision closed = d.Evaluate(new MediaSnapshot { SpotifyRunning = false }, new AppConfig(), t0.AddSeconds(10));
        AssertEqual(GuardState.Standby, closed.State, "Standby after close");
        AssertTrue(closed.AdBreakCompleted, "Break completed on close");
        AssertTrue(!d.IsAdActive, "Detector reset");
    }

    private static void DuckModeHeadline()
    {
        AdDetector d = new AdDetector();
        AppConfig cfg = new AppConfig { MuteMode = MuteMode.Duck, DuckVolumePercent = 8 };
        DetectionDecision r = d.Evaluate(new MediaSnapshot { SpotifyRunning = true, WindowTitle = "Advertisement" }, cfg, DateTime.UtcNow);
        AssertEqual("Ad softened", r.Headline, "Duck mode headline");
    }

    private static void LocalAudioModeHeadline()
    {
        AdDetector d1 = new AdDetector();
        AppConfig cfgEmpty = new AppConfig { MuteMode = MuteMode.PlayLocalAudio };
        DetectionDecision rEmpty = d1.Evaluate(new MediaSnapshot { SpotifyRunning = true, WindowTitle = "Advertisement" }, cfgEmpty, DateTime.UtcNow);
        AssertEqual("Ad muted", rEmpty.Headline, "Empty local list falls back to muted headline");

        AdDetector d2 = new AdDetector();
        AppConfig cfgWithSong = new AppConfig { MuteMode = MuteMode.PlayLocalAudio };
        cfgWithSong.LocalTrackPaths.Add(@"C:\Music\chill.mp3");
        DetectionDecision rWithSong = d2.Evaluate(new MediaSnapshot { SpotifyRunning = true, WindowTitle = "Advertisement" }, cfgWithSong, DateTime.UtcNow);
        AssertEqual("Ad replaced", rWithSong.Headline, "With songs reports replaced headline");
    }

    private static void LocalPlaylistQueueOrder()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "SpotHushQueue_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            List<string> songs = new List<string>();
            for (int i = 1; i <= 4; i++)
            {
                string f = Path.Combine(tempDir, "song" + i + ".mp3");
                File.WriteAllText(f, "stub");
                songs.Add(f);
            }

            LocalPlaylistManager pm = new LocalPlaylistManager();
            pm.SyncTracks(songs, false);

            AssertEqual(songs[0], pm.SelectCurrentOrNextExisting(), "First track");
            AssertEqual(songs[1], pm.AdvanceToNextExisting(), "Second track");
            AssertEqual(songs[2], pm.AdvanceToNextExisting(), "Third track");
            AssertEqual(songs[3], pm.AdvanceToNextExisting(), "Fourth track");
            AssertEqual(songs[0], pm.AdvanceToNextExisting(), "Wraps back to first track");
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static void LocalPlaylistShuffleNoRepeat()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "SpotHushShuffle_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            List<string> songs = new List<string>();
            for (int i = 1; i <= 4; i++)
            {
                string f = Path.Combine(tempDir, "track" + i + ".wav");
                File.WriteAllText(f, "stub");
                songs.Add(f);
            }

            LocalPlaylistManager pm = new LocalPlaylistManager(new Random(42));
            pm.SyncTracks(songs, true);

            string prev = pm.AdvanceToNextExisting();
            AssertTrue(prev != null, "Initial random pick must succeed");
            for (int i = 0; i < 12; i++)
            {
                string next = pm.AdvanceToNextExisting();
                AssertTrue(next != null, "Random pick must not be null");
                AssertTrue(!string.Equals(next, prev, StringComparison.OrdinalIgnoreCase), "Shuffle should not immediately repeat");
                prev = next;
            }
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static void LocalPlaylistSkipMissingAndResume()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "SpotHushSkip_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            string missing = Path.Combine(tempDir, "gone.mp3");
            string real1 = Path.Combine(tempDir, "real1.mp3");
            string real2 = Path.Combine(tempDir, "real2.mp3");
            File.WriteAllText(real1, "stub");
            File.WriteAllText(real2, "stub");

            LocalPlaylistManager pm = new LocalPlaylistManager();
            pm.SyncTracks(new List<string> { missing, real1, real2 }, false);

            AssertEqual(real1, pm.SelectCurrentOrNextExisting(), "Skips missing file");
            pm.SavePosition(TimeSpan.FromSeconds(34));
            pm.SyncTracks(new List<string> { missing, real1, real2 }, false);
            AssertEqual(34.0, pm.SavedPosition.TotalSeconds, "Preserves position on unchanged current track");

            // Removing the active track clears saved position cleanly.
            pm.SyncTracks(new List<string> { real2 }, false);
            AssertEqual(0.0, pm.SavedPosition.TotalSeconds, "Clears position when active track removed");
            AssertEqual(real2, pm.SelectCurrentOrNextExisting(), "Selects remaining valid track");
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static void LocalPlaylistCollectFolder()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "SpotHushFolder_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            string sub = Path.Combine(tempDir, "sub");
            Directory.CreateDirectory(sub);
            File.WriteAllText(Path.Combine(tempDir, "a.mp3"), "stub");
            File.WriteAllText(Path.Combine(tempDir, "notes.txt"), "ignore");
            File.WriteAllText(Path.Combine(tempDir, "cover.jpg"), "ignore");
            File.WriteAllText(Path.Combine(sub, "b.flac"), "stub");
            File.WriteAllText(Path.Combine(sub, "c.m4a"), "stub");

            List<string> found = LocalPlaylistManager.CollectSupportedAudioFiles(tempDir);
            AssertEqual(3, found.Count, "Should find exactly 3 supported audio files");
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static void LegacyConfigDeserializationDefaults()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "SpotHushLegacy_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            Storage.SetCustomDirectory(tempDir);
            File.WriteAllText(Storage.ConfigPath, "{\"MuteMode\":0,\"DuckVolumePercent\":5,\"UnmuteDelayMs\":450}");

            AppConfig loaded = Storage.LoadConfig();
            AssertEqual(80, loaded.LocalVolumePercent, "Default local volume for v1.0 config");
            AssertTrue(loaded.ResumeLocalPlayback, "Default resume enabled for v1.0 config");
            AssertTrue(loaded.LocalTrackPaths != null && loaded.LocalTrackPaths.Count == 0, "Empty track list for v1.0 config");
        }
        finally
        {
            Storage.SetCustomDirectory(null);
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static void ConfigNormalization()
    {
        AppConfig cfg = new AppConfig
        {
            DuckVolumePercent = 95,
            UnmuteDelayMs = -100,
            PollIntervalMs = 50,
            CustomAdKeywords = new List<string> { "  Foo ", "foo", "", null, "Bar" }
        };
        cfg.Normalize();
        AssertEqual(50, cfg.DuckVolumePercent, "Duck volume clamped");
        AssertEqual(0, cfg.UnmuteDelayMs, "Unmute delay clamped");
        AssertEqual(150, cfg.PollIntervalMs, "Poll interval clamped");
        AssertEqual(2, cfg.CustomAdKeywords.Count, "Deduped keywords");
    }

    private static void StorageRoundTrip()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "SpotHushTest_" + Guid.NewGuid().ToString("N"));
        try
        {
            Storage.SetCustomDirectory(tempDir);
            AppConfig cfg = new AppConfig();
            cfg.MuteMode = MuteMode.Duck;
            cfg.DuckVolumePercent = 12;
            cfg.UnmuteDelayMs = 600;
            cfg.CustomAdKeywords.Add("Special Ad");
            Storage.SaveConfig(cfg);

            AppConfig loaded = Storage.LoadConfig();
            AssertEqual(MuteMode.Duck, loaded.MuteMode, "Loaded MuteMode");
            AssertEqual(12, loaded.DuckVolumePercent, "Loaded DuckVolumePercent");
            AssertEqual(600, loaded.UnmuteDelayMs, "Loaded UnmuteDelayMs");
            AssertEqual(1, loaded.CustomAdKeywords.Count, "Loaded CustomAdKeywords count");

            AppStats stats = new AppStats();
            stats.RecordAd(30.5, "Window title ad match", "Advertisement");
            Storage.SaveStats(stats);

            AppStats loadedStats = Storage.LoadStats();
            AssertEqual(1, loadedStats.TotalAdsMuted, "TotalAdsMuted");
            AssertEqual(1, loadedStats.TodayAdsMuted, "TodayAdsMuted");
            AssertEqual(1, loadedStats.RecentEvents.Count, "RecentEvents count");
        }
        finally
        {
            Storage.SetCustomDirectory(null);
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static void StartupCommandFormat()
    {
        string cmd = StartupManager.BuildRunCommand(@"C:\Tools\SpotHush.exe");
        AssertEqual("\"C:\\Tools\\SpotHush.exe\" --autostart", cmd, "Startup command");
    }

    private static void LiveAudioEnumerationSmokeTest()
    {
        AudioController audio = new AudioController();
        List<SystemAudioSessionInfo> sessions = audio.ListAllSessionsForDiagnostics();
        AssertTrue(sessions != null, "Sessions list should not be null");
        Console.WriteLine("         (found " + sessions.Count + " Windows Core Audio session(s))");
    }

    private static void LiveSmtcProbeSmokeTest()
    {
        SmtcProbe probe = new SmtcProbe();
        SmtcInfo info = probe.Probe();
        AssertTrue(info != null, "SMTC result should not be null");
        Console.WriteLine("         (SMTC available=" + info.Available + ", spotifySession=" + info.HasSession + ")");
    }
}
