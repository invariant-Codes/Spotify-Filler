using System;
using System.Collections.Generic;

namespace SpotHush
{
    public sealed class DetectionDecision
    {
        public GuardState State { get; set; }
        public bool ShouldSilence { get; set; }
        public DetectionReason Reason { get; set; }
        public string Headline { get; set; }
        public string Subline { get; set; }
        public string DisplayTitle { get; set; }
        public string DisplayArtist { get; set; }
        public double ActiveAdSeconds { get; set; }

        public bool AdBreakCompleted { get; set; }
        public double CompletedDurationSeconds { get; set; }
        public string CompletedReason { get; set; }
        public string CompletedTitle { get; set; }

        public DetectionDecision()
        {
            Headline = "";
            Subline = "";
            DisplayTitle = "";
            DisplayArtist = "";
            CompletedReason = "";
            CompletedTitle = "";
        }
    }

    public sealed class AdDetector
    {
        private const int GenericConfirmMs = 650;
        private const int ControlsConfirmMs = 450;

        // Built-in exact ad labels across major Spotify desktop locales.
        private static readonly HashSet<string> ExactAdTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Advertisement",
            "Spotify Advertisement",
            "Spotify Audio Ad",
            "Spotify - Advertisement",
            "Advertisement - Spotify",
            "Spotify • Advertisement",
            "Sponsored",
            "Audio Ad",
            "Ad",
            "Learn more",
            "Thanks for listening",
            "Listen without ads",
            "Upgrade to Premium",
            "Spotify - Spotify",
            "Anuncio",
            "Anúncio",
            "Publicité",
            "Werbung",
            "Pubblicità",
            "Advertentie",
            "Reklama",
            "Annons",
            "Reklam",
            "Реклама",
            "広告",
            "광고",
            "广告",
            "廣告"
        };

