using System;
using System.Collections.Generic;
using System.Threading;

namespace SpotHush
{
    public static class Program
    {
        private const string SingleInstanceMutexName = @"Local\SpotHush.SingleInstance.Mutex";
        private const string ShowWindowEventName = @"Local\SpotHush.ShowWindow.Event";

        [STAThread]
        public static int Main(string[] args)
        {
            bool forceMinimized = false;
            bool isAutoStart = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string arg = args[i] ?? "";
                    if (string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "/minimized", StringComparison.OrdinalIgnoreCase))
                    {
                        forceMinimized = true;
                    }
                    else if (string.Equals(arg, "--autostart", StringComparison.OrdinalIgnoreCase))
                    {
                        isAutoStart = true;
                    }
                    else if (string.Equals(arg, "--enable-autostart", StringComparison.OrdinalIgnoreCase))
                    {
                        string err;
                        if (StartupManager.SetAutoStart(true, out err))
                        {
                            Console.WriteLine("Auto-start enabled.");
                            return 0;
                        }
                        Console.Error.WriteLine("Failed to enable auto-start: " + err);
                        return 1;
                    }
                    else if (string.Equals(arg, "--disable-autostart", StringComparison.OrdinalIgnoreCase))
                    {
                        string err;
                        if (StartupManager.SetAutoStart(false, out err))
                        {
                            Console.WriteLine("Auto-start disabled.");
                            return 0;
                        }
                        Console.Error.WriteLine("Failed to disable auto-start: " + err);
                        return 1;
                    }
                    else if (string.Equals(arg, "--diagnose", StringComparison.OrdinalIgnoreCase))
                    {
                        return RunDiagnostics();
                    }
                }
            }

            bool createdNew = false;
            Mutex mutex = null;
            EventWaitHandle wakeEvent = null;

            try
            {
                mutex = new Mutex(true, SingleInstanceMutexName, out createdNew);
                try
                {
                    wakeEvent = EventWaitHandle.OpenExisting(ShowWindowEventName);
                }
                catch (WaitHandleCannotBeOpenedException)
                {
                    wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName);
                }

                if (!createdNew)
                {
                    if (!forceMinimized && !isAutoStart && wakeEvent != null)
                    {
                        wakeEvent.Set();
                    }
                    return 0;
                }

                SpotHushApp app = new SpotHushApp(forceMinimized, isAutoStart, wakeEvent);
                return app.Run();
            }
            finally
            {
                if (createdNew && mutex != null)
                {
                    try { mutex.ReleaseMutex(); } catch { }
                }
                if (mutex != null) mutex.Dispose();
                if (wakeEvent != null) wakeEvent.Dispose();
            }
        }

        private static int RunDiagnostics()
        {
            Console.WriteLine("SpotHush Diagnostics");
            Console.WriteLine("====================");
            Console.WriteLine("Executable: " + StartupManager.GetExecutablePath());
            Console.WriteLine("AutoStartEnabled: " + StartupManager.HasActiveStartupEntry());

            SpotifyWindowInfo win = SpotifyWindowProbe.Probe();
            Console.WriteLine("SpotifyRunning: " + win.IsRunning);
            Console.WriteLine("SpotifyProcessCount: " + win.ProcessIds.Count);
            Console.WriteLine("SpotifyWindowVisible: " + win.HasVisibleWindow);
            Console.WriteLine("SpotifyWindowTitle: " + win.WindowTitle);

            SmtcProbe smtc = new SmtcProbe();
            SmtcInfo smtcInfo = smtc.Probe();
            Console.WriteLine("SmtcAvailable: " + smtcInfo.Available);
            Console.WriteLine("SmtcHasSpotifySession: " + smtcInfo.HasSession);
            Console.WriteLine("SmtcStatus: " + smtcInfo.PlaybackStatus);
            Console.WriteLine("SmtcTitle: " + smtcInfo.Title);
            Console.WriteLine("SmtcArtist: " + smtcInfo.Artist);
            Console.WriteLine("SmtcAlbum: " + smtcInfo.Album);
            Console.WriteLine(string.Format("SmtcControls: has={0}, next={1}, prev={2}, seek={3}, dur={4:0.0}s",
                smtcInfo.HasControls, smtcInfo.IsNextEnabled, smtcInfo.IsPrevEnabled, smtcInfo.IsSeekEnabled, smtcInfo.DurationSeconds));

            try
            {
                AudioController audio = new AudioController();
                List<SystemAudioSessionInfo> all = audio.ListAllSessionsForDiagnostics();
                Console.WriteLine("CoreAudioSessionCount: " + all.Count);
                for (int i = 0; i < all.Count; i++)
                {
                    SystemAudioSessionInfo s = all[i];
                    Console.WriteLine(string.Format(
                        "  Session[{0}]: pid={1}, name={2}, state={3}, muted={4}, vol={5:0.00}, peak={6:0.000}",
                        i, s.ProcessId, s.ProcessName, s.State, s.IsMuted, s.Volume, s.Peak));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("CoreAudioError: " + ex.Message);
                return 2;
            }

            return 0;
        }
    }
}
