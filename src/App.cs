using System;
using System.Threading;
using System.Windows;

namespace SpotHush
{
    public sealed class SpotHushApp : Application
    {
        private readonly bool _forceMinimized;
        private readonly bool _isAutoStart;
        private readonly EventWaitHandle _showSignal;

        private GuardEngine _engine;
        private LocalAudioPlayer _fillerPlayer;
        private TrayIconHelper _tray;
        private MainWindow _window;
        private RegisteredWaitHandle _wakeWaitHandle;
        private bool _shuttingDown;

        public SpotHushApp(bool forceMinimized, bool isAutoStart, EventWaitHandle showSignal)
        {
            _forceMinimized = forceMinimized;
            _isAutoStart = isAutoStart;
            _showSignal = showSignal;
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            AppConfig config = Storage.LoadConfig();
            AppStats stats = Storage.LoadStats();

            _fillerPlayer = new LocalAudioPlayer(Dispatcher);
            _engine = new GuardEngine(config, stats, _fillerPlayer);
            _tray = new TrayIconHelper();
            _window = new MainWindow(_engine, _tray, _fillerPlayer);

            _tray.OpenRequested += delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate { _window.ShowAndFocus(); }));
            };

            _tray.ToggleProtectionRequested += delegate
            {
                _engine.SetProtectionEnabled(!_engine.ProtectionEnabled);
            };

            _tray.TestMuteRequested += delegate
            {
                _engine.TriggerTestMute();
            };

            _tray.ToggleAutoStartRequested += delegate
            {
                bool current = StartupManager.HasActiveStartupEntry();
                string err;
                StartupManager.SetAutoStart(!current, out err);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    bool nowEnabled = StartupManager.HasActiveStartupEntry();
                    _tray.UpdateAutoStartChecked(nowEnabled);
                    _window.RefreshAutoStartIndicators();
                }));
            };

            _tray.ExitRequested += delegate
            {
                Dispatcher.BeginInvoke(new Action(RequestCleanShutdown));
            };

            _window.QuitRequested += delegate
            {
                RequestCleanShutdown();
            };

            _window.AutoStartChanged += delegate
            {
                _tray.UpdateAutoStartChecked(StartupManager.HasActiveStartupEntry());
            };

            _engine.StatusChanged += delegate(object sender, GuardStatusEventArgs status)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_shuttingDown) return;
                    bool autoEnabled = StartupManager.HasActiveStartupEntry();
                    _tray.UpdateStatus(status, autoEnabled);
                    _window.ApplyStatus(status);
                }));
            };

            _engine.AdNotification += delegate(object sender, string msg)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_shuttingDown) return;
                    _tray.ShowBalloon("SpotHush", msg);
                }));
            };

            if (_showSignal != null)
            {
                _wakeWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                    _showSignal,
                    delegate
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (!_shuttingDown && _window != null)
                            {
                                _window.ShowAndFocus();
                            }
                        }));
                    },
                    null,
                    -1,
                    false);
            }

            AppDomain.CurrentDomain.ProcessExit += delegate { SafeStopEngine(); };
            SessionEnding += delegate { SafeStopEngine(); };

            _engine.Start();

            bool hideInitially = _forceMinimized || (_isAutoStart && config.StartMinimized);
            if (!hideInitially)
            {
                _window.ShowAndFocus();
            }
        }

        private void RequestCleanShutdown()
        {
            if (_shuttingDown) return;
            _shuttingDown = true;

            try
            {
                if (_wakeWaitHandle != null)
                {
                    _wakeWaitHandle.Unregister(null);
                    _wakeWaitHandle = null;
                }
            }
            catch
            {
            }

            SafeStopEngine();

            if (_window != null)
            {
                _window.PrepareForExit();
                _window.Close();
            }

            if (_tray != null)
            {
                _tray.Dispose();
                _tray = null;
            }

            if (_fillerPlayer != null)
            {
                _fillerPlayer.Dispose();
                _fillerPlayer = null;
            }

            Shutdown(0);
        }

        private void SafeStopEngine()
        {
            try
            {
                if (_engine != null)
                {
                    _engine.StopAndRestore();
                }
            }
            catch
            {
            }
        }
    }
}
