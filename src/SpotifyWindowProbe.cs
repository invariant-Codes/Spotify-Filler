using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace SpotHush
{
    public sealed class SpotifyWindowInfo
    {
        public bool IsRunning { get; set; }
        public HashSet<uint> ProcessIds { get; set; }
        public string WindowTitle { get; set; }
        public bool HasVisibleWindow { get; set; }

        public SpotifyWindowInfo()
        {
            ProcessIds = new HashSet<uint>();
            WindowTitle = "";
        }
    }

    public static class SpotifyWindowProbe
    {
        public static SpotifyWindowInfo Probe()
        {
            SpotifyWindowInfo info = new SpotifyWindowInfo();
            Process[] processes = null;
            try
            {
                processes = Process.GetProcessesByName("Spotify");
                if (processes == null || processes.Length == 0)
                {
                    return info;
                }

                info.IsRunning = true;
                for (int i = 0; i < processes.Length; i++)
                {
                    try
                    {
                        info.ProcessIds.Add((uint)processes[i].Id);
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
                return info;
            }
            finally
            {
                if (processes != null)
                {
                    for (int i = 0; i < processes.Length; i++)
                    {
                        try { processes[i].Dispose(); } catch { }
                    }
                }
            }

            string bestTitle = "";
            int bestScore = -1;
            bool foundVisible = false;

            try
            {
                NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    try
                    {
                        uint pid;
                        NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                        if (!info.ProcessIds.Contains(pid))
                        {
                            return true;
                        }

                        if (!NativeMethods.IsWindowVisible(hWnd))
                        {
                            return true;
                        }

                        int length = NativeMethods.GetWindowTextLength(hWnd);
                        if (length <= 0)
                        {
                            return true;
                        }

                        StringBuilder titleSb = new StringBuilder(length + 2);
                        NativeMethods.GetWindowText(hWnd, titleSb, titleSb.Capacity);
                        string title = titleSb.ToString().Trim();
                        if (title.Length == 0)
                        {
                            return true;
                        }

                        StringBuilder classSb = new StringBuilder(128);
                        NativeMethods.GetClassName(hWnd, classSb, classSb.Capacity);
                        string className = classSb.ToString();

                        int score = ScoreCandidateWindow(className, title);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestTitle = title;
                            foundVisible = true;
                        }
                    }
                    catch
                    {
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
            }

            // Fallback to Process.MainWindowTitle if EnumWindows did not return a visible title.
            if (!foundVisible)
            {
                Process[] fallbackProcs = null;
                try
                {
                    fallbackProcs = Process.GetProcessesByName("Spotify");
                    for (int i = 0; i < fallbackProcs.Length; i++)
                    {
                        try
                        {
                            string t = fallbackProcs[i].MainWindowTitle;
                            if (!string.IsNullOrWhiteSpace(t))
                            {
                                bestTitle = t.Trim();
                                foundVisible = true;
                                break;
                            }
                        }
                        catch
                        {
                        }
                    }
                }
                catch
                {
                }
                finally
                {
                    if (fallbackProcs != null)
                    {
                        for (int i = 0; i < fallbackProcs.Length; i++)
                        {
                            try { fallbackProcs[i].Dispose(); } catch { }
                        }
                    }
                }
            }

            info.WindowTitle = bestTitle;
            info.HasVisibleWindow = foundVisible;
            return info;
        }

        private static int ScoreCandidateWindow(string className, string title)
        {
            int score = 0;
            if (!string.IsNullOrEmpty(className))
            {
                if (className.StartsWith("Chrome_WidgetWin_", StringComparison.OrdinalIgnoreCase))
                {
                    score += 50;
                }
                else if (className.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    score += 40;
                }
                else if (string.Equals(className, "GDI+ Hook Window Class", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(className, "IME", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(className, "MSCTFIME UI", StringComparison.OrdinalIgnoreCase))
                {
                    return -10;
                }
            }

            // Ignore hidden/helper titles commonly created by Chromium.
            if (string.Equals(title, "Default IME", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(title, "MSCTFIME UI", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(title, "GDI+ Window", StringComparison.OrdinalIgnoreCase))
            {
                return -10;
            }

            if (title.IndexOf(" - ", StringComparison.Ordinal) >= 0)
            {
                score += 20;
            }
            else if (string.Equals(title, "Advertisement", StringComparison.OrdinalIgnoreCase))
            {
                score += 20;
            }
            else if (string.Equals(title, "Spotify", StringComparison.OrdinalIgnoreCase) ||
                     title.StartsWith("Spotify ", StringComparison.OrdinalIgnoreCase))
            {
                score += 10;
            }

            return score;
        }
    }
}
