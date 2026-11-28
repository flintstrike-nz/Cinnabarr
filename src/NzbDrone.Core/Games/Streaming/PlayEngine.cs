using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;
using Newtonsoft.Json;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Http;
using NzbDrone.Core.Download.Engine;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Games.Streaming
{
    public class PlayEngineException : Exception
    {
        public PlayEngineException(string message)
            : base(message)
        {
        }
    }

    public class PlaySessionStart
    {
        public string Id { get; set; }
        public string Sdp { get; set; }
    }

    public interface IPlayEngine
    {
        // Whether the cinnabarr-play program was found (CINNABARR_PLAY_PATH, or next to Cinnabarr).
        bool IsAvailable { get; }
        string CoresFolder { get; }
        string SystemFolder { get; }
        string SaveFolder { get; }

        PlaySessionStart StartSession(string corePath, string gamePath, string saveFolder);
        void Answer(string sessionId, string sdp);
        string Stats(string sessionId);
        byte[] GetState(string sessionId);
        bool PutState(string sessionId, byte[] state);
        void StopSession(string sessionId);
    }

    /// <summary>
    /// Runs cinnabarr-play, the game streamer (engines/cinnabarr-play, docs/cinnabarr/JELLYFIN.md step G7b), the way
    /// EngineSupervisor runs the torrent engine: found through CINNABARR_PLAY_PATH or next to Cinnabarr, started on a
    /// free loopback port with an API key Cinnabarr keeps in AppData/play, and stopped with Cinnabarr. It is only
    /// started when someone streams a game, and started again if it has stopped since.
    /// </summary>
    public class PlayEngine : IPlayEngine, IHandle<ApplicationShutdownRequested>
    {
        public const string PathVariable = "CINNABARR_PLAY_PATH";
        public const string EncoderVariable = "CINNABARR_PLAY_ENCODER";
        public const string UdpPortsVariable = "CINNABARR_PLAY_UDP_PORTS";
        private const string ApiKeyVariable = "CINNABARR_PLAY_API_KEY";

        private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(10);

        private readonly IAppFolderInfo _appFolderInfo;
        private readonly IDiskProvider _diskProvider;
        private readonly IEngineProcessLauncher _launcher;
        private readonly IHttpClient _httpClient;
        private readonly Logger _logger;
        private readonly object _lock = new object();

        private IEngineProcess _process;
        private int _port;
        private string _apiKey;
        private bool _exitHooked;

        public PlayEngine(IAppFolderInfo appFolderInfo, IDiskProvider diskProvider, IEngineProcessLauncher launcher, IHttpClient httpClient, Logger logger)
        {
            _appFolderInfo = appFolderInfo;
            _diskProvider = diskProvider;
            _launcher = launcher;
            _httpClient = httpClient;
            _logger = logger;
        }

        public string Folder => Path.Combine(_appFolderInfo.AppDataFolder, "play");
        public string CoresFolder => Path.Combine(Folder, "cores");

        // BIOS files the cores look for, under the names each core expects.
        public string SystemFolder => Path.Combine(Folder, "system");
        public string SaveFolder => Path.Combine(Folder, "saves");
        private string PidFile => Path.Combine(Folder, "play.pid");
        private string KeyFile => Path.Combine(Folder, "api.key");

        public bool IsAvailable => ResolvePath() != null;

        public string ResolvePath()
        {
            var fromEnvironment = Environment.GetEnvironmentVariable(PathVariable);

            if (!string.IsNullOrWhiteSpace(fromEnvironment))
            {
                return _diskProvider.FileExists(fromEnvironment) ? fromEnvironment : null;
            }

            var nextToApp = Path.Combine(_appFolderInfo.StartUpFolder, OsInfo.IsWindows ? "cinnabarr-play.exe" : "cinnabarr-play");

            return _diskProvider.FileExists(nextToApp) ? nextToApp : null;
        }

        public PlaySessionStart StartSession(string corePath, string gamePath, string saveFolder)
        {
            EnsureRunning();

            var body = JsonConvert.SerializeObject(new Dictionary<string, object>
            {
                { "core", corePath },
                { "game", gamePath },
                { "system", SystemFolder },
                { "save", saveFolder }
            });

            var response = Send(HttpMethod.Post, "/sessions", body, null, TimeSpan.FromSeconds(30));
            var result = JsonConvert.DeserializeObject<PlaySessionStart>(response.Content);

            if (result?.Id == null || result.Sdp == null)
            {
                throw new PlayEngineException("cinnabarr-play gave no session.");
            }

            return result;
        }

        public void Answer(string sessionId, string sdp)
        {
            Send(HttpMethod.Post, $"/sessions/{CheckId(sessionId)}/answer", JsonConvert.SerializeObject(new { sdp }), null, TimeSpan.FromSeconds(10));
        }

        public string Stats(string sessionId)
        {
            return Send(HttpMethod.Get, $"/sessions/{CheckId(sessionId)}", null, null, TimeSpan.FromSeconds(5)).Content;
        }

        public byte[] GetState(string sessionId)
        {
            try
            {
                return Send(HttpMethod.Get, $"/sessions/{CheckId(sessionId)}/state", null, null, TimeSpan.FromSeconds(15)).ResponseData;
            }
            catch (PlayEngineException)
            {
                return null;
            }
        }

        public bool PutState(string sessionId, byte[] state)
        {
            try
            {
                Send(HttpMethod.Put, $"/sessions/{CheckId(sessionId)}/state", null, state, TimeSpan.FromSeconds(15));
                return true;
            }
            catch (PlayEngineException)
            {
                return false;
            }
        }

        public void StopSession(string sessionId)
        {
            try
            {
                Send(HttpMethod.Delete, $"/sessions/{CheckId(sessionId)}", null, null, TimeSpan.FromSeconds(15));
            }
            catch (PlayEngineException e)
            {
                _logger.Debug(e, "Stopping stream session {0}", sessionId);
            }
        }

        public void Handle(ApplicationShutdownRequested message)
        {
            Stop();
        }

        // Session ids are 16 hex digits; nothing else goes into a URL.
        private static string CheckId(string sessionId)
        {
            if (sessionId == null || sessionId.Length != 16 || !System.Text.RegularExpressions.Regex.IsMatch(sessionId, "^[0-9a-f]{16}$"))
            {
                throw new PlayEngineException("Unknown stream session.");
            }

            return sessionId;
        }

        private void EnsureRunning()
        {
            lock (_lock)
            {
                if (_process != null && !_process.HasExited && Ping())
                {
                    return;
                }

                var path = ResolvePath();

                if (path == null)
                {
                    throw new PlayEngineException($"cinnabarr-play was not found next to Cinnabarr and {PathVariable} is not set.");
                }

                StopProcess();
                KillStale();

                _diskProvider.EnsureFolder(Folder);
                _diskProvider.EnsureFolder(CoresFolder);
                _diskProvider.EnsureFolder(SystemFolder);
                _diskProvider.EnsureFolder(SaveFolder);
                RestrictToOwner(Folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

                _apiKey = GetOrCreateKey();
                _port = FreeLoopbackPort();

                var args = new List<string>
                {
                    "--cores", CoresFolder,
                    "--api-key-file", KeyFile,
                    "--bind", "127.0.0.1",
                    "--port", _port.ToString(),
                    "--encoder", Environment.GetEnvironmentVariable(EncoderVariable) ?? "auto"
                };

                var udp = Environment.GetEnvironmentVariable(UdpPortsVariable);

                if (!string.IsNullOrWhiteSpace(udp))
                {
                    args.Add("--udp-ports");
                    args.Add(udp.Trim());
                }

                _logger.Info("Starting cinnabarr-play on 127.0.0.1:{0}", _port);
                _process = _launcher.Start(path, args, ApiKeyVariable, _apiKey, line => Log(line, LogLevel.Debug), line => Log(line, LogLevel.Debug));
                _diskProvider.WriteAllText(PidFile, EngineSupervisor.FormatPidFile(_process.Id, _process.StartTimeUtc));
                HookExit();

                var deadline = DateTime.UtcNow + StartTimeout;

                while (DateTime.UtcNow < deadline)
                {
                    if (_process.HasExited)
                    {
                        throw new PlayEngineException("cinnabarr-play stopped right after starting; see the log.");
                    }

                    if (Ping())
                    {
                        return;
                    }

                    Thread.Sleep(200);
                }

                StopProcess();
                throw new PlayEngineException("cinnabarr-play did not start in time.");
            }
        }

        private void Stop()
        {
            lock (_lock)
            {
                StopProcess();
            }
        }

        private void StopProcess()
        {
            if (_process == null)
            {
                return;
            }

            try
            {
                if (!_process.HasExited)
                {
                    // Kill is immediate, so first end the running game the polite way: that writes its battery save.
                    EndRunningSession();
                    _process.Kill();
                    _process.WaitForExit(TimeSpan.FromSeconds(10));
                }
            }
            finally
            {
                _process.Dispose();
                _process = null;

                if (_diskProvider.FileExists(PidFile))
                {
                    _diskProvider.DeleteFile(PidFile);
                }
            }
        }

        private void EndRunningSession()
        {
            try
            {
                var health = Send(HttpMethod.Get, "/health", null, null, TimeSpan.FromSeconds(2));
                var session = JsonConvert.DeserializeAnonymousType(health.Content, new { session = (string)null })?.session;

                if (session != null)
                {
                    Send(HttpMethod.Delete, $"/sessions/{CheckId(session)}", null, null, TimeSpan.FromSeconds(10));
                }
            }
            catch (PlayEngineException e)
            {
                _logger.Debug(e, "Could not end the running game before stopping cinnabarr-play");
            }
        }

        // A cinnabarr-play left over from a Cinnabarr that crashed.
        private void KillStale()
        {
            if (!_diskProvider.FileExists(PidFile))
            {
                return;
            }

            var contents = _diskProvider.ReadAllText(PidFile);
            var pidText = contents.Split('\n')[0].Trim();

            if (int.TryParse(pidText, out var pid))
            {
                using var stale = _launcher.Find(pid);

                if (stale != null && !stale.HasExited && EngineSupervisor.IsSameProcess(contents, stale.Id, stale.StartTimeUtc))
                {
                    _logger.Info("Stopping a cinnabarr-play left over from before (pid {0})", pid);
                    stale.Kill();
                    stale.WaitForExit(TimeSpan.FromSeconds(10));
                }
            }

            _diskProvider.DeleteFile(PidFile);
        }

        private void HookExit()
        {
            if (_exitHooked)
            {
                return;
            }

            // A SIGTERM/Ctrl+C shutdown of the host doesn't publish ApplicationShutdownRequested.
            AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            {
                try
                {
                    Stop();
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "Failed to stop cinnabarr-play on exit");
                }
            };
            _exitHooked = true;
        }

        private string GetOrCreateKey()
        {
            if (_diskProvider.FileExists(KeyFile))
            {
                var existing = _diskProvider.ReadAllText(KeyFile).Trim();

                if (existing.Length >= 32)
                {
                    return existing;
                }
            }

            var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            _diskProvider.WriteAllText(KeyFile, key + "\n");
            RestrictToOwner(KeyFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);

            return key;
        }

        private void RestrictToOwner(string path, UnixFileMode mode)
        {
            if (OsInfo.IsWindows)
            {
                return;
            }

            try
            {
                File.SetUnixFileMode(path, mode);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _logger.Debug(ex, "Could not restrict {0}", path);
            }
        }

        private void Log(string line, LogLevel level)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                _logger.Log(level, "cinnabarr-play: {0}", line);
            }
        }

        private bool Ping()
        {
            try
            {
                return Send(HttpMethod.Get, "/health", null, null, TimeSpan.FromSeconds(2)) != null;
            }
            catch (Exception ex)
            {
                _logger.Trace(ex, "cinnabarr-play health check failed");
                return false;
            }
        }

        private HttpResponse Send(HttpMethod method, string resource, string json, byte[] binary, TimeSpan timeout)
        {
            var request = new HttpRequestBuilder(false, "127.0.0.1", _port, string.Empty)
                .Resource(resource)
                .SetHeader("X-Api-Key", _apiKey ?? string.Empty)
                .Build();

            request.Method = method;
            request.LogResponseContent = false;
            request.SuppressHttpError = true;
            request.RequestTimeout = timeout;

            if (json != null)
            {
                request.Headers.ContentType = "application/json";
                request.SetContent(json);
            }
            else if (binary != null)
            {
                request.Headers.ContentType = "application/octet-stream";
                request.SetContent(binary);
            }

            HttpResponse response;

            try
            {
                response = _httpClient.Execute(request);
            }
            catch (Exception e) when (e is WebException || e is HttpException || e is IOException || e is System.Threading.Tasks.TaskCanceledException || e is HttpRequestException)
            {
                throw new PlayEngineException("cinnabarr-play is not answering: " + e.Message);
            }

            if ((int)response.StatusCode >= 400)
            {
                string message = null;

                try
                {
                    message = JsonConvert.DeserializeAnonymousType(response.Content, new { message = string.Empty })?.message;
                }
                catch (JsonException)
                {
                }

                throw new PlayEngineException(message ?? $"cinnabarr-play answered {(int)response.StatusCode}.");
            }

            return response;
        }

        private static int FreeLoopbackPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();

            try
            {
                return ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            finally
            {
                listener.Stop();
            }
        }
    }
}
