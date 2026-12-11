# Cinnabarr user guide

Cinnabarr is in early development, and some names inside it (the program file is still `Sonarr.dll`, the web address is still on port 8989) have not been changed yet. This guide describes how it works today.

## Running it

In Docker, see [DOCKER.md](DOCKER.md): one image holds the app and the engine. Without Docker:

1. Build or unpack Cinnabarr, and run `Sonarr.dll` with .NET 10: `dotnet Sonarr.dll --nobrowser --data=<folder>`. The data folder holds the database, settings, logs and the engine's own profile; give it a folder of its own.
2. The built-in download engine is a separate program, `cinnabarr-engine`. Put it next to the app, or set `CINNABARR_ENGINE_PATH` to its full path. Cinnabarr starts it, restarts it if it stops, and stops it on exit.
3. Open `http://<host>:8989`. On a fresh data folder you create a user name and password first.
4. The first time, a dialog shows the engine's legal notice and asks you to accept it. Nothing is downloaded until you do.

## First set-up

- **Settings → Media Management → Root Folders:** add the folders your series and movies live in. The app and the engine must see the same folders at the same paths.
  Each root folder has a **Library** setting (Any, Series or Movies). A series cannot be added or moved into a Movies root, and a movie cannot go into a Series root. Existing roots are assigned automatically on upgrade when they only hold one kind.
- **Settings → Media Management → Naming:** pick a preset: Jellyfin (the default), Emby or Plex. The presets differ only in how the provider ids are written in folder and file names (for example `[tvdbid-81189]`, `[tvdbid=81189]` or `{tvdb-81189}`).
- **Settings → Indexers:** add your Torznab indexers (or the trackers offered in the list). Use *Test* before saving. *Allow racing* is off by default; see below.
- **Settings → Profiles / Quality:** quality profiles decide what is wanted and what counts as an upgrade.
- **Settings → Download Clients:** the built-in engine is the only client. This page also holds the engine's port, speed limits (with an alternative-speed schedule), queue, privacy settings, seeding rules and the leftover-file review.

## Adding things

