using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.Games.Streaming
{
    public class LibretroCoreInfo
    {
        public string Name { get; set; }
        public List<string> Platforms { get; set; }
        public bool Installed { get; set; }

        // The core file's size and when it was downloaded, when it is installed.
        public long? Size { get; set; }
        public DateTime? Downloaded { get; set; }

        // It draws with the GPU (N64, PS2, GameCube, Wii): streaming needs a GPU on the server.
        public bool NeedsGpu { get; set; }
    }

    public interface ICoreDownloadService
    {
        // The cores the platforms need (GamePlatform.LibretroCore), and whether each is in the cores folder.
        List<LibretroCoreInfo> All();

        // The core's file in the cores folder, or null when it isn't there.
        string Find(string name);

        // Downloads a core from the libretro buildbot. Only when the owner asks: Cinnabarr ships no cores.
        void Download(string name);
    }

    /// <summary>
    /// Cores for cinnabarr-play, fetched from the libretro buildbot on request. Only cores the platform catalog
    /// names can be fetched, only the one expected file is taken out of the zip, and the owner chooses to do it
    /// (docs/cinnabarr/GAMES.md section 3: cores have their own licences, some non-commercial).
    /// </summary>
    public class CoreDownloadService : ICoreDownloadService
    {
        private const string Buildbot = "https://buildbot.libretro.com/nightly";

        private readonly IPlayEngine _playEngine;
        private readonly IHttpClient _httpClient;
        private readonly IDiskProvider _diskProvider;
        private readonly Logger _logger;

        public CoreDownloadService(IPlayEngine playEngine, IHttpClient httpClient, IDiskProvider diskProvider, Logger logger)
        {
            _playEngine = playEngine;
            _httpClient = httpClient;
            _diskProvider = diskProvider;
            _logger = logger;
        }

        public static string FileName(string name)
        {
            return name + "_libretro" + (OsInfo.IsWindows ? ".dll" : OsInfo.IsOsx ? ".dylib" : ".so");
        }

        public static string DownloadUrl(string name)
        {
            var platform = OsInfo.IsWindows ? "windows/x86_64" : OsInfo.IsOsx ? "apple/osx/x86_64" : "linux/x86_64";

            return $"{Buildbot}/{platform}/latest/{FileName(name)}.zip";
        }

        public static IReadOnlyList<string> KnownCores =>
            GamePlatforms.All.Where(p => p.LibretroCore != null).Select(p => p.LibretroCore).Distinct().ToList();

        public List<LibretroCoreInfo> All()
        {
            return KnownCores.Select(name =>
            {
                var path = Find(name);
                var platforms = GamePlatforms.All.Where(p => p.LibretroCore == name).ToList();

                return new LibretroCoreInfo
                {
                    Name = name,
                    Platforms = platforms.Select(p => p.Key).ToList(),
                    Installed = path != null,
                    Size = path != null ? _diskProvider.GetFileSize(path) : null,
                    Downloaded = path != null ? _diskProvider.FileGetLastWrite(path).ToUniversalTime() : null,
                    NeedsGpu = platforms.Any(p => p.NeedsGpu)
                };
            }).ToList();
        }

        public string Find(string name)
        {
            if (!KnownCores.Contains(name))
            {
                return null;
            }

            var path = Path.Combine(_playEngine.CoresFolder, FileName(name));

            return _diskProvider.FileExists(path) ? path : null;
        }

        public void Download(string name)
        {
            if (!KnownCores.Contains(name))
            {
                throw new ArgumentException($"'{name}' is not a core Cinnabarr uses.");
            }

            var request = new HttpRequest(DownloadUrl(name));
            request.RequestTimeout = TimeSpan.FromMinutes(5);
            request.AllowAutoRedirect = true;

            _logger.Info("Downloading the {0} core from the libretro buildbot", name);
            var response = _httpClient.Get(request);

            Install(name, response.ResponseData);
        }

        // Takes exactly <name>_libretro.<ext> out of the zip and swaps it in.
        public void Install(string name, byte[] zipData)
        {
            var fileName = FileName(name);

            using var zip = new ZipArchive(new MemoryStream(zipData), ZipArchiveMode.Read);
            var entry = zip.Entries.FirstOrDefault(e => e.FullName == fileName);

            if (entry == null)
            {
                throw new InvalidDataException($"The download has no {fileName}.");
            }

            _diskProvider.EnsureFolder(_playEngine.CoresFolder);
            var target = Path.Combine(_playEngine.CoresFolder, fileName);
            var temp = target + ".download";

            using (var input = entry.Open())
            using (var output = File.Create(temp))
            {
                input.CopyTo(output);
            }

            File.Move(temp, target, true);
            _logger.Info("Installed the {0} core", name);
        }
    }
}
