# Opacity Wrap

Version 0.5.2 for Windows x64. Open Opacity.exe to use the standalone player. Windows Media Player Legacy is only needed for a live WMPL refresh.

## Start listening

* Choose **Settings → Library sources**. Add a music folder, select a Wrap data folder containing snapshots, or use **Refresh now** to import WMPL and any selected archive. Import reads tags without editing music or the old archive. Refresh is manual.
* Open **Library** to browse albums, tracks, artists, genres and playlists. Search includes display titles, originals and credits. The track menu has playback and playlist actions. Use **Playback options → Add to playlist** beside the volume control to add the current song. Click the mini player title or cover to open Now Playing.
* Space toggles playback. Ctrl+F focuses search. Home returns to rankings. Escape closes a dialog or goes back. Use the Up next button to view the queue. Drag the six dots beside a track to reorder it, or use Move up and Move down in the track menu. Hold near a list edge to scroll and press Escape to cancel a drag. Playlists use the same controls.
* In a playlist, **Shuffle** starts a randomized copy of the available tracks. **Play all** starts at the top in saved order. Both keep duplicate entries and leave the playlist unchanged.
* **Repeat list** loops the current album, playlist or queue from its first track, even when you start partway through. It keeps the current shuffle order and queue edits. Turn it off to stop after the last track.
* Home, Library, Listening stats, Settings and Rip CD are at the top left. The active section turns white. Use the arrows beside Search, mouse side buttons, browser keys or Alt+Left and Alt+Right to navigate page history, including search queries.
* **Settings → Appearance → Theme** changes the whole app immediately. Dark is the default. Light uses pale surfaces and dark controls. System follows the Windows app color setting. Your choice is saved in your local profile.
* **Settings → Appearance → Home layout → Edit layout** lets you move or hide Recents, Top Artists, Top Albums and Top Tracks. Keep one or more sections visible. Recents spans a full row. Choose **Save layout** to open your updated Home, or **Cancel** to discard edits. **Reset layout** restores the original arrangement when you save. Existing ranking preferences carry over.
* **Settings → Appearance → Interface size** changes the desktop scale in 5% increments from 70% to 100%. Ctrl+Plus and Ctrl+Minus adjust it. Ctrl+0 restores the 75% default. Windows display scaling applies separately.
* **Settings → Appearance → Scroll speed** adjusts the mouse wheel across Opacity from 50% to 200% in 10-point steps. Choose 100% for the original speed or Reset for 120%. Changes are saved automatically and leave Windows settings alone.
* Imported lists keep their order. Editing one makes it independent of WMPL updates. Use the cover or options menu for a description and custom image. Duplicate entries are allowed.
* Discord sharing starts off. Set an application ID or reuse Wrap's configuration. No music is uploaded. The client sends title, artist, artwork key, album and playback state to Discord only with sharing enabled.
* Settings exports UTF-8 CSV. The optional WMPL_WRAP_DATA environment variable selects the default Wrap data folder. The application also checks the user's source/repos/media-player/Legacy-WMP-Logger/data folder on first setup.

## Discord album artwork

1. Set the application ID under **Settings → Discord Rich Presence**, or reuse the ID and mappings imported from WMPL Wrap. Sharing stays off until you enable it.
2. Open **Manage artwork** and search for an album, use the current track, or create a mapping manually. With an application ID set, **Discord artwork** is also available on the album page and in **Rip complete**.
3. **Open Art Assets** opens the Discord Developer Portal. Upload the cover to that application, then enter the saved asset key in Opacity. An image filename such as `Bunka.png` becomes `bunka`. If you renamed it in Discord, use the key shown there.

Saving artwork for an album with a MusicBrainz release ID links the key to that edition across discs, alternate credits and title changes. Search **Manage artwork** by release ID to distinguish editions. **Use default** stages the `wmp_empty` key for that album. Choose **Save** to confirm. **Reset to automatic** removes a release override and restores any shared rule.

Older Wrap rules and manually entered artist/title pairs still work. Opacity matches both album artist and title, ignoring case and repeated whitespace. It uses track artist only if the album artist is empty. **Edit name mapping** changes the shared rule for all editions that inherit it. When you rename a release in the metadata editor, Opacity keeps an unambiguous existing match if the release ID stays the same and the new name has no rule.

Mappings are local to each Discord application ID. Changing them leaves your audio files and Discord uploads untouched. The preview shows local artwork. Discord resolves the saved key. Upload a fallback image named `wmp_empty` if you want one for unmatched albums.

## Copy music to playlists

Hover over a track to reveal a checkbox in place of its duration. Select tracks in an album, the Tracks tab, search results or a playlist. Shift-click a checkbox for a range, Ctrl-click a row to toggle it, or use Ctrl+A for all rows. Playlist names have the same control in place of their track count. Selections belong to one view at a time.

