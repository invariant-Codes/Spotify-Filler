# SpotHush V1.0.0

**Automatic, zero-dependency Spotify ad muter for Windows.**

SpotHush runs silently in the background like an inbuilt Spotify feature. The moment you open Spotify, it automatically detects when an advertisement starts, mutes (or softly lowers) only Spotify's Windows audio session, and smoothly unmutes the instant your music resumes.

- **~142 KB standalone `.exe`** — compiled with the built-in Windows .NET Framework C# compiler (`csc.exe`). No Python, no Electron, no Node, no installer bloat, no administrator rights required.
- **Set it and forget it** — sits silently in the system tray in ultra-low-CPU **Standby** mode and wakes up automatically whenever Spotify starts.
- **Smart multi-signal detection** — combines Spotify window title inspection, Windows System Media Transport Controls (SMTC), and Core Audio (WASAPI) playback state to avoid false muting on podcasts, brief track transitions, or songs titled "Advertisement".
- **Safe audio restoration** — remembers if *you* manually muted Spotify before an ad, handles ducking volume restore accurately, handles device switches (headphones/Bluetooth), and always restores audio if you pause protection or quit.
- **Supports both Spotify Desktop & Microsoft Store Spotify**.
- **Clean local-only behavior** — only toggles Windows' own per-app volume mixer for Spotify. Never patches Spotify binaries, injects DLLs, or touches network traffic.

---

## Quick Start (Build & Install)

Requires **Windows 10 or 11** (uses the built-in `.NET Framework 4.x` compiler — nothing extra to install).

```powershell
git clone https://github.com/invariant-Codes/Spotify_Ad_Muter.git
cd Spotify_Ad_Muter

# Build SpotHush.exe and run the unit test suite
.\build.ps1 -Test

# Optional: Install to %LocalAppData%\Programs\SpotHush,
# enable Automatic Mode (run silently on Windows login), and start right now
.\install.ps1
```

Or simply run `.\dist\SpotHush.exe` directly as a portable app and click **Turn On** on the dashboard banner to enable Automatic Mode!

### Uninstall

```powershell
.\uninstall.ps1
```

This stops SpotHush, removes the Windows login startup entry, removes the Start Menu shortcut, and deletes `%LocalAppData%\Programs\SpotHush`. (Your saved settings/stats remain in `%AppData%\SpotHush` if you ever reinstall.)

---

## Features

| Feature | Details |
| --- | --- |
| **Automatic Mode** | Runs silently in the system tray from Windows sign-in (`HKCU\...\Run`, no admin needed) and auto-attaches whenever Spotify opens. |
| **Local Songs During Ads (v1.1)** | Insert your own local songs (`.mp3`, `.wav`, `.m4a`, `.aac`, `.wma`, `.flac`) or an entire folder beforehand—SpotHush mutes Spotify and plays them in **queue order** (with reorderable `↑`/`↓` controls) or **random (shuffle)**, resuming right where each song paused across ad breaks. |
| **Instant Mute or Soft Lower** | Fully mute ads (default) or duck Spotify's volume to 0–40% while an ad plays, then restore your exact previous volume. |
| **Unmute Safety Delay** | Configurable 0–2000 ms tail delay (default `450 ms`) so back-to-back ads stay seamlessly muted and you don't catch the last fraction of a second. |
| **SMTC Control-Lock Detection** | Detects sponsor/brand-named audio and video ads that disable skip (`Next`/`Previous`) and seek controls—even when Spotify doesn't display `"Advertisement"`—while safely sparing real songs if you hit the skip limit. |
| **Podcast & Song Protection** | Uses Windows SMTC metadata so podcasts without `" - "` separators or real songs titled `"Advertisement"` aren't falsely muted. |
| **Multi-Locale Ad Labels** | Recognizes built-in Spotify ad titles across English, Spanish, Portuguese, French, German, Italian, Dutch, Polish, Swedish, Turkish, Russian, Japanese, Korean, and Chinese. |
| **Custom Keywords** | Add your own exact titles or `contains:<phrase>` rules in Settings. |
| **Live Stats & History** | Tracks ads muted today / all time, silence saved, and recent ad breaks (stored locally in `%AppData%\SpotHush`). |
| **Test Mute / Ad Break (3s)** | One-click test button to verify audio muting—or local song replacement—immediately without waiting for an ad. |
| **Color-Coded Tray Icon** | Emerald = Protecting, Amber = Ad Muted, Gray = Standby / Paused. Right-click for quick controls. |

---

## How It Works

```text
Spotify.exe (Standalone or Store)
   │
   ├──► SpotifyWindowProbe   (reads visible Chromium window title)
   ├──► SmtcProbe            (late-bound Windows SMTC title/artist/album/controls/duration)
   └──► AudioController      (WASAPI IAudioSessionManager2 peak/state/mute/volume)
               │
               ▼
          AdDetector         (multi-signal classifier + debounce + tail delay)
               │
               ▼
          GuardEngine        (mutes/ducks only Spotify sessions; restores cleanly)
```

