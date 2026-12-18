using System;
using System.Collections.Generic;
using System.IO;

namespace SpotHush
{
    public interface IFillerAudioPlayer : IDisposable
    {
        bool IsPlaying { get; }
        string CurrentTrackName { get; }
        void ApplyConfig(AppConfig config);
        void PlayForAd(AppConfig config);
        void PauseForAd();
        void StopAll();
    }

    // Pure, unit-testable playlist cursor & supported-file helper (no WPF dependency).
    public sealed class LocalPlaylistManager
    {
        private static readonly HashSet<string> SupportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp3",
            ".wav",
            ".wma",
            ".m4a",
            ".aac",
            ".flac"
        };

        private readonly Random _random;
        private List<string> _tracks = new List<string>();
        private int _currentIndex = -1;
        private string _currentPath = "";
        private TimeSpan _savedPosition = TimeSpan.Zero;
        private bool _shuffle;

        public LocalPlaylistManager() : this(new Random())
        {
        }

        public LocalPlaylistManager(Random random)
        {
            _random = random ?? new Random();
        }

        public string CurrentPath { get { return _currentPath; } }
        public TimeSpan SavedPosition { get { return _savedPosition; } }
        public int Count { get { return _tracks.Count; } }

        public static bool IsSupportedAudioFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                string ext = Path.GetExtension(path);
                return !string.IsNullOrEmpty(ext) && SupportedExtensions.Contains(ext);
            }
            catch
            {
                return false;
            }
        }

        public static List<string> CollectSupportedAudioFiles(string folderPath)
        {
            List<string> results = new List<string>();
            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
            {
                return results;
            }

            try
            {
                string[] files = Directory.GetFiles(folderPath, "*.*", SearchOption.AllDirectories);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < files.Length; i++)
                {
                    if (IsSupportedAudioFile(files[i]))
                    {
                        results.Add(files[i]);
                    }
                }
            }
            catch
            {
            }

            return results;
        }

        public static string FormatTrackDisplayName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "Local song";
            try
            {
                string name = Path.GetFileNameWithoutExtension(path);
                return string.IsNullOrEmpty(name) ? Path.GetFileName(path) : name;
            }
            catch
            {
                return path;
            }
        }

        public void SyncTracks(List<string> tracks, bool shuffle)
        {
            _shuffle = shuffle;
            List<string> cleaned = new List<string>();
            if (tracks != null)
            {
                for (int i = 0; i < tracks.Count; i++)
                {
                    string p = tracks[i];
                    if (!string.IsNullOrWhiteSpace(p))
                    {
                        cleaned.Add(p.Trim());
                    }
                }
            }

            _tracks = cleaned;
            if (_tracks.Count == 0)
            {
                _currentIndex = -1;
                _currentPath = "";
                _savedPosition = TimeSpan.Zero;
                return;
            }

            if (!string.IsNullOrEmpty(_currentPath))
            {
                int found = FindIndex(_currentPath);
                if (found >= 0)
                {
                    _currentIndex = found;
                    return;
                }
            }

            _currentIndex = -1;
            _currentPath = "";
            _savedPosition = TimeSpan.Zero;
        }

        public void SavePosition(TimeSpan position)
        {
            if (position < TimeSpan.Zero)
            {
                position = TimeSpan.Zero;
            }
            _savedPosition = position;
        }

        public void ResetPosition()
        {
            _savedPosition = TimeSpan.Zero;
        }

        // Selects the current existing track (or advances if missing/unset). Returns null if none exist.
        public string SelectCurrentOrNextExisting()
        {
            if (_tracks.Count == 0)
            {
                return null;
            }

            if (_currentIndex >= 0 && _currentIndex < _tracks.Count)
            {
                string candidate = _tracks[_currentIndex];
                if (File.Exists(candidate))
                {
                    _currentPath = candidate;
                    return candidate;
                }
            }

            return AdvanceToNextExisting();
        }

        public string AdvanceToNextExisting()
        {
            if (_tracks.Count == 0)
            {
                _currentIndex = -1;
                _currentPath = "";
                _savedPosition = TimeSpan.Zero;
                return null;
            }

            int startIndex = _currentIndex;
            int total = _tracks.Count;

            if (_shuffle && total > 1)
            {
                List<int> existingIndices = new List<int>();
                for (int i = 0; i < total; i++)
                {
                    if (File.Exists(_tracks[i]))
                    {
                        existingIndices.Add(i);
                    }
                }

                if (existingIndices.Count == 0)
                {
                    _currentIndex = -1;
                    _currentPath = "";
                    _savedPosition = TimeSpan.Zero;
                    return null;
                }

                if (existingIndices.Count == 1)
                {
                    _currentIndex = existingIndices[0];
                    _currentPath = _tracks[_currentIndex];
                    _savedPosition = TimeSpan.Zero;
                    return _currentPath;
                }

                // Prefer a different track when shuffling more than one existing file.
                List<int> others = new List<int>();
                for (int i = 0; i < existingIndices.Count; i++)
                {
                    if (existingIndices[i] != startIndex)
                    {
                        others.Add(existingIndices[i]);
                    }
                }
                int pick = others[_random.Next(others.Count)];
                _currentIndex = pick;
                _currentPath = _tracks[pick];
                _savedPosition = TimeSpan.Zero;
                return _currentPath;
            }

            for (int step = 1; step <= total; step++)
            {
                int idx = (startIndex + step) % total;
                if (idx < 0) idx = 0;
                string candidate = _tracks[idx];
                if (File.Exists(candidate))
                {
                    _currentIndex = idx;
                    _currentPath = candidate;
                    _savedPosition = TimeSpan.Zero;
                    return candidate;
                }
            }

            _currentIndex = -1;
            _currentPath = "";
            _savedPosition = TimeSpan.Zero;
            return null;
        }

        private int FindIndex(string path)
        {
            for (int i = 0; i < _tracks.Count; i++)
            {
                if (string.Equals(_tracks[i], path, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }
    }
}