Drag a checked row, the selection handle, a single track, an album cover or a playlist name. While holding the mouse button, pause over **Library** for a second, then **Playlists**. Hover over a playlist to open it, or release directly on its name. A drop on **New playlist** starts a new list. Escape cancels the drag. The original playlist and music files stay intact.

For several destinations, use **Add to playlist** in the selection bar or drop on **Library** or the **Playlists** tab. Choose the destination playlists and confirm. Opacity preserves display order and offers **Skip duplicates** or **Keep all** when needed. Dragging the six-dot grip within the same playlist reorders its rows, including a checked group.

## Unavailable tracks

Opening an album or playlist checks its file paths in the background. Opacity groups unavailable tracks in one notice. Dismiss it to keep listening. The count above the tracks reopens the notice. A new unavailable track can trigger a new notice during the same session. Play and Shuffle skip unavailable files without changing the saved order.

Reconnect a drive and choose **Check again**, or reopen the collection. For moved files choose **Locate tracks** and select the folder to search, including subfolders. Review the old and new paths, then choose **Relink selected**. Matches use tags and duration. Ambiguous results require a selection. Previously decided matches and files already in the library are excluded. **Settings → Relocated tracks → Review matches** lets you undo or restore links.

These checks never copy, move or edit your music. There is no continuous folder monitor or automatic audio backup.

## Listening stats

Select the bar chart beside Library. Choose a day, Monday–Sunday week, month, year, all time or inclusive custom range. Arrows move one period at a time. Select a chart bar to explore a shorter range. Hover for the value. The comparison uses the preceding calendar period or an equally long custom range.

Switch between listens and estimated listening time (track length multiplied by plays). Choose Tracks, Albums or Artists and select a row for its activity and history. Artists are grouped by album artist as on Home. The History tab shows Opacity completion times and WMPL snapshot intervals in local time.

WMPL increases are grouped by the date of the ending snapshot, following WMPL Wrap. A snapshot time indicates when the count was observed. Only increases above the previous highest count qualify, including across linked paths. First observations and any additional counts without an interval are lifetime only. They contribute to all-time rankings and totals but never appear on a dated chart.

## Rip an audio CD

1. Insert an audio CD and choose **Rip CD** beside Settings. Select the drive name to rescan or switch drives. The draft stays available as you browse until you rescan or exit.
2. Choose **Auto search** to send the disc ID to MusicBrainz. The disc lookup requests track titles and credits together with the release. Select a release to apply them. If MusicBrainz is busy and only an older disc match is cached, **Use album details** fills album fields and leaves tracks unchanged. Check the titles before ripping, or retry later for track credits. **Search manually** accepts an artist, album, barcode or release ID. Review the matches, choose artwork and adjust the track selection before starting. Display titles stay in the local library.
3. Choose **Start ripping**. The default is FLAC under Music / Album artist / Album. The folder picker changes the root. Opacity remembers the root and your choice of FLAC or WAV. If a folder exists, a numbered sibling keeps its contents intact.
4. You can browse during extraction and reopen **Rip CD** for progress. **Stop ripping** discards the staged files and returns to the draft. On completion choose **View album** or **Done**. If library import fails after saving, add the saved folder from the player options.

The Windows reader uses audio track boundaries from the disc table of contents. It rejects data-only discs and unsupported mixed layouts. Progress measures selected audio duration. Opacity verifies decoded audio against the bytes read from the drive before moving the staged folder into place. This cannot detect a drive returning incorrect audio without reporting an error. There is no AccurateRip comparison or drive offset correction. Hardware validation with a physical drive is pending.

## Edit metadata

Open an album and choose **Edit metadata**. Edit original titles, artist credits and album tags directly. Use semicolons between multiple artists. Display titles stay in the Opacity profile. Date accepts YYYY, YYYY-MM or YYYY-MM-DD. MusicBrainz IDs opens the release identifiers. The bottom fields apply to the selected track.

Auto search tries the release ID, then uses the barcode or artist and album when no ID exists. Manual search accepts a release ID in the album field, or artist, album and barcode filters. These requests go to MusicBrainz only when initiated. Lookups are cached locally for seven days with an offline fallback. Use the cover menu to request artwork from the Cover Art Archive, choose a local image or keep the existing artwork.

**Use release** only stages suggestions. Track positions are compared within each disc, skipping count mismatches and duration differences over five seconds. The app leaves track numbering and local titles alone. Recognized bonus extensions keep their separate release identifiers. Review the proposed fields carefully, especially on alternate editions.

