using System.IO;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;

namespace NzbDrone.Core.Games.Streaming
{
    public class GameStreamInfo
    {
        // Whether this game can be streamed right now.
        public bool CanStream { get; set; }
        public string Reason { get; set; }
        public string Core { get; set; }
        public bool CoreInstalled { get; set; }
        public bool HasState { get; set; }
    }

    public class GameStreamStart
    {
        public string SessionId { get; set; }
        public string Sdp { get; set; }
    }

    public interface IGameStreamService
    {
        GameStreamInfo GetInfo(Game game);
        GameStreamStart Start(Game game);
        void Answer(string sessionId, string sdp);
        string Stats(string sessionId);

        // Saves where the player is (unless save is false) and stops.
        void Stop(string sessionId, bool save);
    }

    /// <summary>
    /// Streaming a game from the server with cinnabarr-play (docs/cinnabarr/JELLYFIN.md step G7). One game at a time:
    /// there is one GPU. Streamed games keep their own save state (the core's own format), next to the browser
    /// player's, and their battery saves in AppData/play/saves/&lt;game id&gt;.
    /// </summary>
    public class GameStreamService : IGameStreamService
    {
        private readonly IPlayEngine _playEngine;
        private readonly ICoreDownloadService _cores;
        private readonly IAppFolderInfo _appFolderInfo;
        private readonly IDiskProvider _diskProvider;
        private readonly Logger _logger;
        private readonly object _lock = new object();

        private string _sessionId;
        private Game _game;

        public GameStreamService(IPlayEngine playEngine, ICoreDownloadService cores, IAppFolderInfo appFolderInfo, IDiskProvider diskProvider, Logger logger)
        {
            _playEngine = playEngine;
            _cores = cores;
            _appFolderInfo = appFolderInfo;
            _diskProvider = diskProvider;
            _logger = logger;
        }

        public string StatePath(Game game)
        {
            return Path.Combine(_appFolderInfo.AppDataFolder, "play", "states", $"{game.Id}.state");
        }

        public GameStreamInfo GetInfo(Game game)
        {
            var platform = GamePlatforms.Get(game.PlatformKey);
            var info = new GameStreamInfo { Core = platform?.LibretroCore, HasState = _diskProvider.FileExists(StatePath(game)) };

            if (platform?.LibretroCore == null)
            {
                info.Reason = $"{platform?.Name ?? game.PlatformKey} has no libretro core; streaming it is planned separately.";
                return info;
            }

            info.CoreInstalled = _cores.Find(platform.LibretroCore) != null;

            if (!_playEngine.IsAvailable)
            {
                info.Reason = "cinnabarr-play, the game streamer, is not installed.";
            }
            else if (!info.CoreInstalled)
            {
                info.Reason = $"The {platform.LibretroCore} core is not downloaded yet (Games settings).";
            }
            else if (!_diskProvider.FileExists(game.Path))
            {
                info.Reason = "The game file is missing.";
            }
            else
            {
                info.CanStream = true;
            }

            return info;
        }

        public GameStreamStart Start(Game game)
        {
            var info = GetInfo(game);

            if (!info.CanStream)
            {
                throw new PlayEngineException(info.Reason);
            }

            lock (_lock)
            {
                if (_sessionId != null)
                {
                    StopLocked(true);
                }

                var saves = Path.Combine(_playEngine.SaveFolder, game.Id.ToString());
                _diskProvider.EnsureFolder(saves);

                var started = _playEngine.StartSession(_cores.Find(info.Core), game.Path, saves);
                _sessionId = started.Id;
                _game = game;

                if (info.HasState)
                {
                    var state = File.ReadAllBytes(StatePath(game));

                    if (!_playEngine.PutState(started.Id, state))
                    {
                        _logger.Warn("The save state for {0} did not load; starting from the beginning", game.Title);
                    }
                }

                return new GameStreamStart { SessionId = started.Id, Sdp = started.Sdp };
            }
        }

        public void Answer(string sessionId, string sdp)
        {
            _playEngine.Answer(Current(sessionId), sdp);
        }

        public string Stats(string sessionId)
        {
            return _playEngine.Stats(Current(sessionId));
        }

        public void Stop(string sessionId, bool save)
        {
            lock (_lock)
            {
                Current(sessionId);
                StopLocked(save);
            }
        }

        private string Current(string sessionId)
        {
            var current = _sessionId;

            if (current == null || current != sessionId)
            {
                throw new PlayEngineException("That stream has ended.");
            }

            return current;
        }

        private void StopLocked(bool save)
        {
            var id = _sessionId;
            var game = _game;
            _sessionId = null;
            _game = null;

            if (save && game != null)
            {
                var state = _playEngine.GetState(id);

                if (state != null && state.Length > 0)
                {
                    var path = StatePath(game);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    var temp = path + ".tmp";
                    File.WriteAllBytes(temp, state);
                    File.Move(temp, path, true);
                }
            }

            _playEngine.StopSession(id);
        }
    }
}
