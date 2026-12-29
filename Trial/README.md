# Opacity Wrap desktop trial

Phase 1 is a disposable feasibility test. This project stands alone alongside the WPF App. It never opens an Opacity profile, selects music folders, calls music services or reads audio sectors. Each run creates its own temporary SQLite database, 5,000 synthetic rows and three generated files. Normal exit removes the session. Any captures requested explicitly are kept.

## Explore

Use the .NET 10 runtime for the appropriate architecture. Start the Windows folder's Opacity.Trial.exe, or run ./Opacity.Trial on Arch. Playback starts only on request and plays quiet generated noise. The app uses the OS window frame. Both builds use the same Avalonia controls and embedded Opal Sans font.

Double-click or press Enter on a row to play it and up to eight subsequent tracks. Ctrl+F searches titles, artists and albums. Space outside the search field toggles playback. Select the mini player title or Up next to show the queue and seek bar. Double-click an upcoming row to jump. Escape returns to the library or closes settings. Trial settings shows the backend, session listens and detected drive names. Switch between Dark, Light and System there.

Windows uses Windows.Media.Playback. Arch uses LibVLC by default. Pass --engine=mpv to compare libmpv, or --software to request software rendering on X11. Under Wayland use XWayland. No native Wayland support is claimed in this trial.

## Build

Run from the repository root with the .NET 10 SDK. Use a fresh output directory. Keep TrialOS explicit on cross-publishes. The package lock files are per target and the project references the existing font and icon assets.

```text
dotnet restore Trial -p:TrialOS=windows -r win-x64 --locked-mode
dotnet publish Trial -p:TrialOS=windows -r win-x64 -c Release --self-contained false --no-restore -o publish/trial-win
dotnet restore Trial -p:TrialOS=linux -r linux-x64 --locked-mode
dotnet publish Trial -p:TrialOS=linux -r linux-x64 -c Release --self-contained false --no-restore -o publish/trial-linux
```

On Windows use the Windows SDK target with media components available. The trial uses the .NET 10 runtime and ships as an unsigned development folder. It is outside the WPF release scripts and version stream.

The Arch test system used dotnet-runtime-10.0, libx11, libice, libsm, libxi, libxcursor, libxrandr, fontconfig, noto-fonts, noto-fonts-cjk, mesa, libglvnd and a working X display. Install the graphics drivers appropriate to the device. The VLC path used libvlc, vlc-plugins-base, vlc-plugin-ffmpeg and vlc-plugin-pulse with PulseAudio compatibility. The mpv path uses the mpv package providing libmpv.so.2. Install both engines and ffmpeg for the full trial. The packages above describe the test environment, not a minimal distribution dependency set.

## Automated checks

Run these from the published folder. The dotnet form prints results in a terminal on both platforms. Use a new absolute directory for every capture. On Linux, check-arch.sh runs both backends and both rendering modes, retaining only local logs and synthetic screenshots. It does not install packages or upload results.

```text
dotnet Opacity.Trial.dll --verify
dotnet Opacity.Trial.dll --capture=/absolute/path/to/new-directory
bash check-arch.sh
```

--verify requires FFmpeg on PATH. It checks SQLite WAL and reopen, pause and resume, seek and under-half rejection, overlap accounting, exactly half, a three-track WAV/FLAC/MP3 sequence, ordered events and stop. It uses muted silence. The CLI runs on a worker to avoid blocking Windows STA callbacks. Transition timestamps measure event detection to observed progress, including polling and player creation. They do not measure audible gaps.

--capture opens a transparent desktop diagnostic window, tests the UI and records 18 PNGs. The three logical sizes are 1000×720, 1280×720 rendered at 150% and 1920×1080. Checks cover search, virtualization, toggling playback, a settings overlay and closing during playback. Resource samples occur shortly after loading and during muted playback. They are process snapshots, unsuitable for battery or steady-state claims.

## Trial limits

Only Tracks, Up next and trial settings are implemented. Playback instances are recreated per attempt. Position is sampled by the UI timer. No preloading, device switch handling, durable library, editing, importing, ripping or live presence. The small interval policy mirrors WPF for experimentation. Replace it with the shared tested policy at the approved extraction phase. The optional libmpv binding is experimental. Review native library licenses and third-party notices before redistribution. Keep these packages and artifacts private.
