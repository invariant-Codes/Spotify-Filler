using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SpotHush
{
    public sealed class MainWindow : Window
    {
        private static readonly Color BgWindow = Color.FromRgb(15, 17, 21);
        private static readonly Color BgCard = Color.FromRgb(23, 26, 33);
        private static readonly Color BgElevated = Color.FromRgb(31, 36, 46);
        private static readonly Color BorderSubtle = Color.FromRgb(42, 48, 60);
        private static readonly Color AccentEmerald = Color.FromRgb(29, 185, 84);
        private static readonly Color AccentEmeraldHover = Color.FromRgb(36, 209, 97);
        private static readonly Color AccentAmber = Color.FromRgb(245, 158, 11);
        private static readonly Color AccentAmberBg = Color.FromRgb(38, 30, 16);
        private static readonly Color AccentSlate = Color.FromRgb(107, 114, 128);
        private static readonly Color TextPrimary = Color.FromRgb(243, 244, 246);
        private static readonly Color TextSecondary = Color.FromRgb(156, 163, 175);
        private static readonly Color TextMuted = Color.FromRgb(107, 114, 128);

        private readonly GuardEngine _engine;
        private readonly TrayIconHelper _tray;
        private bool _allowClose;
        private int _lastEventsSignature = -1;

        // Navigation & views
        private Button _tabDashboardBtn;
        private Button _tabSettingsBtn;
        private FrameworkElement _dashboardView;
        private FrameworkElement _settingsView;

        // Auto-start banner & chip
        private Border _autoStartBanner;
        private Border _autoModeHeaderChip;
        private TextBlock _autoModeChipText;

        // Hero status card
        private Border _heroCard;
        private Border _heroIconCircle;
        private Path _heroIconPath;
        private TextBlock _heroHeadline;
        private TextBlock _heroSubline;
        private Border _liveBadge;
        private TextBlock _liveBadgeText;
        private TextBlock _trackTitleText;
        private TextBlock _trackArtistText;
        private Border _smtcTag;
        private Border _wasapiTag;
        private Button _toggleProtectBtn;
        private Button _testMuteBtn;

        // Stats
        private TextBlock _todayAdsValue;
        private TextBlock _totalAdsSub;
        private TextBlock _todayTimeValue;
        private TextBlock _totalTimeSub;

        // History
        private StackPanel _historyPanel;
        private TextBlock _historyEmptyText;

        // Settings controls
        private CheckBox _chkAutoStart;
        private CheckBox _chkStartMinimized;
        private CheckBox _chkNotifications;
        private RadioButton _radMuteMode;
        private RadioButton _radDuckMode;
        private StackPanel _duckPanel;
        private Slider _sliderDuckVol;
        private TextBlock _lblDuckVol;
        private Slider _sliderUnmuteDelay;
        private TextBlock _lblUnmuteDelay;
        private CheckBox _chkGenericHeuristic;
        private CheckBox _chkUseSmtc;
        private TextBox _txtCustomKeywords;
        private TextBlock _lblSaveFeedback;

        public event EventHandler QuitRequested;
        public event EventHandler AutoStartChanged;

        public MainWindow(GuardEngine engine, TrayIconHelper tray)
        {
            _engine = engine;
            _tray = tray;

            Title = "SpotHush — Automatic Spotify Ad Muter";
            Width = 520;
            Height = 730;
            MinWidth = 460;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = BrushOf(BgWindow);
            Foreground = BrushOf(TextPrimary);
            FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            InstallDarkControlStyles();
            BuildLayout();
            LoadSettingsIntoUi();
            RefreshAutoStartIndicators();

            SourceInitialized += delegate
            {
                WindowInteropHelper helper = new WindowInteropHelper(this);
                NativeMethods.TryApplyDarkTitleBar(helper.Handle);
            };

            Closing += HandleClosing;
        }

        public void PrepareForExit()
        {
            _allowClose = true;
        }

        public void ShowAndFocus()
        {
            if (!IsVisible)
            {
                Show();
            }
            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
            try
            {
                WindowInteropHelper helper = new WindowInteropHelper(this);
                NativeMethods.SetForegroundWindow(helper.Handle);
            }
            catch
            {
            }
            RefreshAutoStartIndicators();
        }

        public void ApplyStatus(GuardStatusEventArgs status)
        {
            if (status == null) return;

            Color accent = AccentSlate;
            Color cardBorder = BorderSubtle;
            Color cardBg = BgCard;
            string badgeLabel = "STANDBY";
            string iconData = "M12,3A9,9 0 0,0 3,12A9,9 0 0,0 12,21A9,9 0 0,0 21,12C21,11.54 20.96,11.08 20.89,10.64C19.86,12.03 18.21,12.93 16.35,12.93C13.24,12.93 10.71,10.4 10.71,7.29C10.71,5.67 11.4,4.21 12.5,3.18C12.33,3.17 12.17,3.17 12,3.17V3Z";

            switch (status.State)
            {
                case GuardState.Listening:
                    accent = AccentEmerald;
                    badgeLabel = "ACTIVE";
                    iconData = "M12,2L4,5V11C4,16.55 7.42,21.74 12,23C16.58,21.74 20,16.55 20,11V5L12,2M10,16.5L6.5,13L7.91,11.59L10,13.67L16.09,7.59L17.5,9L10,16.5Z";
                    break;
                case GuardState.AdMuted:
                    accent = AccentAmber;
                    cardBorder = Color.FromRgb(120, 82, 20);
                    cardBg = AccentAmberBg;
                    badgeLabel = status.ActiveAdSeconds >= 1
                        ? "MUTED " + FormatShortDuration(status.ActiveAdSeconds)
                        : "AD MUTED";
                    iconData = "M16.5,12C16.5,10.23 15.48,8.71 14,7.97V10.18L16.45,12.63C16.48,12.43 16.5,12.22 16.5,12M19,12C19,12.94 18.8,13.82 18.46,14.64L19.97,16.15C20.63,14.91 21,13.5 21,12C21,7.72 18,4.14 14,3.23V5.29C16.89,6.15 19,8.83 19,12M4.27,3L3,4.27L7.73,9H3V15H7L12,20V13.27L16.25,17.53C15.58,18.04 14.83,18.46 14,18.7V20.77C15.38,20.45 16.63,19.82 17.68,18.96L19.73,21L21,19.73L12,10.73L4.27,3M12,4L9.91,6.09L12,8.18V4Z";
                    break;
                case GuardState.TestingMute:
                    accent = AccentAmber;
                    cardBorder = Color.FromRgb(120, 82, 20);
                    cardBg = AccentAmberBg;
                    badgeLabel = "TESTING";
                    iconData = "M16.5,12C16.5,10.23 15.48,8.71 14,7.97V10.18L16.45,12.63C16.48,12.43 16.5,12.22 16.5,12M4.27,3L3,4.27L7.73,9H3V15H7L12,20V13.27L19.73,21L21,19.73L12,10.73L4.27,3Z";
                    break;
                case GuardState.Paused:
                    accent = Color.FromRgb(148, 163, 184);
                    badgeLabel = "PAUSED";
                    iconData = "M14,19H18V5H14M6,19H10V5H6V19Z";
                    break;
                case GuardState.ProtectionPaused:
                    accent = Color.FromRgb(156, 163, 175);
                    badgeLabel = "OFF";
                    iconData = "M14,19H18V5H14M6,19H10V5H6V19Z";
                    break;
                default:
                    accent = AccentSlate;
                    badgeLabel = "STANDBY";
                    break;
            }

            _heroCard.Background = BrushOf(cardBg);
            _heroCard.BorderBrush = BrushOf(cardBorder);
            _heroIconCircle.Background = BrushOf(Color.FromArgb(42, accent.R, accent.G, accent.B));
            _heroIconCircle.BorderBrush = BrushOf(Color.FromArgb(130, accent.R, accent.G, accent.B));
            _heroIconPath.Data = Geometry.Parse(iconData);
            _heroIconPath.Fill = BrushOf(accent);

            _heroHeadline.Text = status.Headline ?? "";
            _heroSubline.Text = status.Subline ?? "";

            _liveBadge.Background = BrushOf(Color.FromArgb(40, accent.R, accent.G, accent.B));
            _liveBadge.BorderBrush = BrushOf(Color.FromArgb(120, accent.R, accent.G, accent.B));
            _liveBadgeText.Text = badgeLabel;
            _liveBadgeText.Foreground = BrushOf(accent);

            _trackTitleText.Text = string.IsNullOrEmpty(status.CurrentTitle) ? "Spotify" : status.CurrentTitle;
            _trackArtistText.Text = string.IsNullOrEmpty(status.CurrentArtist) ? "" : status.CurrentArtist;

            _smtcTag.Opacity = status.SmtcConnected ? 1.0 : 0.35;
            _wasapiTag.Opacity = status.AudioSessions > 0 ? 1.0 : 0.35;

            _toggleProtectBtn.Content = status.ProtectionEnabled ? "Pause Protection" : "Resume Protection";
            _testMuteBtn.IsEnabled = status.SpotifyRunning;
            _testMuteBtn.Opacity = status.SpotifyRunning ? 1.0 : 0.45;

            if (status.Stats != null)
            {
                _todayAdsValue.Text = status.Stats.TodayAdsMuted.ToString();
                _totalAdsSub.Text = status.Stats.TotalAdsMuted + " all time";
                _todayTimeValue.Text = FormatFriendlyDuration(status.Stats.TodaySecondsSaved);
                _totalTimeSub.Text = FormatFriendlyDuration(status.Stats.TotalSecondsSaved) + " all time";

                RenderHistoryIfChanged(status.Stats.RecentEvents);
            }
        }

        public void RefreshAutoStartIndicators()
        {
            bool enabled = StartupManager.HasActiveStartupEntry();
            _autoStartBanner.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
            _autoModeHeaderChip.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            _autoModeChipText.Text = "Auto-Run ON";
            if (_chkAutoStart != null)
            {
                _chkAutoStart.IsChecked = enabled;
            }
        }

        private void HandleClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_allowClose) return;

            e.Cancel = true;
            Hide();

            AppConfig cfg = _engine.GetConfigSnapshot();
            if (!cfg.HideToTrayHintShown)
            {
                cfg.HideToTrayHintShown = true;
                _engine.UpdateConfig(cfg);
                if (_tray != null)
                {
                    _tray.ShowBalloon(
                        "SpotHush is running in the background",
                        "It stays in your system tray and automatically mutes Spotify ads.");
                }
            }
        }

        private void BuildLayout()
        {
            Grid root = new Grid();
            root.Margin = new Thickness(20, 16, 20, 14);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Content
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

            // Header bar
            Grid header = new Grid();
            header.Margin = new Thickness(0, 0, 0, 16);
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border logoBox = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(10),
                Background = BrushOf(Color.FromArgb(38, AccentEmerald.R, AccentEmerald.G, AccentEmerald.B)),
                BorderBrush = BrushOf(Color.FromArgb(140, AccentEmerald.R, AccentEmerald.G, AccentEmerald.B)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 10, 0)
            };
            logoBox.Child = new Path
            {
                Data = Geometry.Parse("M12,3C7.03,3 3,7.03 3,12C3,16.97 7.03,21 12,21C16.97,21 21,16.97 21,12C21,7.03 16.97,3 12,3M16.5,12.5C15.2,11.7 13.5,11.2 11.7,11.2C10.5,11.2 9.2,11.4 8.1,11.8C7.7,11.9 7.3,11.7 7.2,11.3C7.1,10.9 7.3,10.5 7.7,10.4C9,10 10.4,9.8 11.8,9.8C13.8,9.8 15.8,10.3 17.3,11.3C17.6,11.5 17.7,11.9 17.5,12.3C17.3,12.6 16.8,12.7 16.5,12.5M15.8,15.3C14.7,14.6 13.2,14.2 11.6,14.2C10.5,14.2 9.4,14.4 8.5,14.7C8.2,14.8 7.8,14.6 7.7,14.3C7.6,13.9 7.8,13.6 8.1,13.5C9.2,13.1 10.4,12.9 11.7,12.9C13.5,12.9 15.2,13.4 16.5,14.2C16.8,14.4 16.9,14.8 16.7,15.1C16.5,15.4 16.1,15.5 15.8,15.3Z"),
                Fill = BrushOf(AccentEmerald),
                Stretch = Stretch.Uniform,
                Width = 20,
                Height = 20
            };
            brand.Children.Add(logoBox);

            StackPanel brandText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            StackPanel titleLine = new StackPanel { Orientation = Orientation.Horizontal };
            titleLine.Children.Add(new TextBlock
            {
                Text = "SpotHush",
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushOf(TextPrimary)
            });

            _autoModeHeaderChip = new Border
            {
                Margin = new Thickness(8, 2, 0, 0),
                Padding = new Thickness(7, 2, 7, 2),
                CornerRadius = new CornerRadius(99),
                Background = BrushOf(Color.FromArgb(35, AccentEmerald.R, AccentEmerald.G, AccentEmerald.B)),
                BorderBrush = BrushOf(Color.FromArgb(110, AccentEmerald.R, AccentEmerald.G, AccentEmerald.B)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center
            };
            _autoModeChipText = new TextBlock
            {
                Text = "Auto-Run ON",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushOf(AccentEmerald)
            };
            _autoModeHeaderChip.Child = _autoModeChipText;
            titleLine.Children.Add(_autoModeHeaderChip);

            brandText.Children.Add(titleLine);
            brandText.Children.Add(new TextBlock
            {
                Text = "Automatic Spotify ad muter",
                FontSize = 11.5,
                Foreground = BrushOf(TextSecondary)
            });
            brand.Children.Add(brandText);
            Grid.SetColumn(brand, 0);
            header.Children.Add(brand);

            // Segmented tabs
            Border tabShell = new Border
            {
                Background = BrushOf(BgCard),
                BorderBrush = BrushOf(BorderSubtle),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(3),
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel tabRow = new StackPanel { Orientation = Orientation.Horizontal };
            _tabDashboardBtn = CreateTabButton("Dashboard", true);
            _tabDashboardBtn.Click += delegate { SwitchTab(false); };
            _tabSettingsBtn = CreateTabButton("Settings", false);
            _tabSettingsBtn.Click += delegate { SwitchTab(true); };
            tabRow.Children.Add(_tabDashboardBtn);
            tabRow.Children.Add(_tabSettingsBtn);
            tabShell.Child = tabRow;
            Grid.SetColumn(tabShell, 1);
            header.Children.Add(tabShell);

            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // Content area
            Grid contentHost = new Grid();
            _dashboardView = BuildDashboardView();
            _settingsView = BuildSettingsView();
            _settingsView.Visibility = Visibility.Collapsed;
            contentHost.Children.Add(_dashboardView);
            contentHost.Children.Add(_settingsView);
            Grid.SetRow(contentHost, 1);
            root.Children.Add(contentHost);

            // Footer
            Grid footer = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            footer.Children.Add(new TextBlock
            {
                Text = "Closing this window keeps SpotHush guarding silently in the system tray.",
                FontSize = 11,
                Foreground = BrushOf(TextMuted),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            Button quitBtn = CreateGhostButton("Quit", TextSecondary);
            quitBtn.Padding = new Thickness(12, 5, 12, 5);
            quitBtn.FontSize = 11.5;
            quitBtn.Click += delegate
            {
                EventHandler h = QuitRequested;
                if (h != null) h(this, EventArgs.Empty);
            };
            Grid.SetColumn(quitBtn, 1);
            footer.Children.Add(quitBtn);

            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            Content = root;
        }

        private FrameworkElement BuildDashboardView()
        {
            ScrollViewer scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            StackPanel stack = new StackPanel { Margin = new Thickness(0, 0, 4, 0) };

            // One-click Automatic Mode banner (hidden once auto-start is enabled).
            _autoStartBanner = new Border
            {
                Background = BrushOf(Color.FromRgb(18, 34, 25)),
                BorderBrush = BrushOf(Color.FromRgb(36, 118, 66)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid bannerGrid = new Grid();
            bannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel bannerText = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            bannerText.Children.Add(new TextBlock
            {
                Text = "Make it feel built into Spotify",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushOf(TextPrimary)
            });
            bannerText.Children.Add(new TextBlock
            {
                Text = "Turn on Automatic Mode so SpotHush runs silently whenever Spotify opens.",
                FontSize = 11.5,
                Foreground = BrushOf(Color.FromRgb(180, 214, 192)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(bannerText, 0);
            bannerGrid.Children.Add(bannerText);

            Button enableAutoBtn = CreateAccentButton("Turn On");
            enableAutoBtn.VerticalAlignment = VerticalAlignment.Center;
            enableAutoBtn.Padding = new Thickness(14, 7, 14, 7);
            enableAutoBtn.Click += delegate
            {
                string err;
                if (!StartupManager.SetAutoStart(true, out err))
                {
                    MessageBox.Show(this, "Could not enable Windows startup: " + err, "SpotHush", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                RefreshAutoStartIndicators();
                RaiseAutoStartChanged();
            };
            Grid.SetColumn(enableAutoBtn, 1);
            bannerGrid.Children.Add(enableAutoBtn);
            _autoStartBanner.Child = bannerGrid;
            stack.Children.Add(_autoStartBanner);

            // Hero Status Card
            _heroCard = new Border
            {
                Background = BrushOf(BgCard),
                BorderBrush = BrushOf(BorderSubtle),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(18, 16, 18, 16),
                Margin = new Thickness(0, 0, 0, 12)
            };

            StackPanel heroStack = new StackPanel();
            Grid heroTop = new Grid();
            heroTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            heroTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heroTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _heroIconCircle = new Border
            {
                Width = 48,
                Height = 48,
                CornerRadius = new CornerRadius(24),
                Background = BrushOf(Color.FromArgb(40, AccentSlate.R, AccentSlate.G, AccentSlate.B)),
                BorderBrush = BrushOf(Color.FromArgb(120, AccentSlate.R, AccentSlate.G, AccentSlate.B)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 14, 0)
            };
            _heroIconPath = new Path
            {
                Width = 24,
                Height = 24,
                Stretch = Stretch.Uniform,
                Fill = BrushOf(AccentSlate)
            };
            _heroIconCircle.Child = _heroIconPath;
            Grid.SetColumn(_heroIconCircle, 0);
            heroTop.Children.Add(_heroIconCircle);

            StackPanel heroTitles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _heroHeadline = new TextBlock
            {
                Text = "Waiting for Spotify",
                FontSize = 19,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushOf(TextPrimary)
            };
            _heroSubline = new TextBlock
            {
                Text = "Protection activates automatically when Spotify opens.",
                FontSize = 12,
                Foreground = BrushOf(TextSecondary),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            };
            heroTitles.Children.Add(_heroHeadline);
            heroTitles.Children.Add(_heroSubline);
            Grid.SetColumn(heroTitles, 1);
            heroTop.Children.Add(heroTitles);

            _liveBadge = new Border
            {
                Padding = new Thickness(9, 4, 9, 4),
                CornerRadius = new CornerRadius(99),
                Background = BrushOf(BgElevated),
                BorderBrush = BrushOf(BorderSubtle),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Top
            };
            _liveBadgeText = new TextBlock
            {
                Text = "STANDBY",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = BrushOf(AccentSlate)
            };
            _liveBadge.Child = _liveBadgeText;
            Grid.SetColumn(_liveBadge, 2);
            heroTop.Children.Add(_liveBadge);

            heroStack.Children.Add(heroTop);

            // Now playing readout strip
            Border trackStrip = new Border
            {
                Background = BrushOf(Color.FromRgb(18, 20, 26)),
                BorderBrush = BrushOf(Color.FromRgb(36, 41, 51)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 14, 0, 14)
            };
            Grid trackGrid = new Grid();
            trackGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            trackGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel trackText = new StackPanel();
            _trackTitleText = new TextBlock
            {
                Text = "Spotify is not running",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushOf(TextPrimary),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _trackArtistText = new TextBlock
            {
                Text = "Standing by silently",
                FontSize = 11.5,
                Foreground = BrushOf(TextSecondary),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 0)
            };
            trackText.Children.Add(_trackTitleText);
            trackText.Children.Add(_trackArtistText);
            Grid.SetColumn(trackText, 0);
            trackGrid.Children.Add(trackText);

            StackPanel signalTags = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            _smtcTag = CreateMiniTag("SMTC");
            _wasapiTag = CreateMiniTag("AUDIO");
            _wasapiTag.Margin = new Thickness(6, 0, 0, 0);
            signalTags.Children.Add(_smtcTag);
            signalTags.Children.Add(_wasapiTag);
            Grid.SetColumn(signalTags, 1);
            trackGrid.Children.Add(signalTags);
            trackStrip.Child = trackGrid;
            heroStack.Children.Add(trackStrip);

            // Quick action row
            Grid btnRow = new Grid();
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _toggleProtectBtn = CreateSecondaryButton("Pause Protection");
            _toggleProtectBtn.Click += delegate
            {
                _engine.SetProtectionEnabled(!_engine.ProtectionEnabled);
            };
            Grid.SetColumn(_toggleProtectBtn, 0);
            btnRow.Children.Add(_toggleProtectBtn);

            _testMuteBtn = CreateSecondaryButton("Test Mute (3s)");
            _testMuteBtn.Click += delegate
            {
                _engine.TriggerTestMute();
            };
            Grid.SetColumn(_testMuteBtn, 2);
            btnRow.Children.Add(_testMuteBtn);

            heroStack.Children.Add(btnRow);
            _heroCard.Child = heroStack;
            stack.Children.Add(_heroCard);

            // Stats row
            Grid statsRow = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            statsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            statsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border cardAds = CreateStatCard("Ads muted today", out _todayAdsValue, out _totalAdsSub);
            Grid.SetColumn(cardAds, 0);
            statsRow.Children.Add(cardAds);

            Border cardTime = CreateStatCard("Silence saved today", out _todayTimeValue, out _totalTimeSub);
            Grid.SetColumn(cardTime, 2);
            statsRow.Children.Add(cardTime);
            stack.Children.Add(statsRow);

            // Recent activity card
            Border historyCard = new Border
            {
                Background = BrushOf(BgCard),
                BorderBrush = BrushOf(BorderSubtle),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16, 14, 16, 14)
            };
            StackPanel historyWrapper = new StackPanel();
            Grid histHeader = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            histHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            histHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            histHeader.Children.Add(new TextBlock
            {
                Text = "Recent activity",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushOf(TextPrimary),
                VerticalAlignment = VerticalAlignment.Center
            });

            Button clearBtn = CreateGhostButton("Clear", TextMuted);
            clearBtn.Padding = new Thickness(8, 3, 8, 3);
            clearBtn.FontSize = 11;
            clearBtn.Click += delegate
            {
                _engine.ClearStats();
                _lastEventsSignature = -1;
            };
            Grid.SetColumn(clearBtn, 1);
            histHeader.Children.Add(clearBtn);
            historyWrapper.Children.Add(histHeader);

            _historyEmptyText = new TextBlock
            {
                Text = "No ads muted yet. Just open Spotify and listen — SpotHush will mute ads and log them here automatically.",
                FontSize = 12,
                Foreground = BrushOf(TextMuted),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 4)
            };
            historyWrapper.Children.Add(_historyEmptyText);

            _historyPanel = new StackPanel();
            historyWrapper.Children.Add(_historyPanel);
            historyCard.Child = historyWrapper;
            stack.Children.Add(historyCard);

            scroll.Content = stack;
            return scroll;
        }

        private FrameworkElement BuildSettingsView()
        {
            ScrollViewer scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            StackPanel stack = new StackPanel { Margin = new Thickness(0, 0, 4, 0) };

            // Section 1: Automatic behavior
            Border autoCard = CreateSectionCard("Automatic behavior");
            StackPanel autoPanel = (StackPanel)autoCard.Child;

            _chkAutoStart = CreateDarkCheckBox("Automatic Mode — start silently with Windows", true);
            _chkAutoStart.ToolTip = "SpotHush runs quietly in the tray from login and activates whenever Spotify opens.";
            autoPanel.Children.Add(_chkAutoStart);

            _chkStartMinimized = CreateDarkCheckBox("Start minimized to system tray on Windows sign-in", true);
            autoPanel.Children.Add(_chkStartMinimized);

            _chkNotifications = CreateDarkCheckBox("Show tray notification when an ad is muted", false);
            autoPanel.Children.Add(_chkNotifications);
            stack.Children.Add(autoCard);

            // Section 2: Audio handling
            Border audioCard = CreateSectionCard("Audio handling");
            StackPanel audioPanel = (StackPanel)audioCard.Child;

            StackPanel modeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 10) };
            _radMuteMode = CreateDarkRadio("Instant mute (recommended)", "MuteModeGroup");
            _radMuteMode.Margin = new Thickness(0, 0, 20, 0);
            _radDuckMode = CreateDarkRadio("Soft lower (duck volume)", "MuteModeGroup");
            _radMuteMode.Checked += delegate { UpdateDuckVisibility(); };
            _radDuckMode.Checked += delegate { UpdateDuckVisibility(); };
            modeRow.Children.Add(_radMuteMode);
            modeRow.Children.Add(_radDuckMode);
            audioPanel.Children.Add(modeRow);

            _duckPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            Grid duckLabelRow = new Grid();
            duckLabelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            duckLabelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            duckLabelRow.Children.Add(new TextBlock { Text = "Ad volume level", FontSize = 12, Foreground = BrushOf(TextSecondary) });
            _lblDuckVol = new TextBlock { Text = "5%", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = BrushOf(TextPrimary) };
            Grid.SetColumn(_lblDuckVol, 1);
            duckLabelRow.Children.Add(_lblDuckVol);
            _duckPanel.Children.Add(duckLabelRow);

            _sliderDuckVol = new Slider
            {
                Minimum = 0,
                Maximum = 40,
                TickFrequency = 1,
                IsSnapToTickEnabled = true,
                Margin = new Thickness(0, 4, 0, 0)
            };
            _sliderDuckVol.ValueChanged += delegate
            {
                _lblDuckVol.Text = ((int)_sliderDuckVol.Value) + "%";
            };
            _duckPanel.Children.Add(_sliderDuckVol);
            audioPanel.Children.Add(_duckPanel);

            Grid delayLabelRow = new Grid();
            delayLabelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            delayLabelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            delayLabelRow.Children.Add(new TextBlock { Text = "Unmute safety delay (prevents ad tail blip)", FontSize = 12, Foreground = BrushOf(TextSecondary) });
            _lblUnmuteDelay = new TextBlock { Text = "450 ms", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = BrushOf(TextPrimary) };
            Grid.SetColumn(_lblUnmuteDelay, 1);
            delayLabelRow.Children.Add(_lblUnmuteDelay);
            audioPanel.Children.Add(delayLabelRow);

            _sliderUnmuteDelay = new Slider
            {
                Minimum = 0,
                Maximum = 2000,
                TickFrequency = 50,
                IsSnapToTickEnabled = true,
                Margin = new Thickness(0, 4, 0, 2)
            };
            _sliderUnmuteDelay.ValueChanged += delegate
            {
                _lblUnmuteDelay.Text = ((int)_sliderUnmuteDelay.Value) + " ms";
            };
            audioPanel.Children.Add(_sliderUnmuteDelay);
            stack.Children.Add(audioCard);

            // Section 3: Detection tuning
            Border detectCard = CreateSectionCard("Detection");
            StackPanel detectPanel = (StackPanel)detectCard.Child;

            _chkUseSmtc = CreateDarkCheckBox("Use Windows Media Controls (SMTC) to protect podcasts", true);
            detectPanel.Children.Add(_chkUseSmtc);

            _chkGenericHeuristic = CreateDarkCheckBox("Detect generic \"Spotify\" title while audio is playing", true);
            detectPanel.Children.Add(_chkGenericHeuristic);

            detectPanel.Children.Add(new TextBlock
            {
                Text = "Custom ad keywords (one per line; prefix with contains: for partial match)",
                FontSize = 11.5,
                Foreground = BrushOf(TextSecondary),
                Margin = new Thickness(0, 8, 0, 4)
            });

            _txtCustomKeywords = new TextBox
            {
                AcceptsReturn = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Height = 68,
                Background = BrushOf(BgWindow),
                Foreground = BrushOf(TextPrimary),
                BorderBrush = BrushOf(BorderSubtle),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                FontSize = 12,
                CaretBrush = BrushOf(AccentEmerald)
            };
            detectPanel.Children.Add(_txtCustomKeywords);
            stack.Children.Add(detectCard);

            // Save row
            Grid saveRow = new Grid { Margin = new Thickness(0, 2, 0, 4) };
            saveRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            saveRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            saveRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button openDataBtn = CreateGhostButton("Open Data Folder", TextSecondary);
            openDataBtn.Padding = new Thickness(10, 7, 10, 7);
            openDataBtn.Click += delegate
            {
                try
                {
                    string dir = Storage.DataDirectory;
                    if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
                    Process.Start("explorer.exe", dir);
                }
                catch
                {
                }
            };
            Grid.SetColumn(openDataBtn, 0);
            saveRow.Children.Add(openDataBtn);

            _lblSaveFeedback = new TextBlock
            {
                Text = "",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushOf(AccentEmerald),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 12, 0)
            };
            Grid.SetColumn(_lblSaveFeedback, 1);
            saveRow.Children.Add(_lblSaveFeedback);

            Button saveBtn = CreateAccentButton("Save Settings");
            saveBtn.Padding = new Thickness(18, 8, 18, 8);
            saveBtn.Click += SaveSettingsFromUi;
            Grid.SetColumn(saveBtn, 2);
            saveRow.Children.Add(saveBtn);
            stack.Children.Add(saveRow);

            scroll.Content = stack;
            return scroll;
        }

        private void LoadSettingsIntoUi()
        {
            AppConfig cfg = _engine.GetConfigSnapshot();
            _chkAutoStart.IsChecked = StartupManager.HasActiveStartupEntry();
            _chkStartMinimized.IsChecked = cfg.StartMinimized;
            _chkNotifications.IsChecked = cfg.ShowNotifications;
            _radMuteMode.IsChecked = cfg.MuteMode == MuteMode.Mute;
            _radDuckMode.IsChecked = cfg.MuteMode == MuteMode.Duck;
            _sliderDuckVol.Value = cfg.DuckVolumePercent;
            _lblDuckVol.Text = cfg.DuckVolumePercent + "%";
            _sliderUnmuteDelay.Value = cfg.UnmuteDelayMs;
            _lblUnmuteDelay.Text = cfg.UnmuteDelayMs + " ms";
            _chkUseSmtc.IsChecked = cfg.UseSmtc;
            _chkGenericHeuristic.IsChecked = cfg.EnableGenericTitleHeuristic;
            _txtCustomKeywords.Text = cfg.CustomAdKeywords != null
                ? string.Join(Environment.NewLine, cfg.CustomAdKeywords.ToArray())
                : "";
            UpdateDuckVisibility();
        }

        private void SaveSettingsFromUi(object sender, RoutedEventArgs e)
        {
            AppConfig cfg = _engine.GetConfigSnapshot();
            cfg.StartMinimized = _chkStartMinimized.IsChecked == true;
            cfg.ShowNotifications = _chkNotifications.IsChecked == true;
            cfg.MuteMode = _radDuckMode.IsChecked == true ? MuteMode.Duck : MuteMode.Mute;
            cfg.DuckVolumePercent = (int)_sliderDuckVol.Value;
            cfg.UnmuteDelayMs = (int)_sliderUnmuteDelay.Value;
            cfg.UseSmtc = _chkUseSmtc.IsChecked == true;
            cfg.EnableGenericTitleHeuristic = _chkGenericHeuristic.IsChecked == true;

            List<string> keywords = new List<string>();
            string[] lines = (_txtCustomKeywords.Text ?? "").Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                if (t.Length > 0) keywords.Add(t);
            }
            cfg.CustomAdKeywords = keywords;
            _engine.UpdateConfig(cfg);

            bool wantAutoStart = _chkAutoStart.IsChecked == true;
            string err;
            if (!StartupManager.SetAutoStart(wantAutoStart, out err))
            {
                _lblSaveFeedback.Text = "Saved (startup error)";
                _lblSaveFeedback.Foreground = BrushOf(AccentAmber);
                MessageBox.Show(this, "Settings saved, but Windows startup could not be updated: " + err, "SpotHush", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else
            {
                _lblSaveFeedback.Text = "Saved";
                _lblSaveFeedback.Foreground = BrushOf(AccentEmerald);
            }

            RefreshAutoStartIndicators();
            RaiseAutoStartChanged();
        }

        private void UpdateDuckVisibility()
        {
            if (_duckPanel != null)
            {
                _duckPanel.Visibility = _radDuckMode.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void SwitchTab(bool showSettings)
        {
            _dashboardView.Visibility = showSettings ? Visibility.Collapsed : Visibility.Visible;
            _settingsView.Visibility = showSettings ? Visibility.Visible : Visibility.Collapsed;
            _lblSaveFeedback.Text = "";

            StyleTabButton(_tabDashboardBtn, !showSettings);
            StyleTabButton(_tabSettingsBtn, showSettings);

            if (showSettings)
            {
                LoadSettingsIntoUi();
            }
        }

        private void RenderHistoryIfChanged(List<AdEvent> events)
        {
            int count = events != null ? events.Count : 0;
            int sig = count;
            if (count > 0 && events[0] != null)
            {
                sig = (count * 397) ^ (events[0].TimestampIso ?? "").GetHashCode();
            }
            if (sig == _lastEventsSignature) return;
            _lastEventsSignature = sig;

            _historyPanel.Children.Clear();
            if (count == 0)
            {
                _historyEmptyText.Visibility = Visibility.Visible;
                return;
            }

            _historyEmptyText.Visibility = Visibility.Collapsed;
            int shown = Math.Min(count, 10);
            for (int i = 0; i < shown; i++)
            {
                AdEvent ev = events[i];
                if (ev == null) continue;

                Border row = new Border
                {
                    Background = BrushOf(Color.FromRgb(18, 20, 26)),
                    BorderBrush = BrushOf(Color.FromRgb(34, 39, 49)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, i < shown - 1 ? 6 : 0)
                };
                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                StackPanel left = new StackPanel();
                left.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrEmpty(ev.DetectedTitle) ? "Advertisement" : ev.DetectedTitle,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = BrushOf(TextPrimary),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                left.Children.Add(new TextBlock
                {
                    Text = ev.GetLocalTime().ToString("HH:mm") + "  ·  " + (string.IsNullOrEmpty(ev.Reason) ? "Ad muted" : ev.Reason),
                    FontSize = 10.5,
                    Foreground = BrushOf(TextMuted)
                });
                Grid.SetColumn(left, 0);
                g.Children.Add(left);

                Border durPill = new Border
                {
                    Background = BrushOf(Color.FromArgb(30, AccentAmber.R, AccentAmber.G, AccentAmber.B)),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(7, 3, 7, 3),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                durPill.Child = new TextBlock
                {
                    Text = FormatFriendlyDuration(ev.DurationSeconds),
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = BrushOf(AccentAmber)
                };
                Grid.SetColumn(durPill, 1);
                g.Children.Add(durPill);

                row.Child = g;
                _historyPanel.Children.Add(row);
            }
        }

        private void RaiseAutoStartChanged()
        {
            EventHandler h = AutoStartChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private static Border CreateStatCard(string label, out TextBlock valueBlock, out TextBlock subBlock)
        {
            Border card = new Border
            {
                Background = BrushOf(BgCard),
                BorderBrush = BrushOf(BorderSubtle),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16, 13, 16, 13)
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11.5,
                Foreground = BrushOf(TextSecondary)
            });
            valueBlock = new TextBlock
            {
                Text = "0",
                FontSize = 26,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushOf(TextPrimary),
                Margin = new Thickness(0, 3, 0, 1)
            };
            subBlock = new TextBlock
            {
                Text = "0 all time",
                FontSize = 11,
                Foreground = BrushOf(TextMuted)
            };
            sp.Children.Add(valueBlock);
            sp.Children.Add(subBlock);
            card.Child = sp;
            return card;
        }

        private static Border CreateSectionCard(string title)
        {
            Border card = new Border
            {
                Background = BrushOf(BgCard),
                BorderBrush = BrushOf(BorderSubtle),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16, 13, 16, 13),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushOf(TextPrimary),
                Margin = new Thickness(0, 0, 0, 8)
            });
            card.Child = sp;
            return card;
        }

        private static Border CreateMiniTag(string label)
        {
            Border tag = new Border
            {
                Background = BrushOf(BgElevated),
                BorderBrush = BrushOf(BorderSubtle),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 2, 6, 2)
            };
            tag.Child = new TextBlock
            {
                Text = label,
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = BrushOf(TextSecondary)
            };
            return tag;
        }

        private static CheckBox CreateDarkCheckBox(string text, bool isChecked)
        {
            return new CheckBox
            {
                Content = text,
                IsChecked = isChecked,
                Foreground = BrushOf(TextPrimary),
                FontSize = 12,
                Margin = new Thickness(0, 3, 0, 6),
                Cursor = System.Windows.Input.Cursors.Hand
            };
        }

        private static RadioButton CreateDarkRadio(string text, string group)
        {
            return new RadioButton
            {
                Content = text,
                GroupName = group,
                Foreground = BrushOf(TextPrimary),
                FontSize = 12,
                Cursor = System.Windows.Input.Cursors.Hand
            };
        }

        private static Button CreateTabButton(string text, bool active)
        {
            Button btn = new Button
            {
                Content = text,
                Padding = new Thickness(12, 5, 12, 5),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = CreateRoundedButtonTemplate(7)
            };
            StyleTabButton(btn, active);
            return btn;
        }

        private static void StyleTabButton(Button btn, bool active)
        {
            btn.Background = active ? BrushOf(BgElevated) : Brushes.Transparent;
            btn.Foreground = active ? BrushOf(TextPrimary) : BrushOf(TextSecondary);
        }

        private static Button CreateAccentButton(string text)
        {
            Button btn = new Button
            {
                Content = text,
                Background = BrushOf(AccentEmerald),
                Foreground = BrushOf(Color.FromRgb(10, 14, 12)),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(14, 8, 14, 8),
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = CreateRoundedButtonTemplate(9)
            };
            btn.MouseEnter += delegate { btn.Background = BrushOf(AccentEmeraldHover); };
            btn.MouseLeave += delegate { btn.Background = BrushOf(AccentEmerald); };
            return btn;
        }

        private static Button CreateSecondaryButton(string text)
        {
            Button btn = new Button
            {
                Content = text,
                Background = BrushOf(BgElevated),
                Foreground = BrushOf(TextPrimary),
                BorderBrush = BrushOf(BorderSubtle),
                BorderThickness = new Thickness(1),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(12, 9, 12, 9),
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = CreateRoundedButtonTemplate(9)
            };
            btn.MouseEnter += delegate { btn.Background = BrushOf(Color.FromRgb(41, 48, 61)); };
            btn.MouseLeave += delegate { btn.Background = BrushOf(BgElevated); };
            return btn;
        }

        private static Button CreateGhostButton(string text, Color fg)
        {
            Button btn = new Button
            {
                Content = text,
                Background = Brushes.Transparent,
                Foreground = BrushOf(fg),
                BorderBrush = BrushOf(BorderSubtle),
                BorderThickness = new Thickness(1),
                FontSize = 11.5,
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = CreateRoundedButtonTemplate(8)
            };
            btn.MouseEnter += delegate { btn.Background = BrushOf(BgElevated); };
            btn.MouseLeave += delegate { btn.Background = Brushes.Transparent; };
            return btn;
        }

        private static ControlTemplate CreateRoundedButtonTemplate(double radius)
        {
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);

            template.VisualTree = border;
            return template;
        }

        private void InstallDarkControlStyles()
        {
            // Minimal dark pill ScrollBar style (removes classic bright Windows scrollbar chrome).
            string scrollBarXaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ScrollBar}'>" +
                "<Setter Property='OverridesDefaultStyle' Value='True'/>" +
                "<Setter Property='Width' Value='6'/>" +
                "<Setter Property='MinWidth' Value='6'/>" +
                "<Setter Property='Background' Value='Transparent'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type ScrollBar}'>" +
                "<Grid Background='Transparent'>" +
                "<Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                "<Track.DecreaseRepeatButton>" +
                "<RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/>" +
                "</Track.DecreaseRepeatButton>" +
                "<Track.IncreaseRepeatButton>" +
                "<RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/>" +
                "</Track.IncreaseRepeatButton>" +
                "<Track.Thumb>" +
                "<Thumb>" +
                "<Thumb.Template>" +
                "<ControlTemplate TargetType='{x:Type Thumb}'>" +
                "<Border CornerRadius='3' Background='#3A4252' Margin='0,2,0,2'/>" +
                "</ControlTemplate>" +
                "</Thumb.Template>" +
                "</Thumb>" +
                "</Track.Thumb>" +
                "</Track>" +
                "</Grid>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>";

            Style darkScrollBarStyle = (Style)System.Windows.Markup.XamlReader.Parse(scrollBarXaml);
            Resources.Add(typeof(ScrollBar), darkScrollBarStyle);

            // Sleek dark emerald Slider style matching SpotHush dashboard palette.
            string sliderXaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Slider}'>" +
                "<Setter Property='Focusable' Value='True'/>" +
                "<Setter Property='Height' Value='22'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type Slider}'>" +
                "<Grid VerticalAlignment='Center'>" +
                "<Border Height='4' CornerRadius='2' Background='#2B313E' VerticalAlignment='Center'/>" +
                "<Track x:Name='PART_Track'>" +
                "<Track.DecreaseRepeatButton>" +
                "<RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>" +
                "<RepeatButton.Template>" +
                "<ControlTemplate TargetType='{x:Type RepeatButton}'>" +
                "<Border Height='4' CornerRadius='2' Background='#1DB954' VerticalAlignment='Center'/>" +
                "</ControlTemplate>" +
                "</RepeatButton.Template>" +
                "</RepeatButton>" +
                "</Track.DecreaseRepeatButton>" +
                "<Track.IncreaseRepeatButton>" +
                "<RepeatButton Command='Slider.IncreaseLarge' Opacity='0' Focusable='False'/>" +
                "</Track.IncreaseRepeatButton>" +
                "<Track.Thumb>" +
                "<Thumb Width='14' Height='14' Cursor='Hand'>" +
                "<Thumb.Template>" +
                "<ControlTemplate TargetType='{x:Type Thumb}'>" +
                "<Ellipse Fill='#1DB954' Stroke='#0F1115' StrokeThickness='2'/>" +
                "</ControlTemplate>" +
                "</Thumb.Template>" +
                "</Thumb>" +
                "</Track.Thumb>" +
                "</Track>" +
                "</Grid>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>";

            Style darkSliderStyle = (Style)System.Windows.Markup.XamlReader.Parse(sliderXaml);
            Resources.Add(typeof(Slider), darkSliderStyle);
        }

        private static SolidColorBrush BrushOf(Color color)
        {
            SolidColorBrush b = new SolidColorBrush(color);
            b.Freeze();
            return b;
        }

        private static string FormatShortDuration(double seconds)
        {
            int total = Math.Max(0, (int)Math.Round(seconds));
            int m = total / 60;
            int s = total % 60;
            return string.Format("{0}:{1:00}", m, s);
        }

        private static string FormatFriendlyDuration(double seconds)
        {
            int total = Math.Max(0, (int)Math.Round(seconds));
            if (total < 60) return total + "s";
            int m = total / 60;
            int s = total % 60;
            if (m < 60) return s > 0 ? m + "m " + s + "s" : m + "m";
            int h = m / 60;
            int remM = m % 60;
            return h + "h " + remM + "m";
        }
    }
}
