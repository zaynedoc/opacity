# Opacity Wrap

First review build for Windows x64. Open Opacity.exe to use the standalone player. Windows Media Player Legacy is only needed for a live WMPL refresh.

## Start listening

* Choose **Settings → Library sources**. Add a music folder, select a Wrap data folder containing snapshots, or use **Refresh now** to import WMPL and any selected archive. The player reads tags and never edits music or the old archive. Refresh is manual.
* Open **Library** to browse albums, tracks, artists, genres and playlists. Search includes display titles, originals and credits. The track menu has playback and playlist actions. Click the mini player title or cover to open Now Playing.
* Space toggles playback. Ctrl+F focuses search. Home returns to rankings. Escape closes a dialog or goes back. Use the Up next button to view or reorder the queue.
* Click the house beside the top-left arrows to return Home. Back returns to the previous page, including its search query. The top arrows, mouse side buttons, browser keys and Alt+Left or Alt+Right use the same page history. Each arrow lights up when there is a page to visit.
* **Settings → Appearance → Interface size** changes the desktop scale in 5% increments from 70% to 100%. Ctrl+Plus and Ctrl+Minus adjust it. Ctrl+0 restores the 75% default. Windows display scaling applies separately.
* Imported lists keep their order. Editing one makes it independent of WMPL updates. Use the cover or options menu for a description and custom image. Duplicate entries are allowed.
* Discord sharing and closing to the tray start off. Set an application ID or reuse Wrap's configuration. No music is uploaded. The client sends title, artist, artwork key, album and playback state to Discord only with sharing enabled.
* Settings exports UTF-8 CSV. The optional WMPL_WRAP_DATA environment variable selects the default Wrap data folder. The application also checks the user's source/repos/media-player/Legacy-WMP-Logger/data folder on first setup.

## Local data

The library and cache live in %LOCALAPPDATA%\Opacity. Close Opacity completely before copying this directory for backup. Replacing the executable preserves that profile. Local database contents, captures and CSV exports may include private information. Keep them out of source control.

Home uses lifetime rankings. Each legacy track contributes its cumulative count once, with moves linked by default. Review automatic links in Settings. Snapshots provide intervals, never invented listening timestamps. New Opacity listens require natural completion and at least half of the unique recording played. The event uses UTC at completion. Opacity does not write listens back to WMPL.

## Development

Use the .NET 10 SDK on Windows with Windows media components available. Run `dotnet build Opacity.slnx` and `dotnet run --project App`. Run `./publish.ps1` in PowerShell to publish a self-contained x64 executable. Its three optional signing parameters refer to local SignTool, the Artifact Signing client library and the signing metadata file. Keep credentials and signing configuration outside the repository.

Use a separate, disposable directory for every test. `dotnet run --project Tests -- <scratch-profile>` runs assertions. The optional second argument runs collection-specific migration checks against a reference archive. Passing `live` after it instead runs a live WMPL read. Never use a production profile for testing.

For UI diagnostics set OPACITY_PROFILE to an isolated profile and start the executable with `--capture` to render 1920×1080, 1000×720 and a 150% virtual scale. The player checks use exactly two short silent fixtures indexed under the test profile's audio directory. `--check-player` tests pause and transition. `--check-repeat` tests queue clearing and repeat. Remove OPACITY_PROFILE after testing.

## Scope

This build implements phases 1–7. CD extraction, MusicBrainz review and file edits come after review. The detailed logistics page and light theme are not included. Playback formats depend on installed Windows codecs. The icon is temporary. The bundled Opal Sans is derived from Zalando Sans under the SIL Open Font License in App/Assets/OFL.txt.
