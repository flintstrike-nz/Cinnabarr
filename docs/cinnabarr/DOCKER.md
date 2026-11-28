# Running Cinnabarr in Docker

One image holds the web app and its built-in download engine (`cinnabarr-engine`). The app starts the engine, restarts it if it stops and stops it on exit, so there is only one container and nothing to link.

## Build and start

There is no published image yet, so you build it yourself (it takes a while the first time: it builds the web interface, the app and the engine).

```bash
git clone https://github.com/flintstrike-nz/Cinnabarr.git
cd Cinnabarr
# edit the two media paths in docker-compose.yml, then:
docker compose up -d --build
```

Then open `http://<your server>:8989`, create your user name and password, and accept the engine's legal notice when it asks.

Or without Compose:

```bash
docker build -t cinnabarr .
docker run -d --name cinnabarr --restart unless-stopped \
  -e PUID=1000 -e PGID=1000 -e TZ=Pacific/Auckland \
  -p 8989:8989 -p 51413:51413 -p 51413:51413/udp \
  -v /path/to/config:/config \
  -v /path/to/tv:/tv -v /path/to/movies:/movies \
  cinnabarr
```

To use a different engine version, build with `--build-arg ENGINE_REF=<branch or tag>` (the engine comes from `https://github.com/flintstrike-nz/EmbarrPre3`; change `ENGINE_REPO` to use another place).

## What to set

| Setting | What it does |
| --- | --- |
| `/config` volume | The database, settings, logs, backups and the engine's own profile (its torrent state). Keep it; it is everything that is Cinnabarr's. |
| Media volumes | Mount your library folders. Use the same paths in **Settings → Media Management → Root Folders** as you mount (for example `/tv` and `/movies`). The engine runs in the same container, so there is no download folder, no category and no path mapping to set up. |
| `PUID` / `PGID` | The user and group that own `/config` and that write to your media folders. Use the owner of your media (`id <user>` on the host). Default 1000. |
| `UMASK` | Optional, for example `002`. |
| `TZ` | Your time zone. |
| Port `8989` | The web interface. |
| Port `51413` (TCP and UDP) | The engine's torrent port. Forward it on your router if you want other peers to reach you. It can be changed in **Settings → Download Clients**; if you change it, publish the new port. |

| Ports `50000-50100` (UDP) | Game streams to the TV (WebRTC). Keep them on the home network: don't forward them on your router. Change them with `CINNABARR_PLAY_UDP_PORTS`, and publish the same range. |

If you start the container with `--user`, PUID and PGID are ignored and that user must own `/config` and be able to write to the media folders.

## Streaming games from the server

The image includes `cinnabarr-play`, the game streamer ([JELLYFIN.md](JELLYFIN.md) sections 3 and 9). Cinnabarr starts it the first time a game is streamed. It plays the game on the server and sends it to the TV as video.

- **GPU (recommended):** install the NVIDIA Container Toolkit on the host. `docker-compose.yml` already asks for the GPU (`deploy.resources`) and sets `NVIDIA_DRIVER_CAPABILITIES` to include `video`, which video encoding needs. The streamer then uses NVENC. Check it with `docker exec cinnabarr nvidia-smi`.
- **No GPU:** remove the `deploy:` block. Streams then use the CPU (x264), which is fine for 8- and 16-bit consoles. N64, GameCube, Wii and PS2 draw with the GPU (OpenGL through EGL), so they need it: the `graphics` capability in `NVIDIA_DRIVER_CAPABILITIES` provides the driver's EGL inside the container.
- **Settings**, as environment variables:
  - `CINNABARR_PLAY_ENCODER`: `auto` (the default), `nvenc` or `x264`.
  - `CINNABARR_PLAY_UDP_PORTS`: the WebRTC ports. The default is `50000-50100`, and it must match the published range.
- **Cores** (the emulators): Cinnabarr doesn't ship them. Download the ones you want from **Games → Emulator cores**; they are stored in `/config/play/cores`. That page also shows whether the streamer was found and where BIOS files go.
- **BIOS files:** each core looks for them under its own file names in `/config/play/system`. Cinnabarr doesn't include any.
- **If the TV shows nothing:** the stream runs over the published UDP ports, and Docker's default network usually handles that. If streams never start, run the container with `network_mode: host` (and drop the `ports:` list): the streamer then sees the server's real address.

## Hard links and the same file system

Cinnabarr downloads straight into the library folder, so the library and the downloads are always on the same file system; there is nothing to keep together. Mount each library folder once.

## Updating

```bash
git pull
docker compose up -d --build
```

The database is upgraded by the new version when it starts. Back up `/config` first (or use **System → Backup**).

## Bringing your library over from Sonarr or Radarr

Mount the other install's config folder read-only into this container, for example `-v /path/to/sonarr-config:/import/sonarr:ro`, then use **Library → Import from Another Install** with `/import/sonarr` as the folder. If the other install saw its media at other paths, fill in the two path boxes so the paths line up with what you mounted here.

## Taking over your qBittorrent torrents

Mount the old qBittorrent's profile folder (the one with `BT_backup` in it) read-only, and the folder its torrents live in at the same path it used (or fill in the path boxes), then use **Library → Import from Another Install → qBittorrent**. Each torrent is added where its files are, checked, and goes on seeding.

## Indexers

On its first start Cinnabarr downloads the indexer definitions (about 580 sites) from `https://github.com/Prowlarr/Indexers` and then refreshes them daily; if that download fails, the copy shipped in the image (`/app/bin/Definitions`) is used. Add indexers in **Settings → Indexers → Add**. The source can be changed with `IndexerDefinitionsUrl` in `config.xml`. Prowlarr's indexers that are code rather than definition files (about 55, for example PassThePopcorn, TorrentDay, AvistaZ, Redacted, MyAnonamouse, RuTracker, AnimeBytes) are built in and appear in the same list.

## Checking that it works

- `docker logs cinnabarr` shows the app's start-up and the engine starting.
- **System → Status** lists problems (for example a root folder that can't be written to).
- The container's health check calls `/ping` on port 8989.

## Updating

Cinnabarr is built from source, so an update is: pull the newest code, rebuild the image, restart the container. `scripts/update.sh` does all three and leaves `./config` and your media alone:

```bash
./scripts/update.sh
```

**Nightly, with cron.** Add this with `crontab -e` (change the path):

```
0 4 * * * /path/to/Cinnabarr/scripts/update.sh >> /path/to/Cinnabarr/update.log 2>&1
```

It does nothing when there is no new code, so it is safe to run often.

**The banner.** The image is built with the commit it came from. Every six hours the app asks GitHub for the newest commit of the `develop` branch and, if yours is older, shows a banner at the top with what changed. Close it and it stays closed until an even newer build appears. The check sends nothing about you; it is one public GitHub request. It says nothing if the repository is private or GitHub cannot be reached. Turn it off with `UpdateCheckEnabled` in `config.xml` (set it to `False`), or change `UpdateCheckRepository` and `UpdateCheckBranch` if you follow a fork.

If you build the image by hand with `docker compose up -d --build`, run `export CINNABARR_COMMIT=$(git rev-parse HEAD)` first so the banner knows which build it is. Without it the banner stays hidden.