1. **Standby (`1.5s` poll)** when Spotify is closed — virtually 0% CPU.
2. **Active (`250ms` poll)** the moment Spotify launches.
3. Exact ad titles (e.g. `Advertisement`, `Learn more`, `Werbung`, `Anuncio`) mute **immediately** unless SMTC confirms a real song with a real artist name and the same title.
4. Sponsor-named ads with locked SMTC controls (`next=False`, `prev=False`, and `seek=False` — or empty album with duration `<= 60s`) wait **450 ms** and mute automatically.
5. Generic `"Spotify"` / `"Spotify Free"` titles during active playback wait **650 ms** before muting so brief song-transition flickers never cause false mutes.
6. When a real track returns, SpotHush waits the configured **unmute safety delay** (default `450 ms`), resets seamlessly if another ad starts back-to-back, and otherwise restores Spotify's exact prior audio state.

---

## CLI Flags

| Flag | Purpose |
| --- | --- |
| `--minimized` | Start hidden in the system tray |
| `--autostart` | Used by the Windows startup entry (honors the *Start minimized* setting) |
| `--enable-autostart` | Register Windows startup entry and exit |
| `--disable-autostart` | Remove Windows startup entry and exit |
| `--diagnose` | Print Spotify window, SMTC, and Core Audio session diagnostics |

---

## Building & Testing

```powershell
# Build dist\SpotHush.exe
.\build.ps1

# Build + compile & run unit tests (AdDetector, Storage, Config, live audio/SMTC smoke checks)
.\build.ps1 -Test
```

Every push to `main` or pull request runs `.github/workflows/build.yml` on `windows-latest` to compile `dist/SpotHush.exe`, run the unit test suite, and attach the build artifact. Pushing a version tag like `v1.0.0` automatically publishes a GitHub Release with `SpotHush.exe` attached.

---

## Project Structure

```text
spothush/
├── src/
│   ├── Program.cs              # Entry point, single-instance Mutex & IPC wake, CLI flags
│   ├── App.cs                  # WPF app lifecycle, tray/engine wiring, clean exit restore
│   ├── MainWindow.cs           # Dark WPF dashboard & settings UI (zero external XAML files)
│   ├── TrayIconHelper.cs       # Programmatic color-coded tray icon & dark context menu
│   ├── LocalAudioPlayer.cs     # WPF MediaPlayer wrapper with smooth fade & position resume
│   ├── LocalPlaylistManager.cs # Pure queue/random track cursor & folder scanner
│   ├── GuardEngine.cs          # Background poll loop, mute/duck/replace lifecycle, stats
│   ├── AdDetector.cs           # Pure, unit-testable multi-signal ad detection state machine
│   ├── AudioController.cs      # Windows Core Audio (WASAPI) COM interop
│   ├── SmtcProbe.cs            # Late-bound Windows SMTC reader with graceful fallback
│   ├── SpotifyWindowProbe.cs   # Win32 EnumWindows probe for Spotify desktop/Store windows
│   ├── NativeMethods.cs        # Win32 & DWM dark title bar P/Invoke
│   ├── StartupManager.cs       # HKCU Windows startup registration
│   ├── Storage.cs              # Atomic JSON persistence (%AppData%\SpotHush)
│   └── Models.cs               # Shared data contracts & enums
├── tests/
│   └── AdDetectorTests.cs      # Self-contained unit & smoke test runner
├── .github/workflows/build.yml # CI build, test & release workflow
├── app.manifest                # Per-Monitor V2 DPI awareness & asInvoker manifest
├── build.ps1                   # Zero-dependency build script (uses built-in csc.exe)
├── install.ps1                 # One-command install + auto-start + silent launch
├── uninstall.ps1               # Clean uninstall
└── LICENSE                     # MIT
```

---

## Safety & Privacy

- **100% local, zero network calls**: SpotHush makes no internet requests, sends no telemetry, and never asks for your Spotify credentials.
- **No administrator privileges**: Runs as a standard user (`asInvoker` in `app.manifest`).
- **Non-invasive audio control**: Never patches Spotify binaries, injects DLLs, edits your `hosts` file, or blocks network requests. It only reads standard Windows window/SMTC info and toggles Windows' built-in per-app volume mixer mute switch (`ISimpleAudioVolume`) for Spotify.
- **Minimal local storage**: Only writes settings (`config.json`), ad counters (`stats.json`), and a compact transition log (`events.log`, capped at `200 KB`) inside `%AppData%\SpotHush`. Nothing leaves your PC.
- **SmartScreen note for prebuilt releases**: Because `SpotHush.exe` is not signed with a paid code-signing certificate, Windows Defender SmartScreen may show *"Windows protected your PC"* on downloaded release binaries. You can always inspect the source and compile locally in one command with `.\build.ps1`.
- **Account note**: While local OS volume muting does not modify Spotify or prevent ad delivery, Spotify's Terms of Service broadly restrict interfering with or avoiding ads—so use at your own discretion.

---

## What's New in v1.1

- **Local song playback during ads**: Open **Settings → Audio handling → Play my local songs during ads**, insert 1 or more songs (or a folder), pick **In queue order** or **Random (shuffle)**, preview your tracks, and tune local volume independently. Smooth fade-in/fade-out and position resume keep songs feeling seamless across ad breaks.

---

## Disclaimer

SpotHush is an independent open-source utility and is **not** affiliated with, endorsed by, or sponsored by Spotify. It simply automates Windows' built-in per-application volume mute control for the Spotify desktop client on your local machine.

## License

[MIT](LICENSE)
