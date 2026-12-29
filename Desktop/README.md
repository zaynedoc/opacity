# Opacity Wrap · Listening preview 1

Private Phase 4 build. Keep the WPF app installed. This preview has its own SQLite profile. It does not edit music files or replace file associations. Use a small test copy of your music to evaluate playback.

## Arch Linux x86-64

Extract the whole tarball in a new directory. Use an up-to-date system with the appropriate graphics drivers, X11 or XWayland and PulseAudio or the PipeWire PulseAudio compatibility service. The preview has a native x86-64 app host and requires the .NET 10 runtime. The following package list reflects the tested environment.

~~~sh
sudo pacman -S --needed dotnet-runtime-10.0 libx11 libice libsm libxi libxcursor libxrandr fontconfig noto-fonts noto-fonts-cjk mesa libglvnd libvlc vlc-plugins-base vlc-plugin-ffmpeg vlc-plugin-pulse
./Opacity.Desktop
~~~

For a second run on the T530, close Opacity and try **./Opacity.Desktop --software**. This selects the X11 software renderer. Verification and longer sampling also require FFmpeg. Enter the absolute path in Settings if your desktop lacks a folder picker.

## Windows x64

Extract the ZIP and launch the signed Opacity.Desktop.exe. It includes .NET 10 and uses Windows Media. The WPF release remains separate.

## Listen

1. Choose **Add folder** or **Set up library**. Rescan from Settings after adding files or reconnecting a drive. Offline rows keep their history.
2. Open an album, select **Play** or **Shuffle**, or double-click a track. Enter plays a selected row. Ctrl+F searches. The top buttons open Home, Library, History and Settings. Alt+Left and Alt+Right navigate.
3. Select the current title for the full player. The list icon opens **Up next**. Row menus offer actions. Playback options beside volume let you stop, clear upcoming tracks or save the current song and queue as a playlist. Duplicate positions are preserved.
4. Repeat loops the list. A listen requires natural completion and at least half the track played in distinct intervals. Skips and stops do not count. Closing stops playback. Reopen to see your library, saved playlists and history.

The preview profiles are %LOCALAPPDATA%\Opacity-preview and $XDG_DATA_HOME/opacity-preview (normally ~/.local/share/opacity-preview). OPACITY_PROFILE redirects the app to a ListeningPreview child of the specified folder. Only run one copy per profile. To roll back, close the preview and launch WPF. Keep the preview profile if you want its listens. There is no sync or automatic transfer.

## Isolated checks and measurement

From the extracted Arch directory run **bash check-arch.sh**. It prints a fresh results directory, verifies generated silent playback, reopens the database and measures the app with 5,000 synthetic rows. The short sample uses an invisible window, six seconds idle, 16 seconds of muted WAV playback and five seconds paused.

For a visible test on the T530 or Vivobook with silent FLAC and MP3, run each command separately. With 30 minutes per stage each run takes just over one hour.

~~~sh
results=$(mktemp -d)
./Opacity.Desktop --sample="$results/default" --minutes=30
./Opacity.Desktop --software --sample="$results/software" --minutes=30
~~~

Repeat in fresh folders at least three times, alternating order. Match brightness, session, output device, power profile and background activity. Measure on battery for energy readings. The per-second samples.csv includes player process memory, CPU, Linux PSS and swap, and system battery energy in micro-watt-hours when readable. Blank means unknown. Compare energy drop divided by elapsed time per stage and subtract idle power. Check variation across runs. Audio quality, device changes, suspend and dropouts need separate real listening checks.

Both builds support --verify=NEW_ABSOLUTE_FOLDER, --reopen=EXISTING_VERIFICATION_FOLDER, --capture=NEW_ABSOLUTE_FOLDER and --sample=NEW_ABSOLUTE_FOLDER. Use --log=NEW_FILE for output, especially with the Windows GUI executable. The 1280-wide capture uses a simulated 150% render scale.

## Build

From the repository root with the .NET 10 SDK, use the appropriate command pair. The desktop project builds separately from WPF.

~~~sh
dotnet restore Desktop -r win-x64 -p:DesktopOS=windows --locked-mode
dotnet publish Desktop -c Release -r win-x64 -p:DesktopOS=windows --self-contained false --no-restore

dotnet restore Desktop -r linux-x64 -p:DesktopOS=linux --locked-mode
dotnet publish Desktop -c Release -r linux-x64 -p:DesktopOS=linux --self-contained false --no-restore
~~~

For a cross-machine data test, copy the closed Windows Tests --prepare-release fixture to a writable Linux sandbox. Run the Linux Tests runner with --verify-transfer followed by the copied fixture folder and a fresh absolute work directory. Use an unprivileged account on a case-sensitive filesystem.

## Remaining work

Phase 5 covers detailed statistics, Home customization, playlist editing and dragging, recovery, search history, CSV controls and accessibility. MusicBrainz, editing, Discord and WMPL import UI remain in Phase 6. Ripping remains in Phase 7. Installers, notices and public distribution remain in Phase 8.

Native window frames and basic settings are intentional here. Gapless playback, physical Arch hardware, battery performance and long sessions are unverified. Playback position is sampled on the UI thread. Unavailable drives can delay loading. Decoder support depends on local codecs. Keep these test builds private.