- **Library → Add New** (series) and **Add Movie** search the metadata services. Series metadata comes from Sonarr's services and movie metadata from Radarr's.
- **Library → Library Import / Import Movies** find folders already on disk and match them to titles.
- **Library → Import from Another Install** reads the data folder of an existing Sonarr, Radarr or Prowlarr and brings over series, movies or Torznab indexers, or takes over the torrents of a qBittorrent (point it at the profile folder that holds `BT_backup`; the torrents' folders must be reachable here, and they are checked and go on seeding). The other install is only read. If it saw its media at other paths (a container), fill in the two path boxes so `/tv/...` there becomes `/media/tv/...` here. Use *Preview* first. The files are found again by a scan, so the paths must be reachable. Episode-level monitoring, history, blocklist and custom formats are not brought over.
- **Discover** lists trending and popular movies; **Settings → Import Lists** keeps lists in sync.

## How downloads work

- Files download straight to their final place in the library under hidden temporary names, and are renamed into place when they pass the checks (only video and subtitle files are ever downloaded). There is no separate download folder.
- A pack's episodes appear one by one as each completes.
- Seeding is optional and set per series, season or episode, with a global default and a tracker's own minimum as a floor. When the goal is met the torrent is removed and the files stay.
- **Downloads** shows every torrent in the engine, including ones Cinnabarr did not add (shown as *unlinked*) and ones the engine lost (*missing from engine*, with *Re-add*). Open a download for its files, seeding goals, queue position and its own speed limits.

## Versions

A movie or a series can have several versions, such as HD and 4K, each with its own quality profile and its own file (for a series, one file for each episode).

- On a movie's or series' page, **Versions** adds, changes and removes versions. Each can be searched for on its own. For a series, **Search** looks for the version's missing episodes, and **Interactive Search** (with a season picker) lets you choose a release.
- **Settings → Media Management** has **Default Series Versions** and **Default Movie Versions**: every movie or series you add gets those versions.
- The automatic searches (RSS, Missing, Cutoff Unmet) cover every monitored version. A version of a series is missing an episode that is monitored, has aired and has no file for that version. **Wanted** lists these under **Series Versions**.
- In **Search**, a release can be grabbed for any version, or for a new one. The queue and history show the version after the title.
- Version names go into file names as ` - HD` (token `{Version}` in the file format).
- **Race mode:** *Settings → Download Clients → Race Sources per Movie Version* (1 is off) lets several releases download one movie version at once; the first one imported wins and the rest are stopped and removed without being blocklisted. Only releases from indexers that have *Allow racing* on take part, because stopping a download early can cost ratio on a private tracker.

## Keeping the library tidy

- **Organize** on a series or movie previews and applies renames, and moves a movie to the folder its naming format gives.
- **Settings → Download Clients → Leftover Partial Files** lists hidden partial files no torrent owns. Nothing is deleted until you approve the list.

## Where things are

- Logs: **System → Logs**. Health problems: **System → Status**.
- Backups: **System → Backup**.
- API: `/api/v5` (the old `/api/v3` is still there for other apps); the key is in **Settings → General**.

## Doctor

Doctor is the stethoscope button in the library (it replaces Reorganise).

- **Duplicates.** When an episode or movie has more than one file at the **same resolution**, Doctor flags the worse copy (lower source, then older revision, then lower video bitrate, then smaller file; differences under 10% don't count). Copies at different resolutions, like 4K next to 1080p, are treated as deliberate versions and left alone.
- **Review.** A red badge on the Doctor button counts flagged copies. The Doctor page shows each flagged copy next to the one it kept, with three screenshots of each. You can delete the flagged copy now, keep it instead (the other copy is flagged instead), or keep both.
- **Nightly check.** Doctor runs every 24 hours by default and deletes flagged copies after 7 days, using the recycle bin if you have one. Change the schedule, the retention, or switch it off on the Doctor page. Pressing *Check now* only looks and never deletes.
- **Leftover folders.** Doctor also flags folders inside a series or movie folder that have **no video left in them** and hold only extras: `.nfo`, `.jpg`/`.png`, `.txt`, subtitles and similar. They show in the same review list with their path and files; *Delete this folder* or *Keep this folder* (a kept folder is not flagged again). It never flags the series or movie folder itself, a folder with any video beneath it, a folder with a file that is not plainly an extra (an archive, a document, music), a folder of subtitles next to a video (`Subs`), the hidden or media-server folders (`.actors`, `extrafanart`, `metadata`), or anything that changed in the last 2 days or looks like an import or download still in progress. A flagged folder is deleted after the retention period, and it is checked again just before it is deleted. If it gained a video in the meantime it is left alone. Deleted folders go to the recycle bin if you have one set.
- **Files you don't need.** A loose video file in a library folder that matched a series and episode but was turned down **only** because the library already has that episode as good or better (*Not an upgrade for existing episode file(s)*) is flagged as a copy you don't need, in the same review list. It is deleted after the retention period like the other flags, and checked again just before: if the library's copy has gone, or the file would now be an upgrade, it is kept. A file turned down for any other reason (no series match, a sample, no audio, a missing episode) is never flagged. Use **Keep this file** to stop it being flagged.
- **Reorganise.** On the Doctor page. Pick all root folders, one root folder, or any folder. It lists:
  - library files whose names don't follow the naming format (renamed);
  - loose files that aren't in the library yet, such as episodes left in the TV root or a release folder beside the series folders (moved into their series or movie, if its name matches one in the library);
  - with **Also rename series and movie folders** ticked, series and movie folders whose names don't follow the folder format.

  Anything that can't be done is listed under **Won't be done** with the reason: the drive can't be reached, the file is gone, another file already has the name, two files would get the same name, or a loose file doesn't match anything in the library. Renames (files and folders) can be undone per run; loose files moved in stay where they went.

## Storage (drive management)

Settings → Storage keeps the drives of a library evenly full.

1. In Settings → Media Management, set each root folder to **Series** or **Movies** (one root per drive).
2. Open Settings → Storage. It shows how full each drive is, what is downloading or due soon (striped), and what would be moved.
3. Tick *Balance the drives automatically* to run it every night (24 hours by default), or press *Move N item(s) now*.

How it decides: it compares free space as a percentage of each drive. If the emptiest and fullest drive differ by more than 10 points, it moves a whole series or movie from the fullest to the emptiest, picking the item that narrows the gap most, and repeats. Downloads in progress and the episodes and movies the calendar says are due in the next 14 days count as space already used. Items being downloaded are never moved, no drive is filled below the reserve (5% free), and one run moves at most 200 GB. It is off until you switch it on, because it moves your files.

A move updates the library path and tells Jellyfin / Emby (if connected in Settings → Connect with *Update Library* on) that the old folder is gone and the new one is there. New series and movies default to the drive with the most free space.

## Games

1. In Settings → Media Management set a root folder to **Games**, and put your ROMs in folders named for the platform (`NES`, `SNES`, `Master System`, `Mega Drive` or `Genesis`, `N64`, `PS1`, `PS2`, `GameCube`, `Wii`, `Wii U`). Files whose extension only one platform uses (`.nes`, `.z64`, `.wbfs` and so on) are found anywhere; shared ones (`.zip`, `.iso`, `.md`, `.bin`, `.rvz`) need the platform folder, except that GameCube and Wii discs are told apart by their disc header.
2. Open Library → Games and press *Scan for Games* (it also scans every 12 hours).
3. **Cover art and details:** paste a free IGDB key (a Twitch application: dev.twitch.tv/console) in the panel on the Games page, press *Test connection*, then *Look up now*.
4. **Play:** click a game. NES, Super Nintendo, Master System and Mega Drive games play in the browser, and Nintendo 64 and PlayStation games do too on a fast enough device, with the keyboard or a gamepad. The emulator (EmulatorJS) is loaded by your browser from its own site, so Cinnabarr does not ship or redistribute it and the browser needs internet access to start a game. The ROM and your save state stay on your Cinnabarr server: *Save State* in the player's menu is kept there and loads on any device.
5. **PlayStation** games need a PlayStation BIOS, which Cinnabarr does not include. Put your own at `config/bios/psx.bin` (a disc `.cue` is sent to the player together with its `.bin` tracks).
6. **PlayStation 2, GameCube, Wii and Wii U** games are listed and get cover art, but cannot be played in a browser: they are too heavy for one. Streaming them from the server is planned (docs/cinnabarr/JELLYFIN.md).

7. **Search games:** on the Games page, *Search games* searches your indexers for one platform's games. *Grab* downloads the release with the built-in engine into that platform's folder in your Games root folder; only its game files are downloaded, and the game appears in the library once it has finished. In Downloads it is labelled as a game. Only download games you have the right to: what you download is your responsibility.

**On the TV:** open `http://<your-pc>:8989/tv` in the TV's web browser for a controller-driven launcher. See [TV.md](TV.md).

## Matching downloads to your series

A file or download is matched to a series by the name in its file name. Three things help when the name does not match your series exactly:

- **Aliases.** Edit a series and fill in **Aliases** with the other names it goes by, for example *The Venture Brothers* for *The Venture Bros.* A file named with any of them is matched to that series.
- **Country in the title.** A series whose title ends with its country, like *Guy Montgomery's Guy Mont Spelling Bee (NZ)*, is matched by the name without it. If two series differ only by country (the UK and US *The Office*), it does not guess.
- **Season and episode as one number.** *Show - 306 - Title* is read as season 3, episode 6 (and 1105 as season 11, episode 5) when that episode exists. This is for ordinary series only, not anime.
- **Files with no usable series name.** For a loose file in a library folder that still doesn't match, Cinnabarr tries three more things, and only accepts an answer that is the only one: (1) the download it came from, since it knows which series and episodes it grabbed; (2) the series name followed by an episode title, which is how specials are often named (*The Venture Bros Radiant is the Blood of the Baboon Heart 2023*); (3) the season and episode numbers together with the episode title, for a name that leaves the series out (*[group] S03E12 The Family That Slays Together…*).