        private static readonly HashSet<string> GenericSpotifyTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Spotify",
            "Spotify Free",
            "Spotify Premium",
            "Spotify Desktop"
        };

        private bool _isAdActive;
        private DetectionReason _activeReason = DetectionReason.None;
        private string _activeDetectedTitle = "";
        private DateTime _adStartedUtc = DateTime.MinValue;
        private DateTime _genericCandidateSinceUtc = DateTime.MinValue;
        private DateTime _clearSinceUtc = DateTime.MinValue;

        public bool IsAdActive { get { return _isAdActive; } }

        public void Reset()
        {
            _isAdActive = false;
            _activeReason = DetectionReason.None;
            _activeDetectedTitle = "";
            _adStartedUtc = DateTime.MinValue;
            _genericCandidateSinceUtc = DateTime.MinValue;
            _clearSinceUtc = DateTime.MinValue;
        }

        public DetectionDecision Evaluate(MediaSnapshot snapshot, AppConfig config, DateTime nowUtc)
        {
            DetectionDecision decision = new DetectionDecision();
            if (snapshot == null)
            {
                snapshot = new MediaSnapshot();
            }
            if (config == null)
            {
                config = new AppConfig();
            }

            if (!snapshot.SpotifyRunning)
            {
                if (_isAdActive)
                {
                    CompleteAdBreak(decision, nowUtc);
                }
                Reset();
                decision.State = GuardState.Standby;
                decision.Headline = "Waiting for Spotify";
                decision.Subline = "Protection activates automatically when Spotify opens.";
                decision.DisplayTitle = "Spotify is not running";
                decision.DisplayArtist = "Standing by silently";
                return decision;
            }

            string winTitle = (snapshot.WindowTitle ?? "").Trim();
            string smtcTitle = (snapshot.SmtcTitle ?? "").Trim();
            string smtcArtist = (snapshot.SmtcArtist ?? "").Trim();

            bool hasRealArtist = IsRealArtistName(smtcArtist);
            bool hasSmtcSession = snapshot.SmtcAvailable && snapshot.SmtcHasSession;
            bool hasRealSmtcTrack = hasSmtcSession &&
                hasRealArtist && !string.IsNullOrEmpty(smtcTitle) &&
                !IsExactAdOrGeneric(smtcTitle);
            bool smtcConfirmsRealSongWithSameTitle = hasSmtcSession &&
                hasRealArtist &&
                !string.IsNullOrEmpty(smtcTitle) &&
                string.Equals(smtcTitle, winTitle, StringComparison.OrdinalIgnoreCase);

            bool isPlaying = snapshot.IsAudioLikelyPlaying();
            bool isExplicitlyPaused = IsExplicitlyPaused(snapshot);

            DetectionReason immediateReason = DetectionReason.None;
            string matchedTitle = "";

            // 1. User-defined custom keywords (supports exact match or "contains:<term>").
            if (MatchesCustomKeywords(winTitle, config.CustomAdKeywords))
            {
                immediateReason = DetectionReason.CustomKeyword;
                matchedTitle = winTitle;
            }
            else if (hasSmtcSession && MatchesCustomKeywords(smtcTitle, config.CustomAdKeywords))
            {
                immediateReason = DetectionReason.CustomKeyword;
                matchedTitle = smtcTitle;
            }
            // 2. High-confidence exact ad label in window title (guarded only when SMTC agrees it's a real song with the same title).
            else if (IsExactAdTitle(winTitle) && !smtcConfirmsRealSongWithSameTitle)
            {
                immediateReason = DetectionReason.AdKeywordTitle;
                matchedTitle = winTitle;
            }
            // 3. High-confidence exact ad label in SMTC metadata.
            else if (hasSmtcSession && IsExactAdTitle(smtcTitle) && !hasRealArtist)
            {
                immediateReason = DetectionReason.AdKeywordSmtc;
                matchedTitle = smtcTitle;
            }

            // 4. SMTC playback-control lock heuristic (catches sponsor-named audio & video ads).
            DetectionReason heuristicReason = DetectionReason.None;
            int confirmMsNeeded = GenericConfirmMs;

            if (immediateReason == DetectionReason.None && hasSmtcSession && snapshot.SmtcHasControls && isPlaying)
            {
                bool cannotSkipOrPrev = !snapshot.SmtcIsNextEnabled && !snapshot.SmtcIsPrevEnabled;
                bool cannotSeek = !snapshot.SmtcIsSeekEnabled;
                bool emptyAlbum = string.IsNullOrEmpty((snapshot.SmtcAlbum ?? "").Trim());
                bool shortOrUnknownDuration = snapshot.SmtcDurationSeconds > 0 && snapshot.SmtcDurationSeconds <= 60.0;

                if (cannotSkipOrPrev && cannotSeek)
                {
                    heuristicReason = DetectionReason.ControlsLockedAd;
                    confirmMsNeeded = ControlsConfirmMs;
                    matchedTitle = !string.IsNullOrEmpty(smtcTitle)
                        ? smtcTitle
                        : (winTitle.Length > 0 ? winTitle : "Advertisement");
                }
                else if (cannotSkipOrPrev && emptyAlbum && shortOrUnknownDuration)
                {
                    heuristicReason = DetectionReason.ShortEmptyAlbumLockedAd;
                    confirmMsNeeded = ControlsConfirmMs;
                    matchedTitle = !string.IsNullOrEmpty(smtcTitle)
                        ? smtcTitle
                        : (winTitle.Length > 0 ? winTitle : "Advertisement");
                }
            }

            // 5. Generic "Spotify" / "Spotify Free" / empty title while audio is actively playing.
            if (immediateReason == DetectionReason.None &&
                heuristicReason == DetectionReason.None &&
                config.EnableGenericTitleHeuristic &&
                !hasRealSmtcTrack)
            {
                bool titleIsGeneric = IsGenericSpotifyTitle(winTitle) ||
                                      (winTitle.Length == 0 && hasSmtcSession && IsGenericSpotifyTitle(smtcTitle));
                bool smtcTitleMissingOrGeneric = !hasSmtcSession ||
                                                 smtcTitle.Length == 0 || IsGenericSpotifyTitle(smtcTitle);

                if (titleIsGeneric && smtcTitleMissingOrGeneric && isPlaying)
                {
                    heuristicReason = DetectionReason.SpotifyTitleWhilePlaying;
                    confirmMsNeeded = GenericConfirmMs;
                    matchedTitle = winTitle.Length > 0 ? winTitle : (smtcTitle.Length > 0 ? smtcTitle : "Spotify");
                }
            }

            if (immediateReason != DetectionReason.None)
            {
                _genericCandidateSinceUtc = DateTime.MinValue;
                _clearSinceUtc = DateTime.MinValue;

                if (!_isAdActive)
                {
                    _isAdActive = true;
                    _activeReason = immediateReason;
                    _activeDetectedTitle = matchedTitle;
                    _adStartedUtc = nowUtc;
                }
                else
                {
                    _activeReason = immediateReason;
                    _activeDetectedTitle = matchedTitle;
                }

                return BuildAdMutedDecision(decision, nowUtc, config);
            }

            if (heuristicReason != DetectionReason.None)
            {
                _clearSinceUtc = DateTime.MinValue;

                if (_isAdActive)
                {
                    _activeReason = heuristicReason;
                    if (!string.IsNullOrEmpty(matchedTitle)) _activeDetectedTitle = matchedTitle;
                    return BuildAdMutedDecision(decision, nowUtc, config);
                }

                if (_genericCandidateSinceUtc == DateTime.MinValue)
                {
                    _genericCandidateSinceUtc = nowUtc;
                }

                double candidateMs = (nowUtc - _genericCandidateSinceUtc).TotalMilliseconds;
                if (candidateMs >= confirmMsNeeded)
                {
                    _isAdActive = true;
                    _activeReason = heuristicReason;
                    _activeDetectedTitle = matchedTitle;
                    _adStartedUtc = _genericCandidateSinceUtc;
                    return BuildAdMutedDecision(decision, nowUtc, config);
                }

                // Still verifying (prevents false mute during brief song transition flicker).
                decision.State = GuardState.Listening;
                decision.Headline = "Checking playback";
                decision.Subline = "Confirming whether an ad just started...";
                FillNowPlayingDisplay(decision, snapshot, winTitle, smtcTitle, smtcArtist);
                return decision;
            }

            _genericCandidateSinceUtc = DateTime.MinValue;

            if (_isAdActive)
            {
                // If the user paused during an active ad, keep it muted until playback changes to a song.
                bool stillOnAdTitleWhilePaused = isExplicitlyPaused &&
                    !hasRealSmtcTrack &&
                    (winTitle.Length == 0 || IsGenericSpotifyTitle(winTitle) || IsExactAdTitle(winTitle));

                if (stillOnAdTitleWhilePaused)
                {
                    _clearSinceUtc = DateTime.MinValue;
                    return BuildAdMutedDecision(decision, nowUtc, config);
                }

                if (_clearSinceUtc == DateTime.MinValue)
                {
                    _clearSinceUtc = nowUtc;
                }

                double clearMs = (nowUtc - _clearSinceUtc).TotalMilliseconds;
                if (clearMs < config.UnmuteDelayMs)
                {
                    // Short tail safety delay prevents hearing the last sliver of an ad or back-to-back blip.
                    return BuildAdMutedDecision(decision, nowUtc, config);
                }

                CompleteAdBreak(decision, nowUtc);
                Reset();
            }

            FillNowPlayingDisplay(decision, snapshot, winTitle, smtcTitle, smtcArtist);

            if (isPlaying && (!IsGenericSpotifyTitle(winTitle) || hasRealSmtcTrack))
            {
                decision.State = GuardState.Listening;
                decision.Headline = "Protecting playback";
                decision.Subline = "Listening for Spotify ads in real time.";
            }
            else
            {
                decision.State = GuardState.Paused;
                decision.Headline = "Spotify paused";
                decision.Subline = "Ready to mute the moment an ad plays.";
                if (string.IsNullOrEmpty(decision.DisplayTitle) || IsGenericSpotifyTitle(decision.DisplayTitle))
                {
                    decision.DisplayTitle = "Playback paused";
                    decision.DisplayArtist = "SpotHush is standing guard";
                }
            }

            return decision;
        }

        private DetectionDecision BuildAdMutedDecision(DetectionDecision decision, DateTime nowUtc, AppConfig config)
        {
            double elapsed = _adStartedUtc != DateTime.MinValue
                ? Math.Max(0, (nowUtc - _adStartedUtc).TotalSeconds)
                : 0;

            decision.State = GuardState.AdMuted;
            decision.ShouldSilence = true;
            decision.Reason = _activeReason;
            decision.ActiveAdSeconds = elapsed;
            if (config.MuteMode == MuteMode.Duck)
            {
                decision.Headline = "Ad softened";
                decision.Subline = "Audio will restore automatically when music resumes.";
            }
            else if (config.MuteMode == MuteMode.PlayLocalAudio &&
                     config.LocalTrackPaths != null && config.LocalTrackPaths.Count > 0)
            {
                decision.Headline = "Ad replaced";
                decision.Subline = "Playing your local music until Spotify resumes.";
            }
            else
            {
                decision.Headline = "Ad muted";
                decision.Subline = "Audio will restore automatically when music resumes.";
            }
            decision.DisplayTitle = string.IsNullOrEmpty(_activeDetectedTitle) ? "Advertisement" : _activeDetectedTitle;
            decision.DisplayArtist = DescribeReason(_activeReason);
            return decision;
        }

        private void CompleteAdBreak(DetectionDecision decision, DateTime nowUtc)
        {
            double duration = _adStartedUtc != DateTime.MinValue
                ? Math.Max(0, (nowUtc - _adStartedUtc).TotalSeconds)
                : 0;
            decision.AdBreakCompleted = true;
            decision.CompletedDurationSeconds = duration;
            decision.CompletedReason = DescribeReason(_activeReason);
            decision.CompletedTitle = _activeDetectedTitle;
        }

        private static void FillNowPlayingDisplay(
            DetectionDecision decision,
            MediaSnapshot snapshot,
            string winTitle,
            string smtcTitle,
            string smtcArtist)
        {
            if (snapshot.SmtcAvailable && snapshot.SmtcHasSession &&
                !string.IsNullOrEmpty(smtcTitle) && !IsGenericSpotifyTitle(smtcTitle))
            {
                decision.DisplayTitle = smtcTitle;
                decision.DisplayArtist = IsRealArtistName(smtcArtist) ? smtcArtist : "Spotify";
                return;
            }

            if (!string.IsNullOrEmpty(winTitle) && !IsGenericSpotifyTitle(winTitle))
            {
                string artist;
                string track;
                SplitWindowTitle(winTitle, out artist, out track);
                decision.DisplayTitle = track;
                decision.DisplayArtist = artist;
                return;
            }

            decision.DisplayTitle = "Spotify";
            decision.DisplayArtist = "Ready";
        }

        private static void SplitWindowTitle(string winTitle, out string artist, out string track)
        {
            int idx = winTitle.IndexOf(" - ", StringComparison.Ordinal);
            if (idx > 0 && idx + 3 < winTitle.Length)
            {
                artist = winTitle.Substring(0, idx).Trim();
                track = winTitle.Substring(idx + 3).Trim();
                return;
            }
            artist = "Spotify";
            track = winTitle;
        }

        public static string DescribeReason(DetectionReason reason)
        {
            switch (reason)
            {
                case DetectionReason.AdKeywordTitle:
                    return "Window title ad match";
                case DetectionReason.AdKeywordSmtc:
                    return "Windows media session ad match";
                case DetectionReason.SpotifyTitleWhilePlaying:
                    return "Generic title during active playback";
                case DetectionReason.ControlsLockedAd:
                    return "Unskippable, unseekable ad detected";
                case DetectionReason.ShortEmptyAlbumLockedAd:
                    return "Short unskippable ad (no album)";
                case DetectionReason.CustomKeyword:
                    return "Custom keyword match";
                case DetectionReason.UserTest:
                    return "Manual mute test";
                default:
                    return "Ad detected";
            }
        }

        private static bool IsExactAdTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return false;
            return ExactAdTitles.Contains(title.Trim());
        }

        private static bool IsGenericSpotifyTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return true;
            return GenericSpotifyTitles.Contains(title.Trim());
        }

        private static bool IsExactAdOrGeneric(string title)
        {
            return IsExactAdTitle(title) || IsGenericSpotifyTitle(title);
        }

        private static bool IsRealArtistName(string artist)
        {
            if (string.IsNullOrEmpty(artist)) return false;
            string trimmed = artist.Trim();
            if (trimmed.Length == 0) return false;
            if (ExactAdTitles.Contains(trimmed)) return false;
            if (GenericSpotifyTitles.Contains(trimmed)) return false;
            return true;
        }

        private static bool IsExplicitlyPaused(MediaSnapshot snapshot)
        {
            if (snapshot.SmtcAvailable && snapshot.SmtcHasSession && !string.IsNullOrEmpty(snapshot.SmtcStatus))
            {
                return string.Equals(snapshot.SmtcStatus, "Paused", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(snapshot.SmtcStatus, "Stopped", StringComparison.OrdinalIgnoreCase);
            }
            return !snapshot.AudioSessionActive && snapshot.AudioPeak <= 0.002f;
        }

        private static bool MatchesCustomKeywords(string text, List<string> customKeywords)
        {
            if (string.IsNullOrEmpty(text) || customKeywords == null || customKeywords.Count == 0)
            {
                return false;
            }

            string trimmed = text.Trim();
            for (int i = 0; i < customKeywords.Count; i++)
            {
                string raw = customKeywords[i];
                if (string.IsNullOrEmpty(raw)) continue;
                string kw = raw.Trim();
                if (kw.Length == 0) continue;

                if (kw.StartsWith("contains:", StringComparison.OrdinalIgnoreCase))
                {
                    string needle = kw.Substring("contains:".Length).Trim();
                    if (needle.Length > 0 && trimmed.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                }
                else
                {
                    if (string.Equals(trimmed, kw, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
