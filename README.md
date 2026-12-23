# Opacity Wrap

First review build for Windows x64. Open Opacity.exe to use the standalone player. Windows Media Player Legacy is only needed for a live WMPL refresh.

## Start listening

* Choose **Settings → Library sources**. Add a music folder, select a Wrap data folder containing snapshots, or use **Refresh now** to import WMPL and any selected archive. Import reads tags without editing music or the old archive. Refresh is manual.
* Open **Library** to browse albums, tracks, artists, genres and playlists. Search includes display titles, originals and credits. The track menu has playback and playlist actions. Click the mini player title or cover to open Now Playing.
* Space toggles playback. Ctrl+F focuses search. Home returns to rankings. Escape closes a dialog or goes back. Use the Up next button to view the queue. Drag the six dots beside a track to reorder it, or use Move up and Move down in the track menu. Hold near a list edge to scroll and press Escape to cancel a drag. Playlists use the same controls.
* In a playlist, **Shuffle** starts a randomized copy of the available tracks. **Play all** starts at the top in saved order. Both keep duplicate entries and leave the playlist unchanged.
* **Repeat list** loops the current album, playlist or queue from its first track, even when you start partway through. It keeps the current shuffle order and queue edits. Turn it off to stop after the last track.
* Home, Library, Settings and Rip CD are at the top left. The active section turns white. Use the arrows beside Search, mouse side buttons, browser keys or Alt+Left and Alt+Right to navigate page history, including search queries.
* **Settings → Appearance → Home layout → Edit layout** lets you choose which ranking appears first or reset the order. Your choice is saved and Home opens with the new layout.
* **Settings → Appearance → Interface size** changes the desktop scale in 5% increments from 70% to 100%. Ctrl+Plus and Ctrl+Minus adjust it. Ctrl+0 restores the 75% default. Windows display scaling applies separately.
* **Settings → Appearance → Scroll speed** adjusts the mouse wheel across Opacity from 50% to 200% in 10-point steps. Choose 100% for the original speed or Reset for 120%. Changes are saved automatically and leave Windows settings alone.
* Imported lists keep their order. Editing one makes it independent of WMPL updates. Use the cover or options menu for a description and custom image. Duplicate entries are allowed.
* Discord sharing and closing to the tray start off. Set an application ID or reuse Wrap's configuration. No music is uploaded. The client sends title, artist, artwork key, album and playback state to Discord only with sharing enabled.
* Settings exports UTF-8 CSV. The optional WMPL_WRAP_DATA environment variable selects the default Wrap data folder. The application also checks the user's source/repos/media-player/Legacy-WMP-Logger/data folder on first setup.

## Edit metadata

Open an album and choose **Edit metadata**. Edit original titles, artist credits and album tags directly. Use semicolons between multiple artists. Display titles stay in the Opacity profile. Date accepts YYYY, YYYY-MM or YYYY-MM-DD. MusicBrainz IDs opens the release identifiers. The bottom fields apply to the selected track.

Auto search tries the release ID, then uses the barcode or artist and album when no ID exists. Manual search accepts a release ID in the album field, or artist, album and barcode filters. These requests go to MusicBrainz only when initiated. Lookups are cached locally for seven days with an offline fallback. Use the cover menu to request artwork from the Cover Art Archive, choose a local image or keep the existing artwork.

**Use release** only stages suggestions. Track positions are compared within each disc, skipping count mismatches and duration differences over five seconds. The app leaves track numbering and local titles alone. Recognized bonus extensions keep their separate release identifiers. Review the proposed fields carefully, especially on alternate editions.

**Save changes** opens a preview. Confirming that preview stages file edits beside the originals, checks their audio payload and tag round trip, and saves backups under `%LOCALAPPDATA%\\Opacity\\Backups` with a files.json map. A failed batch attempts to restore replaced files. For manual recovery, close the player and use the map to copy originals back. Backups remain until removed. Unsupported fields, locked tracks or formats without verifiable audio boundaries can block the batch. MP3 and FLAC are the tested formats.

## Local data

The library and cache live in %LOCALAPPDATA%\Opacity. Close Opacity completely before copying this directory for backup. Replacing the executable preserves that profile. Local database contents, captures and CSV exports may include private information. Keep them out of source control.

Home uses lifetime rankings. Each legacy track contributes its cumulative count once, with moves linked by default. Review automatic links in Settings. Snapshots provide intervals, never invented listening timestamps. New Opacity listens require natural completion and at least half of the unique recording played. The event uses UTC at completion. Opacity does not write listens back to WMPL.

## Development

Use the .NET 10 SDK on Windows with Windows media components available. Run `dotnet build Opacity.slnx` and `dotnet run --project App`. Run `./publish.ps1` in PowerShell to publish a self-contained x64 executable. Its three optional signing parameters refer to local SignTool, the Artifact Signing client library and the signing metadata file. Keep credentials and signing configuration outside the repository.

Use a separate, disposable directory for every test. `dotnet run --project Tests -- <scratch-profile>` runs assertions. The optional second argument runs collection-specific migration checks against a reference archive. Passing `live` after it instead runs a live WMPL read. Never use a production profile for testing.

For UI diagnostics set OPACITY_PROFILE to an isolated profile and start the executable with `--capture` to render 1920×1080, 1000×720 and a 150% virtual scale. The player checks use exactly two short silent fixtures indexed under the test profile's audio directory. `--check-player` tests pause and transition. `--check-repeat` tests queue clearing and repeat. Remove OPACITY_PROFILE after testing.

## Scope

This build implements phases 1–8. CD extraction comes after review. The detailed logistics page and light theme are not included. Playback formats depend on installed Windows codecs. The icon is temporary. The bundled Opal Sans is derived from Zalando Sans under the SIL Open Font License in App/Assets/OFL.txt.