**Save changes** opens a preview. Confirming that preview stages file edits beside the originals, checks their audio payload and tag round trip, and saves backups under `%LOCALAPPDATA%\\Opacity\\Backups` with a files.json map. A failed batch attempts to restore replaced files. For manual recovery, close the player and use the map to copy originals back. Backups remain until removed. Unsupported fields, locked tracks or formats without verifiable audio boundaries can block the batch. MP3 and FLAC are the tested formats.

Closing the window stops playback and exits Opacity. If files are being saved, the library is refreshing or a CD is being ripped, finish or stop that operation before closing.

## Local data

The library and cache live in %LOCALAPPDATA%\Opacity. Close Opacity completely before copying this directory for backup. Replacing the executable preserves that profile. Local database contents, captures and CSV exports may include private information. Keep them out of source control.

Home uses lifetime rankings. Each legacy track contributes its cumulative count once, with moves linked by default. Review automatic links in Settings. Snapshots provide intervals, never invented listening timestamps. New Opacity listens require natural completion and at least half of the unique recording played. The event uses UTC at completion. Opacity does not write listens back to WMPL.

## Branding

Windows uses `App/Assets/Mark.ico` for the executable and taskbar. Its 17 sizes (16–256 px) come from `Branding/container.svg`. Keep the original PNG and SVG exports in `Branding` outside the app package. The combination mark is for promotion only. The wordmark uses Zalando Sans Extra Light.

## Development

To tune the **Up next** card, change `QueueCardOpacity` in `App/PlayerView.cs` and rebuild. The default is `0.09` (9%). Try `0.06` for more transparency or `0.12` for a stronger card. Only the gradient changes.

Use the .NET 10 SDK on Windows with Windows media components available. Run `dotnet build Opacity.slnx` and `dotnet run --project App`. Run `./publish.ps1` in PowerShell to publish a self-contained x64 executable. Its three optional signing parameters refer to local SignTool, the Artifact Signing client library and the signing metadata file. Keep credentials and signing configuration outside the repository.

Use a separate, disposable directory for every test. `dotnet run --project Tests -- <scratch-profile>` runs assertions. The optional second argument runs collection-specific migration checks against a reference archive. Passing `live` after it instead runs a live WMPL read. Never use a production profile for testing.

For UI diagnostics set OPACITY_PROFILE to an isolated profile and start the executable with `--capture` to render 1920×1080, 1000×720 and a 150% virtual scale. The player checks use exactly two short silent fixtures indexed under the test profile's audio directory. `--check-player` tests pause and transition. `--check-repeat` tests queue clearing and repeat. `--check-close` creates a silent fixture in the disposable profile and verifies the Close button during playback with the legacy background preference enabled. Remove OPACITY_PROFILE after testing.

The CD tests use generated PCM sectors, exercise both codecs and check cancellation, failed reads, changed discs, collisions and local title retention. Set `OPACITY_TEST_MB` to a separate cache folder to also test MusicBrainz disc, release and barcode lookups.

CD encoding and verification use [CUETools.Codecs and CUETools.Codecs.FLAKE](https://github.com/EntangledBits/CUETools.Codecs) from Entangled Bits, based on work by Gregory S. Chudov and Justin Ruggles. The packages specify [LGPL v3](https://www.gnu.org/licenses/lgpl-3.0.html).

## Validate a Windows release

Run `./package.ps1 -Executable ./publish/Opacity.exe` from PowerShell 7.4 or later on a Windows desktop after signing the standalone build. Use `-Destination` to choose a different output directory. The script checks the version, Authenticode signature and timestamp before running the offline suite and the signed application. Install FFmpeg on PATH to include the MP3 and FLAC metadata write checks.

The suite creates disposable profiles under the Windows temp directory. It imports two synthetic snapshots twice, checks lifetime and dated counts, and exercises playback with muted silence. One deliberately invalid profile must produce a nonzero exit. Desktop checks cover empty and populated libraries at three sizes. Search and sort timings are observations on the current machine. A failure leaves logs in the printed test directory.

A successful run creates a versioned folder and ZIP with the standalone executable, its SHA-256 checksum, this guide and the bundled font and codec license texts. The ZIP has a separate SHA-256 file. Existing packages are never overwritten. To update, close Opacity and unpack the new version in a separate folder. The existing local profile is reused.

Before declaring physical ripping tested, check an audio CD on a real drive. Compare track count and duration with the disc, cancel mid-track and check for staging leftovers, then rip selected tracks to a temporary location in FLAC and WAV. Verify playback, tags and track boundaries, and confirm a second rip preserves the first folder.

## Scope

This build includes release validation for phases 1–11. Playback formats depend on installed Windows codecs. The bundled Opal Sans is derived from Zalando Sans under the SIL Open Font License in App/Assets/OFL.txt.
